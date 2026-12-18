using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Bench;

/// <summary>🔴 blocking, 🟠 wrong, 🟡 missing, ⚪ remark (spec §8.1).</summary>
public enum Severity { Blocking, Wrong, Missing, Remark }

public sealed record Anomaly(Severity Severity, string Oracle, string Node, int Command, string Detail);

public sealed record EncounterPlayed(string Node, string Outcome, int Turns);

/// <summary>
/// The bot GM of the bench (spec §3.2), engine level: reads the state, chooses a command as its persona would,
/// applies it, checks the invariants (§5), until an ending, a dead end or the step limit.
/// </summary>
public class BenchRunner
{
    private const int MaxCommands = 20000;
    private const int MaxVisits = 6;

    protected readonly GameContext _context;
    protected readonly Persona _persona;
    protected readonly Random _dice;
    protected readonly List<GameCommand> _history = [];
    private readonly Dictionary<string, int> _visits = [];
    protected int _encounterEntered = -1;
    protected int _encounterTurns;

    /// <summary>Explorers: the counters and defeats of this encounter already tried (once per encounter).</summary>
    private bool _stirred;
    protected bool _tokensDone;
    private bool _exported;
    private bool _irregularDone;
    private string? _storyRoundShopped;

    public BenchRunner(GameContext context, BenchPlan plan)
        : this(context, plan, GameEngine.Start(context, plan.Persona.Party))
    {
    }

    /// <summary>A game already started elsewhere (the server, for the API level).</summary>
    protected BenchRunner(GameContext context, BenchPlan plan, GameState start)
    {
        _context = context;
        Plan = plan;
        _persona = plan.Persona;
        _dice = new Random(plan.Seed);
        State = start;
    }

    public BenchPlan Plan { get; }

    /// <summary>The steps no earlier game went through: what an exploring persona heads for.</summary>
    public IReadOnlySet<string> Uncovered { get; init; } = new HashSet<string>();

    public GameState State { get; protected set; }

    public List<Anomaly> Anomalies { get; } = [];

    public List<EncounterPlayed> Encounters { get; } = [];

    public List<string> Path { get; } = [];

    public Dictionary<string, int> Decisions { get; } = [];

    /// <summary>What the bot had to do by hand, or the engine logged as a manual action: features missing.</summary>
    public Dictionary<string, int> Cheats { get; } = [];

    public Dictionary<string, int> Refusals { get; } = [];

    /// <summary>Disciplines forgotten, per adventurer.</summary>
    public Dictionary<string, int> Forgotten { get; } = [];

    public int Restarts { get; private set; }

    public string? End { get; private set; }

    public IReadOnlyList<GameCommand> History => _history;

    public Dictionary<string, int> Visits => _visits;

    protected int _logSeen;

    public void Play()
    {
        Observe();
        while (_history.Count < MaxCommands)
        {
            if (State.Status == GameStatus.Finished)
            {
                if (State.Ending == "@game-over" && _persona.Retries && Restarts < 8 && _encounterEntered >= 0)
                {
                    RestartLastEncounter();
                    continue;
                }

                End = State.Ending ?? "@end";
                CheckFinished();
                break;
            }

            if (!Step())
            {
                Flag(Severity.Blocking, "progression", $"Aucune commande possible : impasse ({Describe()}).");
                End = "impasse";
                break;
            }
        }

        if (End is null)
        {
            Flag(Severity.Blocking, "progression", $"La partie ne finit pas en {MaxCommands} commandes.");
            End = "limite";
        }

        CheckReplay();
    }

    // ---- One step ----

    private bool Step()
    {
        if (State.Prompt is { } prompt)
        {
            return AnswerPrompt(prompt);
        }

        if (State.Encounter is { Ended: false } encounter)
        {
            return PlayEncounter(encounter);
        }

        // Nothing asked, no encounter: the engine waits for nothing
        return false;
    }

    private bool AnswerPrompt(Prompt prompt)
    {
        Count(Decisions, prompt.Kind);
        if (_persona.Explores && prompt.Options.Count > 1
            && prompt.Kind is PromptKinds.SkillCheck or PromptKinds.Choice or PromptKinds.Adventurer or PromptKinds.Status or PromptKinds.StoryRound
            && Nearest(prompt.Options.Select(o => GameCommand.Answer(o.Id))) is { } answer)
        {
            return Try(answer, proposed: true);
        }

        switch (prompt.Kind)
        {
            case PromptKinds.Continue or PromptKinds.Arrival:
                return Try(GameCommand.Answer(prompt.Options.FirstOrDefault()?.Id ?? "continue"), proposed: true);
            case PromptKinds.SkillCheck:
                var pass = prompt.Options.Where(o => o.Id.StartsWith("pass-", StringComparison.Ordinal)).ToList();
                var masterful = prompt.Options.FirstOrDefault(o => o.Id == "masterful");
                var roll = _dice.NextDouble();
                var id = roll < _persona.PassRate * 0.15 && masterful is not null ? masterful.Id
                    : roll < _persona.PassRate && pass.Count > 0 ? pass[_dice.Next(pass.Count)].Id
                    : "fail";
                return Try(GameCommand.Answer(id), proposed: true) || AnyOption(prompt);
            case PromptKinds.AiCondition or PromptKinds.SpawnPossible:
                return Try(GameCommand.Answer(_dice.Next(2) == 0 ? "yes" : "no"), proposed: true) || AnyOption(prompt);
            case PromptKinds.Number:
                // "How much Damage does X have?": none; otherwise a score
                var value = prompt.Instance is not null ? 0 : _dice.Next(0, 21);
                return Try(GameCommand.AnswerNumber(value), proposed: true) || Try(GameCommand.AnswerNumber(0), proposed: true);
            case PromptKinds.Abraxis:
                var playing = State.Abraxis?.Players.Count(p => p.Points > 0) ?? 0;
                return Try(GameCommand.AnswerAbraxis(Enumerable.Range(0, playing).Select(_ => _dice.Next(3)).ToList()), proposed: true);
            case PromptKinds.ActiveGroup:
                var max = prompt.Max ?? 4;
                var group = prompt.Options.Select(o => o.Id).OrderBy(_ => _dice.Next()).Take(max).ToArray();
                return Try(GameCommand.AnswerGroup(group), proposed: true);
            case PromptKinds.StoryRound:
                return StoryRound(prompt);
            case PromptKinds.Choice or PromptKinds.Adventurer or PromptKinds.Status:
            default:
                if (prompt.Options.Count == 0)
                {
                    Flag(Severity.Blocking, "progression", $"Question « {prompt.Kind} » sans aucune réponse proposée.");
                    return false;
                }

                if (_persona.Chaotic && prompt.Kind == PromptKinds.Choice)
                {
                    // An answer the engine never offered must be refused
                    if (Try(GameCommand.Answer("not-an-option"), proposed: false))
                    {
                        Flag(Severity.Wrong, "refus", "Une réponse hors des options proposées a été acceptée.");
                        return true;
                    }
                }

                var option = Pick(prompt.Options);
                return Try(GameCommand.Answer(option.Id), proposed: true) || AnyOption(prompt);
        }
    }

    private PromptOption Pick(IReadOnlyList<PromptOption> options) => _persona.Choice switch
    {
        "first" => options[0],
        "last" => options[^1],
        _ => options[_dice.Next(options.Count)],
    };

    private bool AnyOption(Prompt prompt)
    {
        foreach (var option in prompt.Options)
        {
            if (Try(GameCommand.Answer(option.Id), proposed: true))
            {
                return true;
            }
        }

        Flag(Severity.Blocking, "progression", $"Aucune des réponses proposées à « {prompt.Kind} » n'est acceptée.");
        return false;
    }

    // ---- Exploring (spec §6): towards the steps never visited ----

    private Dictionary<string, List<string>>? _links;

    /// <summary>
    /// Each command tried on a copy of the state (the engine's draws are the same again), then its "continue"s up to the
    /// next step: the one that ends nearest to an uncovered step. Null when none leads there, and one time in six, so
    /// that the Story Flags differ from a game to the next.
    /// </summary>
    private GameCommand? Nearest(IEnumerable<GameCommand> commands)
    {
        var distances = Distances();
        if (distances.Count == 0 || _dice.Next(6) == 0)
        {
            return null;
        }

        var from = State.Campaign.CurrentNode;
        return commands.OrderBy(_ => _dice.Next())
            .Select(c => (Command: c, Score: Score(c)))
            .Where(c => c.Score < int.MaxValue)
            .OrderBy(c => c.Score).Select(c => c.Command).FirstOrDefault();

        int Score(GameCommand command)
        {
            var result = GameEngine.Apply(State, command, _context);
            for (var i = 0; i < 12 && result.IsSuccess && result.Value.Campaign.CurrentNode == from && result.Value.Prompt is { Kind: PromptKinds.Continue } next; i++)
            {
                result = GameEngine.Apply(result.Value, GameCommand.Answer(next.Options.FirstOrDefault()?.Id ?? "continue"), _context);
            }

            if (!result.IsSuccess)
            {
                return int.MaxValue;
            }

            if (result.Value.Log.Skip(State.Log.Count).Any(l => l.Code == "scene" && l.Args?.GetValueOrDefault("node") is { } read && Uncovered.Contains(read) && !_visits.ContainsKey(read)))
            {
                return -1;
            }

            return result.Value.Campaign.CurrentNode is { } node && distances.TryGetValue(node, out var distance)
                ? distance + (4 * _visits.GetValueOrDefault(node))
                : int.MaxValue;
        }
    }

    /// <summary>Steps to the nearest uncovered one, from each step, by every step its file names (conditions ignored).</summary>
    private Dictionary<string, int> Distances()
    {
        if (_links is null)
        {
            var ids = _context.Scenario.Nodes.Select(n => n.Id).ToHashSet();
            _links = ids.ToDictionary(i => i, _ => new List<string>());
            foreach (var node in _context.Scenario.Nodes)
            {
                foreach (var target in Named(JsonSerializer.SerializeToElement(node, JsonDefaults.Options)).Where(t => t != node.Id && ids.Contains(t)).Distinct())
                {
                    _links[target].Add(node.Id);
                }
            }
        }

        var distances = Uncovered.Where(u => _links.ContainsKey(u) && !_visits.ContainsKey(u)).ToDictionary(u => u, _ => 0);
        var queue = new Queue<string>(distances.Keys);
        while (queue.TryDequeue(out var id))
        {
            foreach (var before in _links[id].Where(b => !distances.ContainsKey(b)))
            {
                distances[before] = distances[id] + 1;
                queue.Enqueue(before);
            }
        }

        return distances;

        static IEnumerable<string> Named(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.String => [element.GetString()!],
            JsonValueKind.Array => element.EnumerateArray().SelectMany(Named),
            JsonValueKind.Object => element.EnumerateObject().SelectMany(p => Named(p.Value)),
            _ => [],
        };
    }

    // ---- Story Rounds: shop, train, then explore ----

    private bool StoryRound(Prompt prompt)
    {
        var node = State.Campaign.StoryRound?.Node ?? State.Campaign.CurrentNode;
        if (prompt.Options.Any(o => o.Id == "explore"))
        {
            if (_storyRoundShopped != node + _history.Count / 1000)
            {
                _storyRoundShopped = node + _history.Count / 1000;
                BetweenEncounters();
                Spend(Node(node));
            }

            return Try(GameCommand.Answer("explore"), proposed: true);
        }

        var quests = prompt.Options.Where(o => !o.Id.StartsWith("venture:", StringComparison.Ordinal)).ToList();
        var ventures = prompt.Options.Where(o => o.Id.StartsWith("venture:", StringComparison.Ordinal)).ToList();
        if (_persona.TakesQuests && quests.Count > 0)
        {
            return Try(GameCommand.Answer(quests[_dice.Next(quests.Count)].Id), proposed: true) || AnyOption(prompt);
        }

        if (ventures.Count == 0)
        {
            return quests.Count > 0 && (Try(GameCommand.Answer(quests[0].Id), proposed: true) || AnyOption(prompt));
        }

        return Try(GameCommand.Answer(Pick(ventures).Id), proposed: true) || AnyOption(prompt);
    }

    /// <summary>Between encounters: loot handed out, Disciplines learnt, items bought or sold, as the persona does.</summary>
    private void Spend(Node? storyRound)
    {
        var campaign = State.Campaign;
        if (_persona.HandsOutLoot)
        {
            foreach (var item in campaign.Unassigned.Where(i => i.Item is not null).ToList())
            {
                var owner = campaign.Party[_dice.Next(campaign.Party.Count)].Name;
                if (!Try(GameCommand.MoveItem(item.Id, owner), proposed: false))
                {
                    Try(GameCommand.MoveItem(item.Id, "stash"), proposed: false);
                }
            }
        }

        if (_persona.Learns)
        {
            foreach (var member in campaign.Party.Where(m => !m.Injured).ToList())
            {
                if (member.Disciplines.Count > 0 && _dice.Next(4) == 0)
                {
                    ForgetOne(member.Name);
                }

                LearnOne(member.Name);
            }
        }

        if (_persona.Sells)
        {
            foreach (var item in campaign.Stash.Where(i => i.Item is not null).Take(3).ToList())
            {
                var cost = _context.Catalog.FindItem(item.Item)?.Cost ?? 0;
                Try(GameCommand.DiscardItem(item.Id, cost / 2), proposed: false);
            }
        }

        if (_persona.Shops && storyRound?.Store is { } store)
        {
            var wares = Wares(store).Where(i => i.Cost is > 0 && i.Cost <= State.Campaign.Gold).OrderBy(_ => _dice.Next()).Take(2).ToList();
            foreach (var item in wares)
            {
                var owner = campaign.Party[_dice.Next(campaign.Party.Count)].Name;
                Try(GameCommand.AddItem(item.Id, owner, price: item.Cost), proposed: false);
            }
        }

        if (_persona.Chaotic && campaign.Party.Count > 1)
        {
            // Items moved around, and moves that must be refused
            var held = campaign.Party.SelectMany(m => m.Equipped.Select(i => (m.Name, i.Id))).Take(2).ToList();
            foreach (var (name, id) in held)
            {
                Try(GameCommand.MoveItem(id, campaign.Party.First(m => m.Name != name).Name), proposed: false);
            }

            if (Try(GameCommand.MoveItem("no-such-item", campaign.Party[0].Name), proposed: false))
            {
                Flag(Severity.Wrong, "objets", "Déplacer un objet qui n'existe pas a été accepté.");
            }

            if (Try(GameCommand.AddItem(_context.Catalog.Packs.SelectMany(p => p.Items).First().Id, "stash", price: State.Campaign.Gold + 1000), proposed: false))
            {
                Flag(Severity.Wrong, "objets", "Un achat plus cher que l'or du groupe a été accepté.");
            }
        }

        if (_persona.Irregular && !_irregularDone && campaign.Party.Count >= 3 && _visits.Count > 40)
        {
            _irregularDone = true;
            var away = campaign.Party[^1].Name;
            Try(GameCommand.SetAdventurerStatus(away, "unselectable", true), proposed: false);
            ExportImport("joueur absent");
            Try(GameCommand.SetAdventurerStatus(away, "unselectable", false), proposed: false);
        }
    }

    private IEnumerable<Item> Wares(Store store) =>
        _context.Catalog.Packs.SelectMany(p => p.Items)
            .Where(i => !i.Unique && !i.Story && store.Items.Any(f =>
                (f.Tiers.Count == 0 || f.Tiers.Contains(i.Tier ?? "")) && (f.Types.Count == 0 || f.Types.Contains(i.Type))));

    private void LearnOne(string adventurer)
    {
        var member = State.Campaign.Party.First(m => m.Name == adventurer);
        var left = member.Xp - member.Disciplines.Sum(d => d.Xp);
        if (left <= 0)
        {
            return;
        }

        var known = member.Disciplines.Select(d => d.Id).ToHashSet();
        var candidates = _context.Catalog.Packs.SelectMany(p => p.Disciplines)
            .Where(d => !d.Story && d.Tree is not (Discipline.ExaltedTree or Discipline.FamiliarTree) && !known.Contains(d.Id))
            .OrderBy(d => d.Level ?? 1).ThenBy(_ => _dice.Next())
            .Take(6);
        foreach (var discipline in candidates)
        {
            var before = member.Disciplines.Count;
            if (Try(GameCommand.LearnDiscipline(adventurer, discipline.Id, discipline.Cost ?? 1), proposed: false))
            {
                CheckDiscipline(adventurer, before);
                return;
            }
        }
    }

    /// <summary>
    /// The players change their mind: the last Discipline learnt is forgotten, its XP free again (then spent again by
    /// <see cref="LearnOne"/>). A Discipline the adventurer does not have must be refused.
    /// </summary>
    private void ForgetOne(string adventurer)
    {
        var member = State.Campaign.Party.First(m => m.Name == adventurer);
        if (Try(GameCommand.ForgetDiscipline(adventurer, "bench:no-such-discipline"), proposed: false))
        {
            Flag(Severity.Wrong, "disciplines", $"Oubli d'une Discipline que {adventurer} n'a pas : accepté.");
        }

        var last = member.Disciplines[^1];
        var before = member.Disciplines.Count;
        var spent = member.Disciplines.Sum(d => d.Xp);
        if (!Try(GameCommand.ForgetDiscipline(adventurer, last.Id), proposed: false))
        {
            Flag(Severity.Wrong, "disciplines", $"Oubli de {last.Id} par {adventurer} refusé.");
            return;
        }

        Count(Forgotten, adventurer);
        var after = State.Campaign.Party.First(m => m.Name == adventurer);
        if (after.Disciplines.Count != before - 1 || after.Disciplines.Sum(d => d.Xp) != spent - last.Xp)
        {
            Flag(Severity.Wrong, "disciplines", $"Oubli de {last.Id} : {before - after.Disciplines.Count} Discipline(s) en moins, XP rendue {spent - after.Disciplines.Sum(d => d.Xp)} au lieu de {last.Xp}.");
        }
    }

    // ---- Encounters: decided outcome (spec §3.2 "combat simulé") ----

    private bool PlayEncounter(EncounterState encounter)
    {
        if (_encounterTurns == 0 && !_tokensDone)
        {
            _tokensDone = true;
            ActivateTokens(encounter);
            if (State.Prompt is not null || State.Encounter is not { Ended: false })
            {
                return true;
            }
        }

        if (_encounterTurns < _persona.Turns * Math.Max(1, encounter.InitiativeTrack.Count))
        {
            _encounterTurns++;
            if (Try(GameCommand.NextTurn(), proposed: false))
            {
                return true;
            }
        }

        if (_persona.Achieves && Node(encounter.Node) is { } node)
        {
            foreach (var achievement in node.Achievements.Where(a => State.Campaign.Achievements.All(c => c.Id != a.Id)))
            {
                var before = State.Campaign.Achievements.Count;
                if (Try(GameCommand.CompleteAchievement(achievement.Id, State.Campaign.Party[0].Name), proposed: false))
                {
                    CheckAchievement(achievement.Id, before);
                }
            }
        }

        if (_persona.Explores && !_stirred)
        {
            // What a GM does by hand at the table and the other personas skip: a counter the scenario asks to raise
            // (an objective reached), combatants defeated, so that the events on them fire
            _stirred = true;
            foreach (var counter in State.Campaign.Counters.Select(c => c.Id).ToList())
            {
                Try(GameCommand.Counter(counter, 1), proposed: false);
            }

            if (_dice.NextDouble() < 0.5)
            {
                foreach (var combatant in encounter.Combatants.Select(c => c.Instance).ToList())
                {
                    if (State.Prompt is not null || State.Encounter is not { Ended: false })
                    {
                        break;
                    }

                    Try(GameCommand.Defeat(combatant), proposed: false);
                }
            }

            return true;
        }

        var ends = encounter.ActiveEndConditions
            .Select(id => Node(encounter.Node)?.EndConditions.FirstOrDefault(e => e.Id == id))
            .OfType<EndCondition>().ToList();
        var win = _dice.NextDouble() < _persona.WinRate;
        var wanted = ends.Where(e => e.Kind == (win ? "win" : "lose")).ToList();
        var chosen = (wanted.Count > 0 ? wanted : ends).OrderBy(_ => _dice.Next()).FirstOrDefault();
        if (chosen is null)
        {
            Flag(Severity.Blocking, "progression", "Rencontre sans condition de fin active.");
            return false;
        }

        if (_persona.Explores && Nearest(ends.Select(e => GameCommand.ReachEndCondition(e.Id))) is { } nearest)
        {
            chosen = ends.First(e => e.Id == nearest.EndCondition);
        }

        Encounters.Add(new EncounterPlayed(encounter.Node, chosen.Kind == "win" ? "gagnée" : "perdue", _encounterTurns));
        return Try(GameCommand.ReachEndCondition(chosen.Id), proposed: true);
    }

    private void ActivateTokens(EncounterState encounter)
    {
        foreach (var token in encounter.Tokens.Where(t => !t.Removed).Select(t => t.Key).Distinct().ToList())
        {
            if (_dice.NextDouble() >= _persona.TokenRate || State.Prompt is not null || State.Encounter is not { Ended: false })
            {
                continue;
            }

            Try(GameCommand.ActivateToken(token), proposed: false);
        }
    }

    // ---- Defeats ----

    /// <summary>"Play again from the last encounter" (GameRunner.RestartAsync): the history up to its entry.</summary>
    protected virtual void RestartLastEncounter()
    {
        Restarts++;
        var saved = Snapshot(Replay(_encounterEntered));
        var commands = _history.Take(_encounterEntered).ToList();
        _history.Clear();
        _history.AddRange(commands);
        State = Replay(_history.Count) ?? State;
        Path.Add($"↺ reprise de la rencontre {State.Encounter?.Node ?? State.Campaign.CurrentNode}");
        if (saved is not null && Snapshot(State) != saved)
        {
            Flag(Severity.Wrong, "défaites", "Après reprise, l'état diffère de l'état d'entrée dans la rencontre.");
        }

        _encounterTurns = 0;
        _tokensDone = false;
        _stirred = false;
        _logSeen = State.Log.Count;
    }

    private void CheckFinished()
    {
        if (GameEngine.Apply(State, GameCommand.Answer("continue"), _context).IsSuccess)
        {
            Flag(Severity.Wrong, "défaites", "Une commande de jeu est acceptée sur une partie terminée.");
        }

        if (End == "@game-over" && !_persona.Retries)
        {
            Path.Add("■ fin de partie choisie");
        }
    }

    // ---- Applying and checking ----

    /// <summary>Where a GM command goes: the engine here, the server for the API level.</summary>
    protected virtual Result<GameState> Apply(GameCommand command) => GameEngine.Apply(State, command, _context);

    /// <summary>After each GM command applied (the API level checks the phones there).</summary>
    protected virtual void AfterCommand(GameCommand command)
    {
    }

    /// <summary>Between encounters, when the party may spend (the API level lets the phones ask first).</summary>
    protected virtual void BetweenEncounters()
    {
    }

    private bool Try(GameCommand command, bool proposed)
    {
        Result<GameState> result;
        try
        {
            result = Apply(command);
        }
        catch (Exception e)
        {
            Flag(Severity.Blocking, "technique", $"Exception du moteur sur « {command.Type} » : {e.GetType().Name} : {e.Message}");
            return false;
        }

        if (!result.IsSuccess)
        {
            Count(Refusals, $"{command.Type} : {result.Error!.Code}");
            if (proposed)
            {
                Flag(Severity.Wrong, "progression", $"Réponse proposée par le moteur refusée ({command.Type} {command.Option}{command.Value}) à {Describe()} : {result.Error.Code} {result.Error.Message}");
            }

            return false;
        }

        var wasIn = State.Encounter is { Ended: false };
        State = result.Value;
        _history.Add(command);
        if (!wasIn && State.Encounter is { Ended: false })
        {
            _encounterEntered = _history.Count - 1;
            _encounterTurns = 0;
            _tokensDone = false;
            _stirred = false;
        }

        Observe();
        Invariants();
        AfterCommand(command);
        if (!_exported && _history.Count > 300)
        {
            _exported = true;
            ExportImport("milieu de partie");
        }

        return true;
    }

    protected void Observe()
    {
        var node = State.Campaign.CurrentNode;
        if (node is not null && (Path.Count == 0 || Path[^1] != node))
        {
            Path.Add(node);
            Count(_visits, node);
            CheckContent(node);
            if (_visits[node] > MaxVisits)
            {
                Flag(Severity.Wrong, "progression", $"Étape visitée {_visits[node]} fois : boucle possible.");
            }
        }

        foreach (var entry in State.Log.Skip(_logSeen))
        {
            // Scenes that follow one another in a single command: read in the log, gone from CurrentNode
            if (entry.Code == "scene" && entry.Args?.GetValueOrDefault("node") is { } read && read != node && !_visits.ContainsKey(read))
            {
                Path.Insert(Path.Count - 1, read);
                Count(_visits, read);
                CheckContent(read);
            }

            if (entry.Code is "manualAction")
            {
                Count(Cheats, $"manualAction:{entry.Args?.GetValueOrDefault("do")}");
            }
            else if (entry.Code is "participantMissing" && entry.Args?.GetValueOrDefault("adventurer") is { } absent
                && !Plan.Persona.Party.Contains(absent, StringComparer.OrdinalIgnoreCase))
            {
                // The table left this adventurer out on purpose (a smaller party): the alert to the GM is the expected behaviour
                Flag(Severity.Remark, "contenu", $"Rencontre jouée sans {absent}, imposé par le livre mais absent du groupe choisi : le MJ est prévenu.");
            }
            else if (entry.Code is "unknownNode" or "participantMissing")
            {
                Flag(Severity.Blocking, "contenu", $"Journal : {entry.Code} {string.Join(", ", entry.Args?.Values ?? [])}");
            }
        }

        _logSeen = State.Log.Count;
    }

    protected void Invariants()
    {
        var campaign = State.Campaign;
        if (campaign.Gold < 0)
        {
            Flag(Severity.Wrong, "objets", $"Or négatif : {campaign.Gold}.");
        }

        foreach (var member in campaign.Party)
        {
            if (member.Xp < 0 || member.Disciplines.Sum(d => d.Xp) > member.Xp)
            {
                Flag(Severity.Wrong, "disciplines", $"{member.Name} : XP dépensée {member.Disciplines.Sum(d => d.Xp)} > XP gagnée {member.Xp}.");
            }

            if (member.Disciplines.Select(d => d.Id).Distinct().Count() != member.Disciplines.Count)
            {
                Flag(Severity.Wrong, "disciplines", $"{member.Name} connaît deux fois la même Discipline.");
            }

            if (member.Damage < 0 || (member.Health > 0 && member.Damage > member.Health))
            {
                Flag(Severity.Wrong, "groupe", $"{member.Name} : dégâts {member.Damage} hors de [0, {member.Health}].");
            }
        }

        var ids = campaign.Party.SelectMany(m => m.Equipped.Concat(m.Pack)).Concat(campaign.Stash).Concat(campaign.Unassigned).Select(i => i.Id).ToList();
        foreach (var twice in ids.GroupBy(i => i).Where(g => g.Count() > 1))
        {
            Flag(Severity.Wrong, "objets", $"Objet {twice.Key} présent à {twice.Count()} endroits.");
        }

        if (State.Prompt is { Options.Count: 0 } p && p.Kind is not (PromptKinds.Number or PromptKinds.Abraxis or PromptKinds.ActiveGroup))
        {
            Flag(Severity.Blocking, "progression", $"Question « {p.Kind} » sans réponse possible.");
        }
    }

    private void CheckDiscipline(string adventurer, int before)
    {
        var member = State.Campaign.Party.First(m => m.Name == adventurer);
        if (member.Disciplines.Count != before + 1)
        {
            Flag(Severity.Wrong, "disciplines", $"Apprendre une Discipline a donné {member.Disciplines.Count - before} Discipline(s).");
        }
    }

    private void CheckAchievement(string id, int before)
    {
        var count = State.Campaign.Achievements.Count(a => a.Id == id);
        if (count != 1 || State.Campaign.Achievements.Count != before + 1)
        {
            Flag(Severity.Wrong, "succès", $"Succès {id} enregistré {count} fois.");
        }

        if (GameEngine.Apply(State, GameCommand.CompleteAchievement(id, State.Campaign.Party[0].Name), _context).IsSuccess)
        {
            Flag(Severity.Wrong, "succès", $"Le succès {id} peut être complété deux fois.");
        }
    }

    private void CheckContent(string id)
    {
        if (Node(id) is not { } node)
        {
            return;
        }

        foreach (var (field, text) in new[] { ("récit", node.Narrative), ("intro", node.Intro) })
        {
            if (text is null)
            {
                continue;
            }

            foreach (var language in new[] { "fr", "en" })
            {
                if (!text.TryGetValue(language, out var value) || string.IsNullOrWhiteSpace(value))
                {
                    Flag(Severity.Missing, "contenu", $"Texte « {field} » sans version {language}.");
                }
            }
        }

        if (node.IsEncounter)
        {
            if (node.Map is null)
            {
                Flag(Severity.Missing, "contenu", "Rencontre sans carte.");
            }

            foreach (var placement in node.Setup?.Combatants ?? [])
            {
                var family = placement.Ref ?? placement.Family;
                if (family is not null && !family.StartsWith("figure:", StringComparison.Ordinal) && _context.Catalog.FindCombatant(family) is null && _context.Catalog.LowestCardFor(family) is null)
                {
                    Flag(Severity.Wrong, "contenu", $"Combattant inconnu du catalogue : {family}.");
                }
            }
        }
    }

    // ---- Technique: replay, export/import ----

    private GameState? Replay(int count)
    {
        var result = GameEngine.Replay(_context, _persona.Party, _history.Take(count));
        return result.IsSuccess ? result.Value : null;
    }

    protected virtual void CheckReplay()
    {
        var replayed = Replay(_history.Count);
        if (replayed is null)
        {
            Flag(Severity.Blocking, "technique", "Le journal de commandes ne se rejoue pas.");
        }
        else if (Snapshot(replayed) != Snapshot(State))
        {
            Flag(Severity.Wrong, "technique", "Le rejeu du journal ne redonne pas le même état (non déterministe).");
        }
    }

    protected virtual void ExportImport(string when)
    {
        var json = JsonSerializer.Serialize(State, JsonDefaults.FileOptions);
        var back = JsonSerializer.Deserialize<GameState>(json, JsonDefaults.FileOptions)!;
        if (JsonSerializer.Serialize(back, JsonDefaults.FileOptions) != json)
        {
            Flag(Severity.Wrong, "technique", $"Export puis import ({when}) : l'état diffère.");
        }

        State = back;
    }

    protected static string? Snapshot(GameState? state) => state is null ? null : JsonSerializer.Serialize(state, JsonDefaults.FileOptions);

    // ---- Helpers ----

    protected Node? Node(string? id)
    {
        var scenario = State.Bounty is { } b && _context.Bounties.TryGetValue(b.Scenario, out var bounty) ? bounty : _context.Scenario;
        return scenario.Nodes.FirstOrDefault(n => n.Id == id) ?? _context.Scenario.Nodes.FirstOrDefault(n => n.Id == id);
    }

    protected void Flag(Severity severity, string oracle, string detail)
    {
        var node = State.Encounter?.Node ?? State.Campaign.CurrentNode ?? "?";
        if (Anomalies.Count(a => a.Detail == detail && a.Node == node) < 1)
        {
            Anomalies.Add(new Anomaly(severity, oracle, node, _history.Count, detail));
        }
    }

    protected string Describe() => State.Prompt is { } p
        ? $"question {p.Kind}, {p.Options.Count} options, max {p.Max}"
        : State.Encounter is { } e ? $"rencontre {(e.Ended ? "finie" : "en cours")}, aucune question" : "aucune question, hors rencontre";

    protected static void Count(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;
}

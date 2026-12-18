global using LocalizedText = System.Collections.Generic.IReadOnlyDictionary<string, string>;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Storage;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Features.Rooms;
using Taleweaver.UnitTests.Bench;

namespace Taleweaver.IntegrationTests.Bench;

/// <summary>One phone of the bench (spec §3.2 BenchSeat): its seat, its token, what it saw and did.</summary>
public sealed class BenchSeat
{
    public required string Name { get; init; }

    public required string Id { get; set; }

    public required HttpClient Phone { get; init; }

    public List<string> Adventurers { get; } = [];

    public Dictionary<string, int> Requests { get; } = [];

    public int Leaks { get; set; }

    public int Gaps { get; set; }

    public int Views { get; set; }

    public int Reconnections { get; set; }
}

/// <summary>
/// The bench at the API level (spec §3.1): the bot GM plays through the server (<see cref="GameRunner"/>, the path of
/// every GM endpoint, which notifies the room), a bot per seat joins the room by HTTP from a phone address, asks
/// what its persona would, reads its view; the oracles of §5.7 run on what each phone receives.
/// </summary>
public sealed class ApiBenchRunner : BenchRunner
{
    private const string PhoneAddress = "192.168.1.20";
    private static readonly string[] Colors = ["rose", "blue", "green", "amber"];

    private readonly Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> _factory;
    private readonly HttpClient _gm;
    private string _game;
    private string _code = "";
    private int _commands;
    private int _lastPath;

    private ApiBenchRunner(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, GameContext context, BenchPlan plan, Game game)
        : base(context, plan, game.State)
    {
        _factory = factory;
        _gm = factory.CreateClient();
        _game = game.Id;
    }

    public List<BenchSeat> Seats { get; } = [];

    public Dictionary<string, int> RequestOutcomes { get; } = [];

    public static async Task<ApiBenchRunner> CreateAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory, BenchPlan plan, IReadOnlyDictionary<string, Scenario> bounties)
    {
        var services = factory.Services.CreateScope().ServiceProvider;
        var runner = services.GetRequiredService<GameRunner>();
        var started = await runner.StartAsync("um1:scenario/act1", plan.Persona.Party, plan.Persona.Options, CancellationToken.None);
        var game = started.Value;
        var scenario = (await services.GetRequiredService<IContentStore>().GetScenarioAsync(game.Scenario, CancellationToken.None))!;
        var catalog = await services.GetRequiredService<CatalogProvider>().GetAsync(CancellationToken.None);
        var context = new GameContext(scenario, catalog, new SeededRandomSource(game.Seed)) { Bounties = bounties, Options = plan.Persona.Options };
        var bench = new ApiBenchRunner(factory, context, plan, game);
        await bench.OpenRoomAsync(fresh: true);
        return bench;
    }

    private GameRunner Runner => _runner ??= _factory.Services.CreateScope().ServiceProvider.GetRequiredService<GameRunner>();

    private GameRunner? _runner;

    private static T Wait<T>(Task<T> task) => task.GetAwaiter().GetResult();

    // ---- Room and seats ----

    private async Task OpenRoomAsync(bool fresh)
    {
        var room = await Read<RoomView>(await _gm.PostAsync($"/api/games/{_game}/room", null));
        _code = room.Code;
        var autonomy = _persona.Id is "P1" or "P9" or "P15" ? RoomAutonomy.FreeInventory : RoomAutonomy.ValidateAll;
        await _gm.PutAsJsonAsync($"/api/games/{_game}/room/settings", new RoomEndpoints.SettingsRequest(autonomy), JsonDefaults.Options);
        var party = State.Campaign.Party.Select(m => m.Name).ToList();
        if (fresh)
        {
            for (var i = 0; i < _persona.Players; i++)
            {
                var phone = _factory.CreateClient();
                phone.DefaultRequestHeaders.Add("X-Forwarded-For", PhoneAddress);
                Seats.Add(new BenchSeat { Name = $"Joueur {i + 1}", Id = "", Phone = phone });
            }
        }

        foreach (var seat in Seats)
        {
            seat.Phone.DefaultRequestHeaders.Authorization = null;
            var joined = await Read<RoomEndpoints.JoinResponse>(await seat.Phone.PostAsJsonAsync($"/api/rooms/{_code}/seats",
                new RoomEndpoints.JoinRequest(seat.Name, Colors[Seats.IndexOf(seat) % Colors.Length]), JsonDefaults.Options));
            seat.Id = joined.SeatId;
            seat.Phone.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Seat", joined.SeatToken);
            CheckLeaks(seat, JsonSerializer.Serialize(joined.View, JsonDefaults.Options));
        }

        // The adventurers dealt round the table (P7, P8, P9: a player holds several)
        foreach (var seat in Seats)
        {
            seat.Adventurers.Clear();
        }

        for (var i = 0; i < party.Count; i++)
        {
            Seats[i % Seats.Count].Adventurers.Add(party[i]);
        }

        foreach (var seat in Seats)
        {
            var assigned = await _gm.PutAsJsonAsync($"/api/games/{_game}/room/seats/{seat.Id}/adventurers", new RoomEndpoints.AssignRequest(seat.Adventurers), JsonDefaults.Options);
            if (!assigned.IsSuccessStatusCode)
            {
                Flag(Severity.Wrong, "sièges", $"Attribution refusée : {(int)assigned.StatusCode}.");
            }
        }

        if (_persona.Id is "P1" or "P9" && Seats.Count > 0)
        {
            await _gm.PutAsJsonAsync($"/api/games/{_game}/room/seats/{Seats[0].Id}/trust", new RoomEndpoints.TrustRequest([PlayerCommand.MoveItem]), JsonDefaults.Options);
        }

        if (fresh)
        {
            await RefusalsAsync();
        }
    }

    /// <summary>What a phone must not do (spec §5.7, last point).</summary>
    private async Task RefusalsAsync()
    {
        var phone = Seats[0].Phone;
        if ((await phone.GetAsync($"/api/games/{_game}")).IsSuccessStatusCode)
        {
            Flag(Severity.Wrong, "confidentialité", "Un téléphone lit l'état complet de la partie (route MJ).");
        }

        if ((await phone.PostAsync($"/api/games/{_game}/room/requests/accept-all", null)).IsSuccessStatusCode)
        {
            Flag(Severity.Wrong, "confidentialité", "Un téléphone valide les demandes à la place du MJ.");
        }

        var stranger = _factory.CreateClient();
        stranger.DefaultRequestHeaders.Add("X-Forwarded-For", PhoneAddress);
        if ((await stranger.PostAsJsonAsync($"/api/rooms/{_code}/me/requests", new PlayerCommand(PlayerCommand.Stamina, Adventurer: State.Campaign.Party[0].Name, Amount: 1), JsonDefaults.Options)).IsSuccessStatusCode)
        {
            Flag(Severity.Wrong, "refus", "Une demande sans siège est acceptée.");
        }

        if (Seats.Count > 1 && Seats[1].Adventurers.FirstOrDefault() is { } other)
        {
            var response = await phone.PostAsJsonAsync($"/api/rooms/{_code}/me/requests", new PlayerCommand(PlayerCommand.LearnDiscipline, Adventurer: other, Discipline: "x"), JsonDefaults.Options);
            if (response.IsSuccessStatusCode)
            {
                Flag(Severity.Wrong, "refus", "Un siège agit sur l'aventurier d'un autre siège.");
            }
        }
    }

    // ---- GM commands through the server ----

    protected override Result<GameState> Apply(GameCommand command)
    {
        var result = Wait(Runner.ExecuteAsync(_game, command, CancellationToken.None));
        return result.IsSuccess ? result.Value.State : result.Error!;
    }

    protected override void AfterCommand(GameCommand command)
    {
        // Every 7 commands, and at each new step: what every phone receives (cost: one view per seat)
        if (++_commands % 25 != 0 && Path.Count == _lastPath)
        {
            return;
        }

        _lastPath = Path.Count;
        foreach (var seat in Seats)
        {
            ReadView(seat);
        }
    }

    private PlayerView? ReadView(BenchSeat seat)
    {
        var response = Wait(seat.Phone.GetAsync($"/api/rooms/{_code}/me"));
        if (!response.IsSuccessStatusCode)
        {
            Flag(Severity.Wrong, "sièges", $"{seat.Name} ne lit plus sa vue : {(int)response.StatusCode}.");
            return null;
        }

        var json = Wait(response.Content.ReadAsStringAsync());
        seat.Views++;
        CheckLeaks(seat, json);
        var view = JsonSerializer.Deserialize<PlayerView>(json, JsonDefaults.Options)!;
        CheckConsistency(seat, view);
        return view;
    }

    /// <summary>The hidden texts of the step (GM notes, hidden rules, secret Achievements; the question asked is read aloud, often in the narrative too): none on a phone, until the game makes it public (an Achievement completed, the end condition reached, worded like its Exit).</summary>
    private void CheckLeaks(BenchSeat seat, string json)
    {
        var node = Node(State.Encounter?.Node ?? State.Campaign.CurrentNode);
        var secrets = new List<LocalizedText?> { node?.GmNote };
        secrets.AddRange(node?.HiddenRules.Select(r => r.Text) ?? []);
        secrets.AddRange(node?.Achievements.Where(a => State.Campaign.Achievements.All(c => c.Id != a.Id)).Select(a => a.HiddenText) ?? []);
        secrets.AddRange(node?.Tokens.Values.Select(t => t.Activation) ?? []);
        var ended = State.Log.Where(l => l.Code is "encounterEnd" or "encounterContinues").Select(l => l.Text).OfType<LocalizedText>().SelectMany(t => t.Values).ToHashSet();
        var shown = Strings(JsonSerializer.Deserialize<JsonElement>(json)).ToList();
        foreach (var text in secrets.OfType<LocalizedText>().SelectMany(t => t.Values).Where(v => v.Length >= 30 && !ended.Contains(v)))
        {
            // The whole text, decoded: two texts often share their first words ("An Adventurer finds and ends their turn on…")
            if (shown.Any(s => s.Contains(text, StringComparison.Ordinal)))
            {
                seat.Leaks++;
                Flag(Severity.Blocking, "confidentialité", $"Texte caché de l'étape dans la vue de {seat.Name} ({text.Length} caractères).");
            }
        }

        foreach (var key in new[] { "\"variables\"", "\"prompt\"", "\"aiSteps\"", "\"gmNote\"", "\"hiddenRules\"", "\"pendingActions\"" })
        {
            if (json.Contains(key, StringComparison.Ordinal))
            {
                seat.Leaks++;
                Flag(Severity.Blocking, "confidentialité", $"Champ {key} dans la vue de {seat.Name}.");
            }
        }
    }

    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString()!],
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => Strings(p.Value)),
        _ => [],
    };

    /// <summary>What the phone shows equals the state (spec §5.7 "cohérence").</summary>
    private void CheckConsistency(BenchSeat seat, PlayerView view)
    {
        var state = Wait(Runner.LoadAsync(_game, CancellationToken.None)).Value.State;
        void Gap(string what)
        {
            seat.Gaps++;
            Flag(Severity.Wrong, "cohérence", $"{seat.Name} : {what}");
        }

        if (view.Gold != state.Campaign.Gold)
        {
            Gap($"or {view.Gold} au lieu de {state.Campaign.Gold}.");
        }

        var mine = view.Adventurers.Select(a => a.Name).OrderBy(n => n).ToList();
        var held = seat.Adventurers.Where(n => state.Campaign.Party.Any(m => m.Name == n)).OrderBy(n => n).ToList();
        if (!mine.SequenceEqual(held))
        {
            Gap($"aventuriers {string.Join(", ", mine)} au lieu de {string.Join(", ", held)}.");
        }

        foreach (var shown in view.Adventurers)
        {
            if (state.Campaign.Party.FirstOrDefault(m => m.Name == shown.Name) is not { } real)
            {
                continue;
            }

            if (shown.Damage != real.Damage || shown.Xp != real.Xp || shown.Disciplines.Count != real.Disciplines.Count
                || !shown.Equipped.Select(i => i.Id).Order().SequenceEqual(real.Equipped.Select(i => i.Id).Order()))
            {
                Gap($"fiche de {shown.Name} différente de l'état (PV, XP, Disciplines ou objets).");
            }
        }

        var others = view.Party.Where(p => !p.Mine).Select(p => p.Name);
        if (view.Adventurers.Any(a => others.Contains(a.Name)))
        {
            seat.Leaks++;
            Flag(Severity.Blocking, "confidentialité", $"{seat.Name} reçoit la fiche d'un aventurier qu'il ne tient pas.");
        }
    }

    // ---- Phones between encounters ----

    protected override void BetweenEncounters()
    {
        foreach (var seat in Seats)
        {
            if (ReadView(seat) is not { } view)
            {
                continue;
            }

            foreach (var command in Wishes(seat, view).Take(3))
            {
                Ask(seat, command);
            }

            if (_persona.Chaotic && view.Shop?.FirstOrDefault() is { } ware && seat.Adventurers.FirstOrDefault() is { } owner)
            {
                // Asked then cancelled: gone from the GM's queue
                var asked = Ask(seat, new PlayerCommand(PlayerCommand.BuyItem, Item: ware.Item, Owner: owner));
                if (asked?.Requests.LastOrDefault(r => r.Status == RequestStatus.Pending) is { } pending)
                {
                    var cancelled = Wait(seat.Phone.DeleteAsync($"/api/rooms/{_code}/me/requests/{pending.Id}"));
                    Count(seat.Requests, cancelled.IsSuccessStatusCode ? "annulée" : "annulation refusée");
                    var room = Wait(Read<RoomView>(Wait(_gm.GetAsync($"/api/games/{_game}/room"))));
                    if (room.Requests.Any(r => r.Id == pending.Id && r.Status == RequestStatus.Pending))
                    {
                        Flag(Severity.Wrong, "demandes", "Une demande annulée reste dans la file du MJ.");
                    }
                }
            }

            if (_persona.Irregular && seat == Seats[^1] && _commands % 3 == 0)
            {
                Reconnect(seat);
            }
        }

        Validate();
        State = Wait(Runner.LoadAsync(_game, CancellationToken.None)).Value.State;
        _history.Clear();
        _history.AddRange(Wait(Runner.LoadAsync(_game, CancellationToken.None)).Value.Commands);
        _logSeen = Math.Min(_logSeen, State.Log.Count);
        Observe();
        Invariants();
    }

    /// <summary>What the seat's players want, as the persona plays (spec §4, phones).</summary>
    private IEnumerable<PlayerCommand> Wishes(BenchSeat seat, PlayerView view)
    {
        if (_persona.Id is "P6" or "P13")
        {
            yield break; // passive players: the GM does it all
        }

        foreach (var adventurer in view.Adventurers.Where(a => !a.Injured))
        {
            var left = adventurer.Xp - adventurer.Disciplines.Sum(d => d.Xp);
            if (left > 0)
            {
                var known = adventurer.Disciplines.Select(d => d.Id).ToHashSet();
                var discipline = _context.Catalog.Packs.SelectMany(p => p.Disciplines)
                    .Where(d => !d.Story && d.Level == 1 && d.Tree is not (Discipline.ExaltedTree or Discipline.FamiliarTree) && !known.Contains(d.Id))
                    .OrderBy(_ => _dice.Next()).FirstOrDefault();
                if (discipline is not null)
                {
                    yield return new PlayerCommand(PlayerCommand.LearnDiscipline, Adventurer: adventurer.Name, Discipline: discipline.Id);
                }
            }

            if (view.Shop?.Where(i => i.Price <= view.Gold).OrderBy(_ => _dice.Next()).FirstOrDefault() is { } ware && _dice.Next(2) == 0)
            {
                yield return new PlayerCommand(PlayerCommand.BuyItem, Item: ware.Item, Owner: adventurer.Name);
            }

            if (adventurer.Equipped.FirstOrDefault() is { } item && view.Party.FirstOrDefault(p => p.Name != adventurer.Name) is { } friend && _dice.Next(3) == 0)
            {
                yield return new PlayerCommand(PlayerCommand.MoveItem, Item: item.Id, Owner: friend.Name);
            }
        }

        if (_persona.Chaotic && view.Shop?.OrderByDescending(i => i.Price).FirstOrDefault() is { } dear && dear.Price > view.Gold && seat.Adventurers.FirstOrDefault() is { } buyer)
        {
            yield return new PlayerCommand(PlayerCommand.BuyItem, Item: dear.Item, Owner: buyer); // must be refused: not enough gold
        }
    }

    private PlayerView? Ask(BenchSeat seat, PlayerCommand command)
    {
        var response = Wait(seat.Phone.PostAsJsonAsync($"/api/rooms/{_code}/me/requests", command, JsonDefaults.Options));
        Count(seat.Requests, $"{command.Type} {(response.IsSuccessStatusCode ? "envoyée" : "refusée")}");
        if (!response.IsSuccessStatusCode)
        {
            var body = Wait(response.Content.ReadAsStringAsync());
            if (!body.Contains("\"title\"", StringComparison.Ordinal) && !body.Contains("\"detail\"", StringComparison.Ordinal))
            {
                Flag(Severity.Missing, "demandes", $"Refus d'une demande {command.Type} sans raison lisible ({(int)response.StatusCode}).");
            }

            return null;
        }

        return Wait(response.Content.ReadFromJsonAsync<PlayerView>(JsonDefaults.Options));
    }

    /// <summary>The bot GM goes through the queue: all at once, or one by one (the chaotic table: one in two refused).</summary>
    private void Validate()
    {
        var room = Wait(Read<RoomView>(Wait(_gm.GetAsync($"/api/games/{_game}/room"))));
        var pending = room.Requests.Where(r => r.Status == RequestStatus.Pending).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        var before = Wait(Runner.LoadAsync(_game, CancellationToken.None)).Value.Commands.Count;
        if (!_persona.Chaotic && _dice.Next(2) == 0)
        {
            Wait(_gm.PostAsJsonAsync($"/api/games/{_game}/room/requests/accept-all", new RoomEndpoints.AcceptAllRequest(), JsonDefaults.Options));
        }
        else
        {
            foreach (var request in pending)
            {
                var refuse = _persona.Chaotic && _dice.Next(2) == 0;
                Wait(refuse
                    ? _gm.PostAsJsonAsync($"/api/games/{_game}/room/requests/{request.Id}/refuse", new RoomEndpoints.RefuseRequest("bench"), JsonDefaults.Options)
                    : _gm.PostAsync($"/api/games/{_game}/room/requests/{request.Id}/accept", null));
            }
        }

        var after = Wait(Read<RoomView>(Wait(_gm.GetAsync($"/api/games/{_game}/room"))));
        var resolved = after.Requests.Where(r => pending.Any(p => p.Id == r.Id)).ToList();
        foreach (var request in resolved)
        {
            Count(RequestOutcomes, $"{request.Command.Type} {request.Status}");
        }

        var applied = Wait(Runner.LoadAsync(_game, CancellationToken.None)).Value.Commands.Count - before;
        var accepted = resolved.Count(r => r.Status == RequestStatus.Accepted);
        if (applied != accepted)
        {
            Flag(Severity.Wrong, "demandes", $"{accepted} demande(s) acceptée(s), {applied} commande(s) appliquée(s).");
        }

        if (resolved.Any(r => r.Status == RequestStatus.Pending))
        {
            Flag(Severity.Wrong, "demandes", "Une demande reste en attente après sa validation.");
        }
    }

    /// <summary>A phone gone to sleep: a new client with the same token, the view whole again.</summary>
    private void Reconnect(BenchSeat seat)
    {
        seat.Reconnections++;
        var token = seat.Phone.DefaultRequestHeaders.Authorization;
        var again = _factory.CreateClient();
        again.DefaultRequestHeaders.Add("X-Forwarded-For", PhoneAddress);
        again.DefaultRequestHeaders.Authorization = token;
        var response = Wait(again.GetAsync($"/api/rooms/{_code}/me"));
        if (!response.IsSuccessStatusCode)
        {
            Flag(Severity.Wrong, "sièges", $"Reconnexion de {seat.Name} refusée : {(int)response.StatusCode}.");
        }
    }

    // ---- Defeats, replay, export ----

    protected override void RestartLastEncounter()
    {
        var restarted = Wait(Runner.RestartAsync(_game, fromLastEncounter: true, CancellationToken.None));
        if (!restarted.IsSuccess)
        {
            Flag(Severity.Blocking, "défaites", $"Reprise de la dernière rencontre refusée : {restarted.Error!.Code}.");
            base.RestartLastEncounter();
            return;
        }

        var old = _code;
        _game = restarted.Value.Id;
        State = restarted.Value.State;
        _history.Clear();
        _history.AddRange(restarted.Value.Commands);
        _logSeen = State.Log.Count;
        _encounterTurns = 0;
        _tokensDone = false;
        Path.Add($"↺ reprise de la rencontre {State.Encounter?.Node ?? State.Campaign.CurrentNode}");

        // The phones must come back too (spec §5.7): the room of the game before, or a room of the new one
        var room = Wait(_gm.GetAsync($"/api/games/{_game}/room"));
        if (!room.IsSuccessStatusCode)
        {
            Flag(Severity.Missing, "sièges", "Après la reprise d'une rencontre, la nouvelle partie n'a plus de room : le MJ rouvre la room et chaque joueur rescanne.");
            Task.Run(() => OpenRoomAsync(fresh: false)).GetAwaiter().GetResult();
        }
        else if (Wait(Seats[0].Phone.GetAsync($"/api/rooms/{old}/me")).StatusCode == HttpStatusCode.OK)
        {
            _code = Wait(Read<RoomView>(room)).Code;
        }
    }

    protected override void CheckReplay()
    {
        var game = Wait(Runner.LoadAsync(_game, CancellationToken.None)).Value;
        var from = game.Checkpoints.LastOrDefault() ?? game.Baseline;
        var replayed = from is null
            ? GameEngine.Replay(_context, game.Party, game.Commands)
            : GameEngine.Replay(_context, from.State, game.Commands.Skip(from.CommandCount));
        if (!replayed.IsSuccess)
        {
            Flag(Severity.Blocking, "technique", "La partie du serveur ne se rejoue pas.");
        }
        else if (Snapshot(replayed.Value) != Snapshot(game.State))
        {
            Flag(Severity.Wrong, "technique", "Le rejeu de la partie du serveur ne redonne pas son état.");
        }
    }

    protected override void ExportImport(string when)
    {
        var exported = Wait(_gm.GetAsync($"/api/games/{_game}/export"));
        if (!exported.IsSuccessStatusCode)
        {
            Flag(Severity.Wrong, "technique", $"Export refusé ({when}).");
            return;
        }

        var game = Wait(exported.Content.ReadFromJsonAsync<Game>(JsonDefaults.FileOptions))!;
        var imported = Wait(_gm.PostAsJsonAsync("/api/games/import", game, JsonDefaults.Options));
        if (!imported.IsSuccessStatusCode)
        {
            Flag(Severity.Wrong, "technique", $"Import refusé ({when}) : {(int)imported.StatusCode} {Wait(imported.Content.ReadAsStringAsync())}.");
            return;
        }

        var view = Wait(imported.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options))!;
        if (Snapshot(view.State) != Snapshot(game.State))
        {
            Flag(Severity.Wrong, "technique", $"Export puis import ({when}) : l'état diffère.");
        }

        if (Wait(_gm.GetAsync($"/api/games/{view.Id}/room")).IsSuccessStatusCode)
        {
            Count(RequestOutcomes, "room conservée à l'import");
        }
    }

    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{response.RequestMessage?.RequestUri} : {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }

        return (await response.Content.ReadFromJsonAsync<T>(JsonDefaults.Options))!;
    }
}

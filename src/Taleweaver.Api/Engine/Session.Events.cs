using System.Text.Json;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>Events of the encounter: trigger → conditions → actions (data model §3.6).</summary>
internal sealed partial class Session
{
    /// <summary>Fires the encounter's events matching the trigger, in scenario order; their actions run next.</summary>
    private void Fire(Func<ScenarioEvent, bool> matches)
    {
        if (State.Encounter is not { Ended: false } encounter)
        {
            return;
        }

        var actions = new List<ScenarioAction>();
        foreach (var ev in EncounterNode.Events.Where(matches))
        {
            // Once per Adventurer: remembered with its author ("ev-chest@Rook"); unknown, it is not held back
            var firedBy = ev.OncePerAdventurer == true && _author is { } author ? ev.Id + "@" + author : null;
            if ((ev.Once == true && encounter.FiredEvents.Contains(ev.Id))
                || (firedBy is not null && encounter.FiredEvents.Contains(firedBy))
                || !ev.Conditions.All(IsTrue))
            {
                continue;
            }

            encounter.FiredEvents.Add(ev.Id);
            if (firedBy is not null)
            {
                encounter.FiredEvents.Add(firedBy);
            }

            if (ev.HiddenText is not null)
            {
                Log("hiddenText", ev.HiddenText, Args(("event", ev.Id)));
            }

            actions.AddRange(ev.Actions);
        }

        Push(WithAuthor(actions));
    }

    /// <summary>
    /// An Adventurer activates a token (or a text says to read it). Totems and loot are discarded once read
    /// (rulebook p. 17); objectives stay until a removeToken.
    /// </summary>
    /// <param name="mode">How it was activated; null: the first mode of its rule (the GM's default).</param>
    private void ActivateToken(string key, string? mode = null)
    {
        mode ??= ModesOf(key).FirstOrDefault();
        Encounter.ActivatedTokens.Add(key);
        Log("tokenActivated", args: Args(("token", key), ("mode", ModesOf(key).Count > 1 ? mode : null)));
        Fire(e => e.Trigger.On == "tokenActivated" && e.Trigger.Token?.Contains(key) == true
                  && (e.Trigger.Mode is null || e.Trigger.Mode == mode));
        if (key.StartsWith("totem:", StringComparison.Ordinal) || key.StartsWith("loot:", StringComparison.Ordinal))
        {
            foreach (var token in Encounter.Tokens.Where(t => t.Key == key && !t.Removed))
            {
                token.Removed = true;
                Log("tokenDiscarded", args: Args(("id", token.Id), ("token", key)));
            }
        }
    }

    /// <summary>The activation modes the encounter gives a token (none when it says nothing).</summary>
    private IReadOnlyList<string> ModesOf(string key) =>
        State.Encounter is not null && EncounterNode.Tokens.TryGetValue(key, out var rule) ? rule.Mode ?? [] : [];

    private bool IsTrue(EventCondition condition)
    {
        if (condition.Not is { } not && IsTrue(not))
        {
            return false;
        }

        if (condition.All is { } all && !all.All(IsTrue))
        {
            return false;
        }

        if (condition.Any is { } any && !any.Any(IsTrue))
        {
            return false;
        }

        if (condition.EndConditionActive is { } end && State.Encounter?.ActiveEndConditions.Contains(end) != true)
        {
            return false;
        }

        return condition.Var is null || Compare(Variable(condition.Var), condition.Op ?? "==", condition.Value);
    }

    /// <summary>Built-in variables (§3.5, §3.8), then the scenario's own.</summary>
    private JsonElement? Variable(string name)
    {
        var (prefix, rest) = name.IndexOf('.') is var dot and > 0 ? (name[..dot], name[(dot + 1)..]) : (name, "");
        // Read between encounters too (Story Round exits): what only an encounter has is then 0 or false
        var encounter = State.Encounter;
        object? value = prefix switch
        {
            "round" => encounter?.Round ?? 0,
            "urgency" => encounter?.Urgency ?? 0,
            "gold" => State.Campaign.Gold,
            // The encounter played before this node (the last visited is the current one)
            "lastEncounter" => LastEncounter(),
            // Combatant Loot cards drawn in this encounter, by the whole party (gainXp "amountPer" counts each one's)
            "lootCollected" => encounter?.LootCollected.Values.Sum() ?? 0,
            "counter" => State.Campaign.Counters.FirstOrDefault(c => c.Id == rest)?.Value ?? 0,
            "carried" => State.Campaign.Carried.Any(c => c.Id == rest && c.Carrier is not null),
            "lost" => State.Campaign.Carried.Any(c => c.Id == rest && c.Lost),
            "placed" => encounter?.PlacedDiagrams.Contains(rest) == true,
            "activated" => encounter?.ActivatedTokens.Contains(rest) == true,
            "hiddenCard" => State.Campaign.RevealedHiddenCards.Contains(rest),
            // "inParty.Zafir": still a party member (a story may have taken them away)
            "inParty" => State.Campaign.Party.Any(a => string.Equals(a.Name, rest, StringComparison.OrdinalIgnoreCase)),
            // "fallen.Rook": Defeated, and not brought back since
            "fallen" => State.Campaign.Party.Any(a => a.Defeated && string.Equals(a.Name, rest, StringComparison.OrdinalIgnoreCase)),
            "revealed" => encounter?.RevealedAreas.Contains(rest) == true,
            "defeated" or "alive" or "damage" when encounter is null => 0,
            "damage" => Alive().Where(c => IsOfFamily(c, rest)).Sum(c => c.Damage),
            "defeated" => Encounter.Combatants.Count(c => c.Defeated && (c.Family == rest || BaseFamilyOf(c) == rest)),
            // Those still under the fog are left to defeat: "none alive" is not true before they appeared
            "alive" when rest.StartsWith("side:", StringComparison.Ordinal) => CountOfSide(rest["side:".Length..]),
            "alive" => Alive().Count(c => IsOpponent(c) && (c.Family == rest || BaseFamilyOf(c) == rest)) + Encounter.Waiting.Count(w => FamilyToCome(w.Action) == rest),
            _ => null,
        };
        if (value is not null)
        {
            return JsonSerializer.SerializeToElement(value);
        }

        return State.Campaign.Variables.TryGetValue(name, out var stored) ? stored : null;
    }

    private string? LastEncounter() =>
        State.Campaign.VisitedNodes.SkipLast(1).LastOrDefault(id => Scenario.Nodes.FirstOrDefault(n => n.Id == id)?.IsEncounter == true);

    private int CountOfSide(string side) =>
        Alive().Count(c => SideOf(c) == side) + Encounter.Waiting.Count(w => (ExtraString(w.Action, "side") ?? EnemiesSide) == side);

    private string? FamilyToCome(ScenarioAction action) =>
        action.Family ?? (action.Ref is { } id && Catalog.FindCombatant(id) is { } card && !AllyRules.IsCommand(card) ? card.Family : null);

    private static bool Compare(JsonElement? actual, string op, JsonElement? expected)
    {
        if (actual is { ValueKind: JsonValueKind.Number } a && expected is { ValueKind: JsonValueKind.Number } e)
        {
            var (x, y) = (a.GetDouble(), e.GetDouble());
            return op switch
            {
                "==" => x == y,
                "!=" => x != y,
                "<" => x < y,
                "<=" => x <= y,
                ">" => x > y,
                ">=" => x >= y,
                _ => false,
            };
        }

        // Booleans and text: equality only. A variable never set equals false.
        var left = actual?.GetRawText() ?? "false";
        var right = expected?.GetRawText() ?? "null";
        return op switch
        {
            "==" => left == right,
            "!=" => left != right,
            _ => false,
        };
    }
}

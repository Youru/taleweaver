using System.Text.Json;
using Taleweaver.Api.Common;

namespace Taleweaver.Api.Engine;

/// <summary>
/// The Adventure Sheet copied before a game started midway (midway-start-spec §3.2). A part not given is kept as it
/// is; the lists given replace the sheet's.
/// </summary>
public sealed record MidwaySheet
{
    public int? Gold { get; init; }

    /// <summary>Flags and the scenario's campaign variables: true, a number, a text; null takes one away.</summary>
    public IReadOnlyDictionary<string, JsonElement?>? Variables { get; init; }

    [KeptWhenEmpty]
    public IReadOnlyList<SheetAchievement>? Achievements { get; init; }

    [KeptWhenEmpty]
    public IReadOnlyList<string>? UnlockedUpgrades { get; init; }

    /// <summary>Hidden Cards already revealed, "size:code" as the hiddenCard condition reads them.</summary>
    [KeptWhenEmpty]
    public IReadOnlyList<string>? RevealedHiddenCards { get; init; }

    /// <summary>Catalogue ids of the items in the Party Stash.</summary>
    [KeptWhenEmpty]
    public IReadOnlyList<string>? Stash { get; init; }
}

/// <summary>An Achievement ticked on the sheet; who completed it is optional, as on paper.</summary>
public sealed record SheetAchievement(string Id, string? Adventurer = null);

/// <summary>One adventurer as their sheet says (midway-start-spec §3.3). A part not given is kept as it is.</summary>
public sealed record AdventurerSheet
{
    public required string Adventurer { get; init; }

    /// <summary>XP not spent, as written on the sheet; the Disciplines' cost comes on top.</summary>
    public int? Xp { get; init; }

    [KeptWhenEmpty]
    public IReadOnlyList<string>? Disciplines { get; init; }

    [KeptWhenEmpty]
    public IReadOnlyList<string>? Equipped { get; init; }

    [KeptWhenEmpty]
    public IReadOnlyList<string>? Pack { get; init; }

    public bool? Injured { get; init; }

    public bool? Unselectable { get; init; }
}

/// <summary>What the GM is told before setting out midway, and what never stops them (midway-start-spec §1).</summary>
public static class MidwayCodes
{
    public const string NoEntryNode = "Midway.NoEntryNode";

    /// <summary>More members than the Active Group holds, and none chosen.</summary>
    public const string ChooseActiveGroup = "Midway.ChooseActiveGroup";

    /// <summary>The entry node inherits a board from the one before (a kept board): to be set up by hand.</summary>
    public const string KeptBoard = "Midway.KeptBoard";

    /// <summary>The sheet comes from a file: to be checked against the table before setting out.</summary>
    public const string Imported = "Midway.Imported";

    /// <summary>The imported file came from another scenario: the step is still to be chosen, its own values were left.</summary>
    public const string OtherScenario = "Midway.OtherScenario";
}

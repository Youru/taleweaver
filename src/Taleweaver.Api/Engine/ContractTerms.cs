using System.Globalization;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>
/// The terms of a company's contract (crawl-spec C2, C3, C6): the Vanguard's deadline in rounds, the affixes, the
/// conclusion's bonus. Read from the game's journal, so nothing new is kept in the replayed state for them.
/// </summary>
public static class ContractTerms
{
    /// <summary>
    /// Rounds allowed per encounter of the contract (C2). The Crawl Book tells of a time frame without a number: 6 is
    /// a full encounter played without dawdling. Counted on every encounter of the contract, branches included.
    /// </summary>
    public const int RoundsPerEncounter = 6;

    /// <summary>With the "pursuit" affix: a shorter deadline, a bonus half as large again.</summary>
    public const int PursuitRoundsPerEncounter = 4;

    /// <summary>The deadline of a contract of so many encounters, in rounds played in all.</summary>
    public static int RoundLimit(int encounters, string? affix) =>
        Math.Max(1, encounters) * (affix == ContractAffixes.Pursuit ? PursuitRoundsPerEncounter : RoundsPerEncounter);

    /// <summary>
    /// The rounds played so far in the contract, every encounter added (a lost encounter tried again counts again):
    /// the highest round each encounter reached.
    /// </summary>
    public static int RoundsPlayed(GameState state)
    {
        int total = 0, current = 0;
        foreach (var line in state.Log)
        {
            switch (line.Code)
            {
                case "encounter":
                    total += current;
                    current = 0;
                    break;
                case "roundStart" when line.Args?.GetValueOrDefault("round") is { } round
                                       && int.TryParse(round, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number):
                    current = Math.Max(current, number);
                    break;
            }
        }

        return total + current;
    }

    /// <summary>
    /// The conclusion's bonus (the Vanguard's pay): the Gold gained after the last encounter ended, that is its reward
    /// and the conclusion's scene.
    /// </summary>
    public static int ConclusionGold(GameState state)
    {
        var last = state.Log.FindLastIndex(l => l.Code == "encounterEnd");
        return state.Log.Skip(last + 1)
            .Where(l => l.Code == "gainGold")
            .Sum(l => int.TryParse(l.Args?.GetValueOrDefault("amount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) ? amount : 0);
    }

    /// <summary>Was an adventurer Defeated during the contract?</summary>
    public static bool AnyoneDefeated(GameState state) => state.Log.Any(l => l.Code == "adventurerDefeated");

    /// <summary>
    /// What becomes of the bonus of a contract won (C2, C6): kept, withheld when late, raised, or paid in kind.
    /// </summary>
    public static BonusSettlement Settle(GameState state, CompanyLaunch launch)
    {
        var bonus = ConclusionGold(state);
        var rounds = RoundsPlayed(state);
        if (launch.RoundLimit is { } limit && rounds > limit)
        {
            return new BonusSettlement(bonus, -bonus, null, BonusOutcomes.Late);
        }

        return launch.Affix switch
        {
            ContractAffixes.Pursuit => new BonusSettlement(bonus, bonus / 2, null, BonusOutcomes.Raised),
            ContractAffixes.InKind => new BonusSettlement(bonus, -bonus, CompanyContract.LootLevelOfRank(launch.Rank), BonusOutcomes.InKind),
            ContractAffixes.CleanJob when AnyoneDefeated(state) => new BonusSettlement(bonus, -bonus, null, BonusOutcomes.Withheld),
            ContractAffixes.CleanJob => new BonusSettlement(bonus, bonus / 2, null, BonusOutcomes.Raised),
            _ => new BonusSettlement(bonus, 0, null, BonusOutcomes.Kept),
        };
    }
}

/// <summary>The bonus found in the game, the change made to the company's Gold, the item given instead (its Loot Level).</summary>
public sealed record BonusSettlement(int Bonus, int GoldChange, string? ItemTier, string Outcome);

public static class BonusOutcomes
{
    public const string Kept = "kept";

    /// <summary>The deadline was passed: the contract was reassigned, the bonus withheld.</summary>
    public const string Late = "late";

    public const string Raised = "raised";

    /// <summary>Paid in kind: an item of the Rank's Loot Level, to draw, instead of the Gold.</summary>
    public const string InKind = "inKind";

    /// <summary>A clean job that was not: an adventurer fell.</summary>
    public const string Withheld = "withheld";
}

/// <summary>
/// The affixes of a contract (crawl-spec C6): a short list written by hand, narrative and setup only (no figure nor
/// stat added). Drawn by the board's seed.
/// </summary>
public static class ContractAffixes
{
    /// <summary>"At night": the fog covers the whole map at the start, but for the tiles of the starting zones.</summary>
    public const string Night = "night";

    /// <summary>"In pursuit": a shorter deadline (needs the deadline option), a bonus half as large again.</summary>
    public const string Pursuit = "pursuit";

    /// <summary>"Paid in kind": the bonus is an item of the Rank's Loot Level instead of Gold.</summary>
    public const string InKind = "inKind";

    /// <summary>"A clean job": the bonus half as large again if no adventurer falls, none otherwise.</summary>
    public const string CleanJob = "cleanJob";

    public static readonly IReadOnlyList<string> All = [Night, Pursuit, InKind, CleanJob];

    /// <summary>Those that may be drawn: "pursuit" only speaks of a deadline.</summary>
    public static IReadOnlyList<string> Offered(bool deadline) => deadline ? All : [Night, InKind, CleanJob];

    /// <summary>The fog's area of a tile at night.</summary>
    public const string NightAreaPrefix = "night-";

    /// <summary>
    /// The contract at night: every encounter's tile without a fog area gets one of its own, hidden at the start but
    /// for the tiles of a starting zone (the GM reveals them as the adventurers see them).
    /// </summary>
    public static Scenario AtNight(Scenario contract, Catalog? catalog) =>
        contract with { Nodes = contract.Nodes.Select(n => n.IsEncounter && n.Map is { } map ? n with { Map = Dark(map, catalog) } : n).ToList() };

    private static BoardMap Dark(BoardMap map, Catalog? catalog)
    {
        var starts = map.Zones.Where(z => z.Kind is { } kind && kind.StartsWith("start", StringComparison.OrdinalIgnoreCase)).Select(z => z.Rect).ToList();
        var areas = new List<FogArea>(map.Areas);
        var tiles = new List<MapTile>();
        var index = 0;
        foreach (var tile in map.Tiles)
        {
            if (tile.Area is not null)
            {
                tiles.Add(tile);
                continue;
            }

            index++;
            var id = NightAreaPrefix + index.ToString(CultureInfo.InvariantCulture);
            var size = catalog?.FindTile(tile.Ref)?.Size;
            var (w, h) = (size?.W ?? Tile.SquaresPerSide, size?.H ?? Tile.SquaresPerSide);
            var lit = starts.Any(r => r.X < tile.X + w && tile.X < r.X + r.W && r.Y < tile.Y + h && tile.Y < r.Y + r.H);
            areas.Add(new FogArea(id, lit, new Dictionary<string, string>
            {
                ["en"] = $"In the dark {index}",
                ["fr"] = $"Dans le noir {index}",
            }));
            tiles.Add(tile with { Area = id });
        }

        return map with { Tiles = tiles, Areas = areas };
    }
}

using Taleweaver.Api.Content;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Companies;

/// <summary>
/// A contract as the board shows it: nothing hidden (no text of a token, no exit, no reward), only what the cover of a
/// Crawl scenario tells. Safe for the phones too.
/// </summary>
public sealed record ContractCard(
    string Scenario,
    LocalizedText Title,
    int Rank,
    string Kind,
    string? LootLevel,
    int Encounters,
    int Minutes,
    IReadOnlyList<string> Packs,
    bool Done = false);

/// <summary>
/// Where the contracts of a Rank come from (crawl-spec B3: substitution by Rank). Today the Crawl scenarios of the
/// enabled packs; the Bounties (a Bounty of difficulty N as a Rank N contract) will be one more source once crawl-spec
/// §7 q. 2 is settled.
/// </summary>
public interface IContractSource
{
    Task<IReadOnlyList<ContractCard>> ContractsAsync(CancellationToken cancellationToken);
}

/// <summary>Every <c>kind: crawl</c> scenario whose packs are all enabled, work in progress left out.</summary>
public sealed class CrawlScenarioSource(IContentStore content, CatalogProvider catalogs) : IContractSource
{
    /// <summary>The Loot Levels, lowest first (rulebook p. 9).</summary>
    public static readonly IReadOnlyList<string> LootLevels = ["mundane", "common", "uncommon", "rare", "legendary"];

    /// <summary>Rough length of an encounter at the table, to give an idea of the evening.</summary>
    private const int MinutesPerEncounter = 40;

    public async Task<IReadOnlyList<ContractCard>> ContractsAsync(CancellationToken cancellationToken)
    {
        var enabled = (await catalogs.GetAsync(cancellationToken)).Packs.Select(p => p.Id).ToHashSet();
        var cards = new List<ContractCard>();
        foreach (var summary in await content.ListScenariosAsync(cancellationToken))
        {
            if (summary.Kind != "crawl" || summary.Status == "wip" || summary.Rank is not { } rank || !summary.Packs.All(enabled.Contains))
            {
                continue;
            }

            if (await content.GetScenarioAsync(summary.Id, cancellationToken) is not { } scenario)
            {
                continue;
            }

            var encounters = scenario.Nodes.Count(n => n.IsEncounter);
            cards.Add(new ContractCard(scenario.Id, scenario.Title, rank, "crawl", LootLevelOf(scenario), encounters,
                Math.Max(1, encounters) * MinutesPerEncounter, scenario.Packs));
        }

        return cards;
    }

    /// <summary>The highest Loot Level of its encounters, else of its Store.</summary>
    private static string? LootLevelOf(Scenario scenario)
    {
        var levels = scenario.Nodes.Where(n => n.IsEncounter).Select(n => n.LootLevel)
            .Concat(scenario.Store?.Items.SelectMany(i => i.Tiers) ?? [])
            .OfType<string>()
            .Where(l => LootLevels.Contains(l))
            .ToList();
        return levels.Count == 0 ? null : levels.MaxBy(l => LootLevels.ToList().IndexOf(l));
    }
}

/// <summary>
/// The Bounties of the enabled packs as contracts (crawl-spec §7 q. 2, settled on 2026-12-05: the Bounty books "insert"
/// them in Crawl Mode, a Bounty of difficulty N is a Rank N contract). One without a difficulty of 1 to 7 is left out.
/// </summary>
public sealed class BountyScenarioSource(IContentStore content, CatalogProvider catalogs) : IContractSource
{
    public async Task<IReadOnlyList<ContractCard>> ContractsAsync(CancellationToken cancellationToken)
    {
        var enabled = (await catalogs.GetAsync(cancellationToken)).Packs.Select(p => p.Id).ToHashSet();
        var cards = new List<ContractCard>();
        foreach (var summary in await content.ListScenariosAsync(cancellationToken))
        {
            if (summary.Kind != "bounty" || summary.Status == "wip" || !summary.Packs.All(enabled.Contains)
                || await content.GetScenarioAsync(summary.Id, cancellationToken) is not { Difficulty: >= 1 and <= 7 } scenario)
            {
                continue;
            }

            var encounters = scenario.Nodes.Count(n => n.IsEncounter);
            var rank = scenario.Difficulty!.Value;
            cards.Add(new ContractCard(scenario.Id, scenario.Title, rank, "bounty", Taleweaver.Api.Engine.CompanyContract.LootLevelOfRank(rank),
                encounters, Math.Max(1, encounters) * 40, scenario.Packs));
        }

        return cards;
    }
}

/// <summary>The contracts of every source, and the board drawn from them.</summary>
public sealed class ContractCatalog(IEnumerable<IContractSource> sources)
{
    public const int BoardSize = 3;

    public async Task<IReadOnlyList<ContractCard>> AllAsync(CancellationToken cancellationToken)
    {
        var all = new List<ContractCard>();
        foreach (var source in sources)
        {
            all.AddRange(await source.ContractsAsync(cancellationToken));
        }

        return all.GroupBy(c => c.Scenario).Select(g => g.First()).OrderBy(c => c.Rank).ThenBy(c => c.Scenario, StringComparer.Ordinal).ToList();
    }

    /// <summary>The highest Rank offered: the end of an Epic run.</summary>
    public static int MaxRank(IReadOnlyList<ContractCard> all) => all.Count == 0 ? 1 : all.Max(c => c.Rank);

    /// <summary>
    /// Three contracts of the Rank, always the same for a seed and a draw. Those the company already won are not
    /// left out, but come after the others.
    /// </summary>
    public static IReadOnlyList<ContractCard> Draw(IReadOnlyList<ContractCard> all, int rank, ContractBoard board, IReadOnlyCollection<string> won)
    {
        var random = new Random(unchecked(((board.Seed * 31) + rank) * 31 + board.Redraws) & int.MaxValue);
        return all.Where(c => c.Rank == rank)
            .Select(c => c with { Done = won.Contains(c.Scenario) })
            .Select(c => (Card: c, Key: random.Next()))
            .OrderBy(x => x.Card.Done)
            .ThenBy(x => x.Key)
            .Take(BoardSize)
            .Select(x => x.Card)
            .ToList();
    }
}

using Taleweaver.Api.Engine;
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
    bool Done = false,
    string? Affix = null,
    int? RoundLimit = null,
    int? Code = null);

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

/// <summary>
/// The contracts of the generated crawl (crawl-spec C5) for a board: three seeds drawn from the board's own, each
/// contract made, then kept only if the checker finds no error and its packs are enabled.
/// </summary>
public sealed class GeneratedContracts(ContractGenerator generator, CatalogProvider catalogs, ILogger<GeneratedContracts>? logger = null)
{
    /// <summary>The seeds are shown at the table: short numbers.</summary>
    public const int Seeds = 1_000_000;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ContractCard?> _cards = new();

    public static int SeedOf(ContractBoard board, int rank, int index) =>
        (int)(unchecked((uint)((((board.Seed * 31) + rank) * 31 + board.Redraws) * 31 + index) * 2654435761u) % Seeds);

    public async Task<IReadOnlyList<ContractCard>> ForBoardAsync(int rank, ContractBoard board, CancellationToken cancellationToken)
    {
        var cards = new List<ContractCard>();
        for (var i = 0; i < ContractCatalog.BoardSize; i++)
        {
            if (await CardAsync(rank, SeedOf(board, rank, i), cancellationToken) is { } card && cards.All(c => c.Scenario != card.Scenario))
            {
                cards.Add(card);
            }
        }

        return cards;
    }

    public async Task<ContractCard?> CardAsync(int rank, int seed, CancellationToken cancellationToken)
    {
        var id = ContractGenerator.IdOf(rank, seed);
        if (_cards.TryGetValue(id, out var known))
        {
            return known;
        }

        ContractCard? card = null;
        if (await generator.GenerateAsync(rank, seed, cancellationToken) is { } scenario)
        {
            var catalog = await catalogs.GetAsync(cancellationToken);
            var enabled = catalog.Packs.Select(p => p.Id).ToHashSet();
            var report = ScenarioChecker.Check(scenario, catalog);
            if (!report.IsValid)
            {
                logger?.LogWarning("Generated contract {Id} left out: {Errors}", id, string.Join("; ", report.Errors.Select(e => e.Message)));
            }
            else if (scenario.Packs.All(enabled.Contains))
            {
                var encounters = scenario.Nodes.Count(n => n.IsEncounter);
                card = new ContractCard(id, scenario.Title, rank, "generated", CompanyContract.LootLevelOfRank(rank), encounters,
                    encounters * 40, scenario.Packs, Code: seed);
            }
        }

        _cards[id] = card;
        return card;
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
    /// left out, but come after the others. With the company's options, each card carries its deadline (C2) and,
    /// one time in two, an affix (C6), drawn by the same seed: whatever source the contract comes from.
    /// </summary>
    public static IReadOnlyList<ContractCard> Draw(IReadOnlyList<ContractCard> all, int rank, ContractBoard board, IReadOnlyCollection<string> won,
        CompanyOptions? options = null, IReadOnlyList<ContractCard>? generated = null)
    {
        var seed = unchecked(((board.Seed * 31) + rank) * 31 + board.Redraws) & int.MaxValue;
        var random = new Random(seed);
        var cards = all.Where(c => c.Rank == rank)
            .Select(c => c with { Done = won.Contains(c.Scenario) })
            .Select(c => (Card: c, Key: random.Next()))
            .OrderBy(x => x.Card.Done)
            .ThenBy(x => x.Key)
            .Take(BoardSize)
            .Select(x => x.Card)
            .ToList();
        // The generated crawl (C5): one place on the board, or every place the other sources leave empty
        if (generated is { Count: > 0 })
        {
            var places = Math.Min(generated.Count, Math.Max(1, BoardSize - cards.Count));
            cards = [.. cards.Take(BoardSize - places), .. generated.Take(places)];
        }

        if (options is null)
        {
            return cards;
        }

        // Another sequence than the order's: turning the affixes on does not change the contracts drawn
        var affixes = new Random(unchecked(seed * 17 + 5) & int.MaxValue);
        var offered = ContractAffixes.Offered(options.Deadline);
        return cards.Select(card =>
            {
                var roll = affixes.Next(2 * offered.Count);
                var affix = options.Affixes && roll < offered.Count ? offered[roll] : null;
                return card with { Affix = affix, RoundLimit = options.Deadline ? ContractTerms.RoundLimit(card.Encounters, affix) : null };
            })
            .ToList();
    }
}

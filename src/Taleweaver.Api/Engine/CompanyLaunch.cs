using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Engine;

/// <summary>
/// A Crawl contract played by a company (crawl-spec §3 bis): kept in <see cref="GameOptions.Company"/>, so that
/// replaying the history gives the same game. <see cref="Party"/> is the company's party on entering the contract
/// (the entry snapshot); null for its first contract, prepared within the contract's rules like any departure.
/// </summary>
public sealed record CompanyLaunch
{
    public required string Id { get; init; }

    public string? Name { get; init; }

    /// <summary><see cref="CompanyRules"/>.</summary>
    public string? Rule { get; init; }

    public int Rank { get; init; }

    /// <summary>
    /// The party brought in: adventurers, items, gold. Only in the saved game's options: the state's copy of the
    /// options leaves it out (it would be one more party in every checkpoint).
    /// </summary>
    public CampaignState? Party { get; init; }

    /// <summary>The company's unlocked adventurers: offered with the base ones when its party is made (crawl-spec §7 q. 3).</summary>
    public IReadOnlyList<string> UnlockedAdventurers { get; init; } = [];

    /// <summary>The Vanguard's deadline in rounds played (crawl-spec C2); null without one.</summary>
    public int? RoundLimit { get; init; }

    /// <summary>The contract's affix (C6, <see cref="ContractAffixes"/>); null without one.</summary>
    public string? Affix { get; init; }

    /// <summary>The party may give the contract up at a Story Round between two encounters (C3).</summary>
    public bool ReturnEarly { get; init; }
}

public static class CompanyRules
{
    /// <summary>Any Rank, with the party as it is.</summary>
    public const string Free = "free";

    /// <summary>The next Rank after each success, gains kept (the default).</summary>
    public const string Ordered = "ordered";

    /// <summary>Rank 1 to the last, never back, a defeat ends the run (rulebook, Epic Dungeon Crawl).</summary>
    public const string Epic = "epic";

    public static bool IsKnown(string? rule) => rule is Free or Ordered or Epic;
}

/// <summary>How a company's party enters a contract: the contract's setup is ignored, the party goes to its Store first.</summary>
public static class CompanyContract
{
    /// <summary>The Story Round added before the contract's first step: its Shop and Train, then Venture Forth.</summary>
    public const string ShopNode = "company-shop";

    /// <summary>
    /// The contract as the company plays it. Its first contract is the contract itself (the party is prepared within its
    /// rules); afterwards a Story Round with the contract's Store comes first (rulebook p. 9: "ignore the setup, go to
    /// Shop and Train").
    /// </summary>
    public static Scenario Adapt(Scenario contract, CompanyLaunch? launch, Catalog? catalog = null)
    {
        if (launch?.Affix == ContractAffixes.Night)
        {
            contract = ContractAffixes.AtNight(contract, catalog);
        }

        if (launch?.Party is null || contract.Nodes.Any(n => n.Id == ShopNode))
        {
            return contract;
        }

        var shop = new Node
        {
            Id = ShopNode,
            Type = Node.StoryRoundType,
            Name = new Dictionary<string, string> { ["en"] = "The Vanguard's office", ["fr"] = "Le bureau du Vanguard" },
            Narrative = new Dictionary<string, string>
            {
                ["en"] = launch.Rule == CompanyRules.Epic
                    ? "The company climbs a Rank. Buy Round: items of the new Loot Level, and Disciplines."
                    : "The company takes the contract. Before setting out: Shop and Train with the contract's Store.",
                ["fr"] = launch.Rule == CompanyRules.Epic
                    ? "La compagnie monte d'un Rang. Buy Round : objets du nouveau niveau de butin, et disciplines."
                    : "La compagnie prend le contrat. Avant de partir : boutique et entraînement avec la boutique du contrat.",
            },
            VentureForth = [new StoryExit { Node = contract.Start, Label = contract.Title }],
            // Epic Dungeon Crawl (rulebook p. 9): the Buy Round buys at the new Rank's Loot Level, whatever the
            // contract's own Store. Otherwise the contract's Store; a Bounty, without one, gets the one of its Rank.
            Store = launch.Rule == CompanyRules.Epic || contract.Store is null ? StoreForRank(launch.Rank) : null,
        };
        return contract with { Start = ShopNode, Nodes = [shop, .. contract.Nodes] };
    }

    /// <summary>The Loot Level of a Rank, as the Crawl Book's contracts give it (Rank 1 Mundane, 2 Common, 3-4 Uncommon, 5+ Rare).</summary>
    public static string LootLevelOfRank(int rank) => rank switch
    {
        <= 1 => "mundane",
        2 => "common",
        3 or 4 => "uncommon",
        _ => "rare",
    };

    /// <summary>
    /// The Store of a Rank, for a contract without one (a Bounty): every item up to the Rank's Loot Level, the upgrades,
    /// one Unique Item of that level, like the Crawl Book's own contracts.
    /// </summary>
    public static Store StoreForRank(int rank)
    {
        string[] levels = ["mundane", "common", "uncommon", "rare"];
        var level = LootLevelOfRank(rank);
        return new Store
        {
            Items = [new StoreFilter { Tiers = levels[..(Array.IndexOf(levels, level) + 1)] }],
            Upgrades = true,
            Unique = new StoreUnique(level),
        };
    }

    /// <summary>The company's party, rested (rulebook p. 9: "Restore Adventurers" between scenarios), as the state's campaign.</summary>
    internal static CampaignState Enter(CampaignState party)
    {
        var copy = JsonSerializer.Deserialize<CampaignState>(JsonSerializer.Serialize(party, JsonDefaults.Options), JsonDefaults.Options)!;
        return new CampaignState
        {
            Gold = copy.Gold,
            Party = copy.Party.Select(Rested).ToList(),
            Stash = copy.Stash,
            Unassigned = copy.Unassigned,
            Items = copy.Items,
            ItemCount = copy.ItemCount,
            UnlockedUpgrades = copy.UnlockedUpgrades,
            Achievements = copy.Achievements,
            FreeRespecs = copy.FreeRespecs,
        };
    }

    /// <summary>What a company keeps of a party after a contract: the same, rested, without the contract's flow.</summary>
    public static CampaignState Keep(CampaignState party) => Enter(party);

    private static AdventurerState Rested(AdventurerState member)
    {
        foreach (var item in member.Equipped.Concat(member.Pack))
        {
            item.Exhausted = false;
            item.Used = false;
        }

        return new AdventurerState
        {
            Name = member.Name,
            Xp = member.Xp,
            Disciplines = member.Disciplines,
            Equipped = member.Equipped,
            Pack = member.Pack,
            Conduits = member.Conduits,
        };
    }
}

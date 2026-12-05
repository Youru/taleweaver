using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Rooms;

namespace Taleweaver.UnitTests.Engine;

/// <summary>The Crawl Mode (rulebook p. 9): a Rank, and one Store for every Shop and Train of the contract.</summary>
public class CrawlTests
{
    private static readonly string[] Uniques = ["hb:item/crown", "hb:item/ring", "hb:item/cloak"];

    [Fact]
    public void AStoryRoundWithoutAStore_SellsTheCrawlsStore()
    {
        var game = Game();

        game.State.Campaign.StoryRound!.Phase.Should().Be(StoryRoundPhases.Shop);
        var wares = PlayerShop.Of(game.State, Crawl(), Catalog())!.Select(w => w.Item).ToList();
        wares.Should().Contain("hb:item/sword");
        wares.Intersect(Uniques).Should().ContainSingle();
    }

    [Fact]
    public void TheCrawlsUnique_IsDrawnOnce_ForEveryShopAndTrain()
    {
        var game = Game();
        var unique = game.State.Campaign.StoreUniques["shop-1"].Single();

        game.Answer("explore").Answer("venture:0");

        game.State.Campaign.CurrentNode.Should().Be("shop-2");
        game.State.Campaign.StoreUniques["shop-2"].Should().Equal(unique);
    }

    [Fact]
    public void AStoryRoundsOwnStore_StillWins()
    {
        var crawl = Crawl();
        var own = new Store { Items = [new StoreFilter { Tiers = ["rare"] }] };
        var node = crawl.Nodes[0] with { Store = own };

        crawl.StoreOf(node).Should().BeSameAs(own);
        crawl.StoreOf(crawl.Nodes[1]).Should().BeSameAs(crawl.Store);
        crawl.StoreOf(new Node { Id = "x", Type = "scene" }).Should().BeNull();
    }

    [Fact]
    public void Checker_WantsARank_ABudget_AndAStoreForEachShop()
    {
        var bare = Crawl() with { Rank = null, Store = null, Party = null };

        var report = ScenarioChecker.Check(bare, Catalog());

        report.Errors.Select(e => e.Code).Should().Contain("Scenarios.BadCrawlRank");
        report.Warnings.Select(w => w.Code).Should().Contain(["Scenarios.CrawlWithoutBudget", "Scenarios.ShopWithoutStore"]);
        ScenarioChecker.Check(Crawl(), Catalog()).Errors.Select(e => e.Code).Should().NotContain("Scenarios.BadCrawlRank");
    }

    [Fact]
    public void Checker_WarnsOfARankOrAStoreOutsideACrawl()
    {
        var story = Crawl() with { Kind = "standalone" };

        var report = ScenarioChecker.Check(story, Catalog());

        report.Warnings.Select(w => w.Code).Should().Contain(["Scenarios.UnusedRank", "Scenarios.UnusedStore"]);
    }

    private static EngineDriver Game() => new(Crawl(), Catalog(), "Nightingale", "Rook", "Zeke", "Remi");

    private static Catalog Catalog() => new(
    [
        new Pack
        {
            Manifest = new PackManifest { Id = "hb", Name = En("Homebrew") },
            Items =
            [
                new Item { Id = "hb:item/sword", Name = En("Sword"), Type = "weapon", Tier = "mundane", Cost = 40 },
                .. Uniques.Select(id => new Item { Id = id, Name = En(id), Type = "relic", Tier = "mundane", Unique = true, Cost = 60 }),
            ],
        },
    ]);

    private static Scenario Crawl() => new()
    {
        Id = "hb:scenario/crawl",
        Title = En("Crawl"),
        Kind = "crawl",
        Rank = 1,
        Party = new Party { Size = 4, StartingGold = 300, StartingXp = 7 },
        Store = new Store { Items = [new StoreFilter { Tiers = ["mundane"] }], Upgrades = true, Unique = new StoreUnique("mundane") },
        Start = "shop-1",
        Nodes =
        [
            new Node { Id = "shop-1", Type = Node.StoryRoundType, VentureForth = [new StoryExit { Node = "shop-2" }] },
            new Node { Id = "shop-2", Type = Node.StoryRoundType, VentureForth = [new StoryExit { Node = "@victory" }] },
        ],
    };

    private static Dictionary<string, string> En(string text) => new() { ["en"] = text };
}

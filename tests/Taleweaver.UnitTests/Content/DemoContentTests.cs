using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.UnitTests.Engine;

namespace Taleweaver.UnitTests.Content;

/// <summary>taleweaver/demo: the content of the app the CI publishes, and of the e2e without the game's content.</summary>
public class DemoContentTests
{
    private static string DemoRoot
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var demo = Path.Combine(dir.FullName, "demo");
                if (File.Exists(Path.Combine(demo, "packs", "demo", "pack.json")))
                {
                    return demo;
                }
            }

            throw new InvalidOperationException("taleweaver/demo not found.");
        }
    }

    [Fact]
    public async Task DemoScenario_WithTheDemoPack_HasNoError()
    {
        var store = RepositoryContent.CreateStore(DemoRoot);
        var catalog = new Catalog(PackSelection.Choose(await store.GetPacksAsync(TestContext.Current.CancellationToken), []).Enabled);
        var scenario = await store.GetScenarioAsync("demo:scenario/bandit-clearing", TestContext.Current.CancellationToken);

        scenario.Should().NotBeNull();
        var report = ScenarioChecker.Check(scenario!, catalog);
        report.Errors.Should().BeEmpty();
        report.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task DemoCrawl_WithTheDemoPack_HasNoError()
    {
        var (scenario, catalog) = await LoadAsync("demo:scenario/forest-contract");

        var report = ScenarioChecker.Check(scenario, catalog);
        report.Errors.Should().BeEmpty();
        report.Warnings.Should().BeEmpty();
        scenario.Rank.Should().Be(1);
    }

    [Fact]
    public async Task DemoCrawl_TheMainRoad_GoesThroughTheShop_ToVictory()
    {
        var (scenario, catalog) = await LoadAsync("demo:scenario/forest-contract");
        var game = new EngineDriver(scenario, catalog, "Mira", "Tobin");

        Settle(game).Do(GameCommand.ReachEndCondition("chest"));
        Settle(game).State.Campaign.CurrentNode.Should().Be("outpost");
        game.State.Campaign.StoryRound!.Phase.Should().Be(StoryRoundPhases.Shop);
        game.State.Campaign.StoreUniques["outpost"].Should().Equal("demo:item/lucky-charm");
        game.Answer("explore").Answer("venture:0");
        Settle(game).Do(GameCommand.ReachEndCondition("chest"));
        Settle(game);

        game.State.Status.Should().Be(GameStatus.Finished);
        game.State.Ending.Should().Be("@victory");
        game.State.Campaign.Gold.Should().Be(110, "60 to start, 50 at the conclusion");
    }

    [Fact]
    public async Task DemoCrawl_TheTrail_SkipsTheShop_AndADefeatEndsTheContract()
    {
        var (scenario, catalog) = await LoadAsync("demo:scenario/forest-contract");
        var game = new EngineDriver(scenario, catalog, "Mira", "Tobin");

        Settle(game).Do(GameCommand.ReachEndCondition("trail"));
        Settle(game).State.Campaign.CurrentNode.Should().Be("camp");
        game.Do(GameCommand.ReachEndCondition("lose"));
        Settle(game);

        game.State.Status.Should().Be(GameStatus.Finished);
        game.State.Ending.Should().Be("@defeat");
    }

    /// <summary>Answers every "continue" (scenes, rewards, the encounter's start) until the game asks something else.</summary>
    private static EngineDriver Settle(EngineDriver game)
    {
        for (var i = 0; i < 20 && game.State.Prompt?.Kind == PromptKinds.Continue; i++)
        {
            game.Continue();
        }

        return game;
    }

    private static async Task<(Scenario Scenario, Catalog Catalog)> LoadAsync(string id)
    {
        var store = RepositoryContent.CreateStore(DemoRoot);
        var catalog = new Catalog(PackSelection.Choose(await store.GetPacksAsync(TestContext.Current.CancellationToken), []).Enabled);
        var scenario = await store.GetScenarioAsync(id, TestContext.Current.CancellationToken);
        scenario.Should().NotBeNull();
        return (scenario!, catalog);
    }
}

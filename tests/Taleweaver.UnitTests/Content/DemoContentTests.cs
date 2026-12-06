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

    [Fact]
    public async Task DemoRank2Crawl_WithTheDemoPack_HasNoError()
    {
        var (scenario, catalog) = await LoadAsync("demo:scenario/quarry-contract");

        var report = ScenarioChecker.Check(scenario, catalog);
        report.Errors.Should().BeEmpty();
        report.Warnings.Should().BeEmpty();
        scenario.Rank.Should().Be(2);
    }

    [Fact]
    public async Task DemoBounty_WithTheDemoPack_HasNoError()
    {
        var (scenario, catalog) = await LoadAsync("demo:scenario/mill-bounty");

        var report = ScenarioChecker.Check(scenario, catalog);
        report.Errors.Should().BeEmpty();
        report.Warnings.Should().BeEmpty();
        scenario.Difficulty.Should().Be(2);
    }

    [Fact]
    public async Task DemoCrawl_TheDeparture_SellsTheStoresUniqueItem_OnlyOnce()
    {
        var (scenario, catalog) = await LoadAsync("demo:scenario/forest-contract");
        var context = new GameContext(scenario, catalog, new SeededRandomSource(7));
        var state = GameEngine.Start(context, []);

        state.Campaign.StoreUniques[Taleweaver.Api.Engine.Session.PreparationStore].Should().Equal("demo:item/lucky-charm");
        state.Preparation!.Items.Should().ContainSingle(o => o.Unique).Which.Item.Should().Be("demo:item/lucky-charm");

        state = Apply(state, context, GameCommand.ChooseAdventurer("Mira", items: ["demo:item/lucky-charm"]));
        GameEngine.Apply(state, GameCommand.ChooseAdventurer("Tobin", items: ["demo:item/lucky-charm"]), context)
            .Error!.Code.Should().Be("Party.UniqueTwice");
        state = Apply(state, context, GameCommand.ChooseAdventurer("Tobin"));
        state = Apply(state, context, GameCommand.SetOut());
        state.Campaign.Gold.Should().Be(30, "60 to start, 30 for the charm");
    }

    [Fact]
    public async Task DemoCrawl_PlayedByACompany_BringsItsParty_ToTheStoreFirst()
    {
        var (scenario, catalog) = await LoadAsync("demo:scenario/quarry-contract");
        var party = new CampaignState
        {
            Gold = 110,
            Party =
            [
                new AdventurerState { Name = "Mira", Xp = 5, Damage = 4, Defeated = true, Equipped = [new OwnedItem { Id = "item-1", Item = "demo:item/club" }] },
                new AdventurerState { Name = "Tobin", Xp = 5 },
            ],
            Items = ["demo:item/club"],
            ItemCount = 1,
            VisitedNodes = ["road", "camp"],
        };
        var launch = new CompanyLaunch { Id = "c1", Rank = 2, Party = party };
        var context = new GameContext(CompanyContract.Adapt(scenario, launch), catalog, new SeededRandomSource(7)) { Options = new GameOptions { Company = launch } };

        var state = GameEngine.Start(context, []);

        state.Preparation.Should().BeNull("the contract's setup is ignored");
        state.Options!.Company!.Party.Should().BeNull("the snapshot stays in the saved game's options only");
        state.Campaign.Gold.Should().Be(110, "no starting Gold after the first contract");
        state.Campaign.Party.Select(a => (a.Name, a.Xp)).Should().Equal(("Mira", 5), ("Tobin", 5));
        state.Campaign.Party[0].Should().Match<AdventurerState>(a => a.Damage == 0 && !a.Defeated, "restored between contracts");
        state.Campaign.Party[0].Equipped.Should().ContainSingle(o => o.Item == "demo:item/club");
        state.Campaign.VisitedNodes.Should().Equal(CompanyContract.ShopNode);
        state.Campaign.StoryRound!.Phase.Should().Be(StoryRoundPhases.Shop);
        state.Campaign.StoreUniques[CompanyContract.ShopNode].Should().Equal("demo:item/lucky-charm");

        state = Apply(state, context, GameCommand.Answer("explore"));
        state = Apply(state, context, GameCommand.Answer("venture:0"));
        state.Campaign.CurrentNode.Should().Be("contract");
    }

    [Fact]
    public async Task DemoCrawl_InAnEpicRun_BuyRoundSellsTheRanksLootLevel_NotTheContractsStore()
    {
        var (scenario, _) = await LoadAsync("demo:scenario/quarry-contract");
        var launch = new CompanyLaunch { Id = "c1", Rank = 2, Rule = CompanyRules.Epic, Party = new CampaignState() };

        var epic = CompanyContract.Adapt(scenario, launch).Nodes.Single(n => n.Id == CompanyContract.ShopNode);
        var free = CompanyContract.Adapt(scenario, launch with { Rule = CompanyRules.Free }).Nodes.Single(n => n.Id == CompanyContract.ShopNode);

        epic.Store.Should().BeEquivalentTo(CompanyContract.StoreForRank(2), "rulebook p. 9: the Buy Round buys at the next Loot Level");
        free.Store.Should().BeNull("outside an Epic run the contract's own Store is used");
    }

    private static GameState Apply(GameState state, GameContext context, GameCommand command)
    {
        var result = GameEngine.Apply(state, command, context);
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        return result.Value;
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

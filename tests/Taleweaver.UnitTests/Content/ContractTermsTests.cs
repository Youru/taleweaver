using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Companies;
using Taleweaver.UnitTests.Engine;

namespace Taleweaver.UnitTests.Content;

/// <summary>crawl-spec K4 and K6: the Vanguard's deadline (C2), giving a contract up (C3), the affixes (C6).</summary>
public class ContractTermsTests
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

    private static GameState Played(params LogEntry[] log) => new()
    {
        Scenario = "x",
        Campaign = new CampaignState(),
        Log = [.. log],
    };

    private static LogEntry Round(int n) => new("roundStart", null, new Dictionary<string, string> { ["round"] = n.ToString() });

    private static LogEntry Gold(int n) => new("gainGold", null, new Dictionary<string, string> { ["amount"] = n.ToString() });

    private static readonly LogEntry Encounter = new("encounter");

    private static readonly LogEntry End = new("encounterEnd");

    private static void Step(EngineDriver game) =>
        game.Answer(game.State.Prompt!.Kind == PromptKinds.Continue ? "continue" : game.State.Prompt.Options[0].Id);

    [Fact]
    public void RoundsPlayed_AddsTheHighestRoundOfEachEncounter()
    {
        var state = Played(Encounter, Round(1), Round(2), Round(3), End, Encounter, Round(1), Round(2));

        ContractTerms.RoundsPlayed(state).Should().Be(5);
    }

    [Fact]
    public void TheBonus_IsTheGoldGainedAfterTheLastEncounter()
    {
        var state = Played(Encounter, Round(1), Gold(20), End, Encounter, Round(1), End, Gold(50));

        ContractTerms.ConclusionGold(state).Should().Be(50);
    }

    [Theory]
    [InlineData(null, 6, 0, BonusOutcomes.Kept)]
    [InlineData(null, 7, -50, BonusOutcomes.Late)]
    [InlineData(ContractAffixes.Pursuit, 4, 25, BonusOutcomes.Raised)]
    [InlineData(ContractAffixes.Pursuit, 7, -50, BonusOutcomes.Late)]
    [InlineData(ContractAffixes.InKind, 2, -50, BonusOutcomes.InKind)]
    public void TheBonus_WithheldWhenLate_RaisedInPursuit_OrPaidInKind(string? affix, int rounds, int change, string outcome)
    {
        var state = Played(Encounter, Round(rounds), End, Gold(50));
        var launch = new CompanyLaunch { Id = "c", Rank = 3, Affix = affix, RoundLimit = ContractTerms.RoundLimit(1, affix) };

        var settled = ContractTerms.Settle(state, launch);

        settled.Should().Match<BonusSettlement>(s => s.Bonus == 50 && s.GoldChange == change && s.Outcome == outcome);
        settled.ItemTier.Should().Be(affix == ContractAffixes.InKind ? "uncommon" : null);
    }

    [Fact]
    public void ACleanJob_PaysOnlyIfNobodyFell()
    {
        var launch = new CompanyLaunch { Id = "c", Rank = 1, Affix = ContractAffixes.CleanJob };

        ContractTerms.Settle(Played(Encounter, End, Gold(40)), launch).GoldChange.Should().Be(20);
        ContractTerms.Settle(Played(Encounter, new LogEntry("adventurerDefeated"), End, Gold(40)), launch).Outcome.Should().Be(BonusOutcomes.Withheld);
    }

    [Fact]
    public void TheBoard_WithTheOptions_KeepsItsContracts_AndDrawsTheSameAffixesForASeed()
    {
        var all = Enumerable.Range(1, 6).Select(i => new ContractCard($"s{i}", new Dictionary<string, string> { ["en"] = $"S{i}" }, 1, "crawl", null, i % 3 + 1, 40, [])).ToList();
        var board = new ContractBoard { Seed = 42 };
        var options = new CompanyOptions { Deadline = true, Affixes = true };

        var plain = ContractCatalog.Draw(all, 1, board, []);
        var dressed = ContractCatalog.Draw(all, 1, board, [], options);

        dressed.Select(c => c.Scenario).Should().Equal(plain.Select(c => c.Scenario), "the options change the cards, not the draw");
        dressed.Should().OnlyContain(c => c.RoundLimit == ContractTerms.RoundLimit(c.Encounters, c.Affix));
        ContractCatalog.Draw(all, 1, board, [], options).Should().BeEquivalentTo(dressed);
        plain.Should().OnlyContain(c => c.Affix == null && c.RoundLimit == null);

        // Over many seeds, some cards carry an affix and some do not; never "pursuit" without a deadline
        var seen = Enumerable.Range(0, 50).SelectMany(s => ContractCatalog.Draw(all, 1, new ContractBoard { Seed = s }, [], new CompanyOptions { Affixes = true })).ToList();
        seen.Should().Contain(c => c.Affix == null).And.Contain(c => c.Affix != null);
        seen.Should().NotContain(c => c.Affix == ContractAffixes.Pursuit || c.RoundLimit != null);
    }

    [Fact]
    public async Task AtNight_TheFogCoversEveryTile_ButTheStartingZones()
    {
        var store = RepositoryContent.CreateStore(DemoRoot);
        var catalog = new Catalog(PackSelection.Choose(await store.GetPacksAsync(TestContext.Current.CancellationToken), []).Enabled);
        var forest = (await store.GetScenarioAsync("demo:scenario/forest-contract", TestContext.Current.CancellationToken))!;
        var launch = new CompanyLaunch
        {
            Id = "c", Rank = 1, Affix = ContractAffixes.Night,
            Party = new CampaignState { Gold = 10, Party = [new AdventurerState { Name = "Mira", Xp = 3 }] },
        };
        var context = new GameContext(CompanyContract.Adapt(forest, launch, catalog), catalog, new SeededRandomSource(3)) { Options = new GameOptions { Company = launch } };

        var road = context.Scenario.Nodes.Single(n => n.Id == "road").Map!;
        road.Tiles.Select(t => t.Area).Should().Equal("night-1", "night-2");
        road.Areas.Select(a => (a.Id, a.RevealedAtStart)).Should().Equal(("night-1", true), ("night-2", false));

        var game = new EngineDriver(context.Scenario, catalog, context, "Mira");
        game.Answer("explore");
        game.Answer("venture:0");
        for (var i = 0; i < 10 && game.State.Encounter is null; i++)
        {
            Step(game);
        }

        game.State.Encounter!.RevealedAreas.Should().Equal("night-1");
    }

    [Fact]
    public async Task ReturnEarly_IsOfferedAtAStoryRound_AfterAnEncounter_AndEndsTheGame()
    {
        var store = RepositoryContent.CreateStore(DemoRoot);
        var catalog = new Catalog(PackSelection.Choose(await store.GetPacksAsync(TestContext.Current.CancellationToken), []).Enabled);
        var forest = (await store.GetScenarioAsync("demo:scenario/forest-contract", TestContext.Current.CancellationToken))!;
        var launch = new CompanyLaunch
        {
            Id = "c", Rank = 1, ReturnEarly = true,
            Party = new CampaignState { Gold = 10, Party = [new AdventurerState { Name = "Mira", Xp = 3 }] },
        };
        var context = new GameContext(CompanyContract.Adapt(forest, launch, catalog), catalog, new SeededRandomSource(3)) { Options = new GameOptions { Company = launch } };
        var game = new EngineDriver(context.Scenario, catalog, context, "Mira");

        game.Answer("explore");
        game.State.Prompt!.Options.Should().NotContain(o => o.Id == "abandon", "no encounter played yet");
        game.Answer("venture:0");
        for (var i = 0; i < 10 && game.State.Encounter is null; i++)
        {
            Step(game);
        }

        game.Do(GameCommand.ReachEndCondition("chest"));
        for (var i = 0; i < 10 && game.State.Campaign.StoryRound is null; i++)
        {
            Step(game);
        }

        game.State.Campaign.CurrentNode.Should().Be("outpost");
        game.Answer("explore");
        game.Answer("abandon");

        game.State.Status.Should().Be(GameStatus.Finished);
        game.State.Ending.Should().Be("@abandoned");
    }
}

using System.Text.Json;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>Story Rounds (rulebook p. 13) and the party between encounters (p. 10-11), on a small homebrew scenario.</summary>
public class StoryRoundTests
{
    private const string Sword = "hb:item/sword";
    private const string Claw = "hb:item/claw";
    private const string Potion = "hb:item/potion";
    private const string Spiked = "hb:item-upgrade/spiked";
    private const string BountyId = "hb:scenario/lair";
    private static readonly string[] Uniques = ["hb:item/crown", "hb:item/ring"];

    [Fact]
    public void EnteringAStoryRound_RunsItsMechanics_DrawsTheStoreUnique_AndOpensShopAndTrain()
    {
        var game = Game();

        game.State.Prompt!.Kind.Should().Be(PromptKinds.StoryRound);
        game.State.Prompt.Options.Select(o => o.Id).Should().Equal("explore");
        game.State.Campaign.StoryRound.Should().BeEquivalentTo(new { Node = "town", Phase = StoryRoundPhases.Shop });
        game.State.Campaign.Gold.Should().Be(100);
        game.State.Campaign.Party.Select(a => a.Name).Should().Equal("Nightingale", "Rook", "Zeke", "Remi");
        game.State.Campaign.StoreUniques["town"].Should().ContainSingle().Which.Should().BeOneOf(Uniques);
    }

    [Fact]
    public void Explore_OffersTheSideQuestsAndTheWaysForth()
    {
        var game = Game().Answer("explore");

        game.State.Campaign.StoryRound!.Phase.Should().Be(StoryRoundPhases.Explore);
        game.State.Prompt!.Options.Select(o => o.Id).Should().Equal("quest:rats", "venture:0");
    }

    [Fact]
    public void ASideQuest_ComesBackToShopAndTrain_WithTheSameUnique_AndCannotBeChosenAgain()
    {
        var game = Game();
        var unique = game.State.Campaign.StoreUniques["town"].Single();

        game.Answer("explore").Answer("quest:rats");
        game.State.Campaign.CurrentNode.Should().Be("rats");
        game.State.Campaign.StoryRound!.Phase.Should().Be(StoryRoundPhases.SideQuest);
        game.Continue();

        game.State.Campaign.CurrentNode.Should().Be("town");
        game.State.Status.Should().Be(GameStatus.InProgress);
        game.State.Campaign.StoryRound!.Phase.Should().Be(StoryRoundPhases.Shop);
        game.State.Campaign.Gold.Should().Be(120, "the Side Quest's reward, but not the Story Round's again");
        game.State.Campaign.StoreUniques["town"].Should().Equal(unique);
        game.Answer("explore").State.Prompt!.Options.Select(o => o.Id).Should().Equal("venture:0");
    }

    [Fact]
    public void VentureForth_LeavesTheStoryRoundForGood()
    {
        var game = Game().Answer("explore").Answer("venture:0");

        game.State.Campaign.StoryRound.Should().BeNull();
        game.State.Campaign.StoryRoundsLeft.Should().Equal("town");
        game.State.Encounter!.Node.Should().Be("fight");
    }

    [Fact]
    public void TheEncounter_IsPlayedByTheActiveGroup_WithoutTheInjured_ReplacedByWhoWaits()
    {
        var game = Game();

        game.Do(GameCommand.SetActiveGroup("Nightingale", "Rook", "Zeke"));
        game.Do(GameCommand.SetAdventurerStatus("Zeke", "injured", true));
        game.Answer("explore").Answer("venture:0");

        game.Encounter.InitiativeTrack.Where(c => c.StartsWith("adventurer:", StringComparison.Ordinal))
            .Should().Equal("adventurer:Nightingale", "adventurer:Rook", "adventurer:Remi");
        game.Encounter.Adventurers.Select(a => a.Name).Should().Equal("Nightingale", "Rook", "Remi");
    }

    [Fact]
    public void TheActiveGroup_RefusesTheInjured_MoreThanFour_AndChangesDuringAnEncounter()
    {
        var game = Game();
        game.Do(GameCommand.SetAdventurerStatus("Zeke", "injured", true));

        Refused(game, GameCommand.SetActiveGroup("Nightingale", "Zeke")).Should().Be("Party.NotSelectable");
        Refused(game, GameCommand.SetActiveGroup("Nightingale", "Rook", "Remi", "Zeke", "Nightingale")).Should().Be("Party.TooLarge");
        Refused(game, GameCommand.SetActiveGroup("Yun")).Should().Be("Party.UnknownAdventurer");

        game.Answer("explore").Answer("venture:0");
        Refused(game, GameCommand.SetActiveGroup("Nightingale")).Should().Be("Games.InEncounter");
    }

    [Fact]
    public void LeavingTheParty_PutsTheirItemsInTheStash()
    {
        var game = Game();
        game.Do(GameCommand.AddItem(Sword, "Rook", "equipped"));

        game.Answer("explore").Answer("quest:rats");

        game.State.Campaign.Party.Select(a => a.Name).Should().NotContain("Rook");
        game.State.Campaign.Stash.Select(i => i.Item).Should().Equal(Sword);
    }

    [Fact]
    public void Replay_RebuildsTheSameStoryRound()
    {
        var game = Game();
        game.Do(GameCommand.SetAdventurerStatus("Zeke", "unselectable", true)).Answer("explore").Answer("quest:rats").Continue();

        var replayed = GameEngine.Replay(game.Context, game.Party, game.History).Value;

        replayed.Should().BeEquivalentTo(game.State);
    }

    [Fact]
    public void Checker_RequiresAWayForth()
    {
        var scenario = Scenario() with { Nodes = [new Node { Id = "town", Type = Node.StoryRoundType }] };

        ScenarioChecker.Check(scenario, Catalog()).Errors.Select(e => e.Code).Should().Contain("Scenarios.StoryRoundWithoutExit");
    }

    [Fact]
    public void Explore_OffersTheBountiesTheStoryRoundAllows()
    {
        var game = BountyGame().Answer("explore");

        game.State.Prompt!.Options.Select(o => o.Id).Should().Equal("quest:rats", "bounty:" + BountyId, "venture:0");
    }

    [Fact]
    public void ABounty_IsPlayedInTheSameGame_ThenBackToShopAndTrain_WonForGood()
    {
        var game = BountyGame().Answer("explore").Answer("bounty:" + BountyId);

        game.State.Bounty!.Scenario.Should().Be(BountyId);
        game.Encounter.Node.Should().Be("lair");
        game.Do(GameCommand.ReachEndCondition("win")).Continue();

        game.State.Bounty.Should().BeNull();
        game.State.Status.Should().Be(GameStatus.InProgress);
        game.State.Campaign.CurrentNode.Should().Be("town");
        game.State.Campaign.StoryRound!.Phase.Should().Be(StoryRoundPhases.Shop);
        game.State.Campaign.Gold.Should().Be(150, "the Bounty's reward is kept");
        game.State.Campaign.BountiesCompleted.Should().Equal(BountyId);
        game.Answer("explore").State.Prompt!.Options.Select(o => o.Id).Should().NotContain("bounty:" + BountyId);
    }

    [Fact]
    public void ABountyLost_KeepsItsRewards_AndWaitsForTheNextStoryRound()
    {
        var game = BountyGame().Answer("explore").Answer("bounty:" + BountyId);

        game.Do(GameCommand.ReachEndCondition("lose")).Continue();

        game.State.Campaign.BountiesCompleted.Should().BeEmpty();
        game.State.Campaign.BountiesAttempted.Should().Equal(BountyId);
        game.State.Campaign.Gold.Should().Be(110, "the rewards earned before losing are kept");
        game.Answer("explore").State.Prompt!.Options.Select(o => o.Id).Should().NotContain("bounty:" + BountyId, "one Bounty per named Story Round");
    }

    [Fact]
    public void LeavingShopAndTrain_DiscardsTheConsumablesNotEquipped()
    {
        var game = Game();
        game.Do(GameCommand.AddItem(Potion, "Rook", "equipped"))
            .Do(GameCommand.AddItem(Potion, "Rook", "pack"))
            .Do(GameCommand.AddItem(Potion, "stash"))
            .Do(GameCommand.AddItem(Sword, "stash"));

        game.Answer("explore");

        game.State.Campaign.Party.Single(a => a.Name == "Rook").Equipped.Select(i => i.Item).Should().Equal(Potion);
        game.State.Campaign.Party.Single(a => a.Name == "Rook").Pack.Should().BeEmpty();
        game.State.Campaign.Stash.Select(i => i.Item).Should().Equal(Sword);
    }

    [Fact]
    public void ItemUpgrades_AreUnlocked_ThenBoughtOntoACard()
    {
        var game = Game();
        game.Do(GameCommand.AddItem(Sword, "Rook", "equipped"));

        game.Do(GameCommand.UnlockUpgrade(Spiked)).Do(GameCommand.AttachUpgrade("item-1", Spiked, 30));

        game.State.Campaign.UnlockedUpgrades.Should().Equal(Spiked);
        game.State.Campaign.Party.Single(a => a.Name == "Rook").Equipped.Single().Upgrades.Should().Equal(Spiked);
        game.State.Campaign.Gold.Should().Be(70);
        game.Do(GameCommand.DetachUpgrade("item-1", Spiked));
        game.State.Campaign.Party.Single(a => a.Name == "Rook").Equipped.Single().Upgrades.Should().BeEmpty();
    }

    [Fact]
    public void AMaterial_IsTradedForGold_AnUnlockedUpgrade_OrOneAttachedForFree()
    {
        var game = Game();
        game.Do(GameCommand.AddItem(Sword, "Rook", "equipped"));
        foreach (var _ in Enumerable.Range(0, 3))
        {
            game.Do(GameCommand.AddItem(Claw, "stash"));
        }

        Refused(game, GameCommand.TradeMaterial("item-1")).Should().Be("Items.NotMaterial");
        Refused(game, GameCommand.TradeMaterial("item-2", Spiked, "item-2")).Should().Be("Items.NotMaterial");
        Refused(game, GameCommand.TradeMaterial("item-2", "hb:upgrade/none")).Should().Be("Items.UnknownUpgrade");
        Refused(game, GameCommand.TradeMaterial("item-2", Spiked, "item-9")).Should().Be("Items.NotOwned");
        game.State.Campaign.Stash.Should().HaveCount(3, "a refusal keeps the card");

        game.Do(GameCommand.TradeMaterial("item-2"));
        game.State.Campaign.Gold.Should().Be(125);

        game.Do(GameCommand.TradeMaterial("item-3", Spiked, "item-1"));
        game.State.Campaign.Party.Single(a => a.Name == "Rook").Equipped.Single().Upgrades.Should().Equal(Spiked);
        game.State.Campaign.UnlockedUpgrades.Should().BeEmpty("attached only");

        game.Do(GameCommand.TradeMaterial("item-4", Spiked));
        game.State.Campaign.UnlockedUpgrades.Should().Equal(Spiked);
        game.State.Campaign.Gold.Should().Be(125);
        game.State.Campaign.Stash.Should().BeEmpty();
    }

    [Fact]
    public void Disciplines_CostTheirCard_PlusOnePerDisciplineOfTheSameLevel()
    {
        var game = Game();

        game.Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/jab", 0))
            .Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/hex", 0))
            .Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/oath", 0))
            .Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/kick", 0));

        game.State.Campaign.Party.Single(a => a.Name == "Zeke").Disciplines.Select(d => d.Xp).Should().Equal(3, 4, 0, 5);
        Refused(game, GameCommand.LearnDiscipline("Rook", "hb:discipline/combo", 0)).Should().Be("Party.MissingLevel");
    }

    [Fact]
    public void Disciplines_NeedEachLowerLevelOfTheirTree_AndAreLearntOnce()
    {
        var game = Game();

        Refused(game, GameCommand.LearnDiscipline("Zeke", "hb:discipline/combo", 0)).Should().Be("Party.MissingLevel");
        game.Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/hex", 0));
        Refused(game, GameCommand.LearnDiscipline("Zeke", "hb:discipline/combo", 0)).Should().Be("Party.MissingLevel", "a level 1 of another tree");
        Refused(game, GameCommand.LearnDiscipline("Zeke", "hb:discipline/hex", 0)).Should().Be("Party.AlreadyLearnt");
        game.Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/jab", 0)).Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/combo", 0));

        game.State.Campaign.Party.Single(a => a.Name == "Zeke").Disciplines.Select(d => d.Xp).Should().Equal(3, 4, 5);
    }

    [Fact]
    public void ADisciplineTheCatalogueDoesNotKnow_CostsTheXpGiven()
    {
        var game = Game();

        game.Do(GameCommand.LearnDiscipline("Zeke", "Gore Shot", 10));

        Refused(game, GameCommand.LearnDiscipline("Zeke", "Blood Rage", 3)).Should().Be("Party.NotEnoughXp");
        game.Do(GameCommand.ForgetDiscipline("Zeke", "Gore Shot"));
        game.State.Campaign.Party.Single(a => a.Name == "Zeke").Disciplines.Should().BeEmpty();
    }

    [Fact]
    public void Respecing_CostsGoldByTheStoresLootLevel_AndKeepsTheStoryDisciplines()
    {
        var game = Game();
        game.Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/jab", 0)).Do(GameCommand.LearnDiscipline("Zeke", "hb:discipline/oath", 0));

        game.Do(GameCommand.Respec("Zeke"));

        game.State.Campaign.Gold.Should().Be(50, "25 Gold, +25 for a Common Store");
        game.State.Campaign.Party.Single(a => a.Name == "Zeke").Disciplines.Select(d => d.Id).Should().Equal("hb:discipline/oath");
        game.Do(GameCommand.Respec("Zeke")).State.Campaign.Gold.Should().Be(0);
        Refused(game, GameCommand.Respec("Zeke")).Should().Be("Party.NotEnoughGold");
    }

    private static EngineDriver BountyGame()
    {
        var scenario = Scenario();
        scenario = scenario with { Nodes = [scenario.Nodes[0] with { BountyDifficulty = 1 }, .. scenario.Nodes.Skip(1)] };
        var bounty = new Scenario
        {
            Id = BountyId,
            Kind = "bounty",
            Difficulty = 1,
            Title = En("The Lair"),
            Start = "lair",
            Nodes =
            [
                new Node
                {
                    Id = "lair",
                    Type = Node.EncounterType,
                    LootLevel = "common",
                    Mechanics = [],
                    Setup = new Setup { Combatants = [new CombatantPlacement { Family = "brute" }] },
                    Events = [new ScenarioEvent { Id = "pay", Trigger = new EventTrigger { On = "encounterStart" }, Actions = [new ScenarioAction { Do = "gainGold", Amount = 10 }] }],
                    EndConditions =
                    [
                        new EndCondition { Id = "win", Kind = "win", Mechanics = [new ScenarioAction { Do = "gainGold", Amount = 40 }], Next = "@currentStoryRound" },
                        new EndCondition { Id = "lose", Kind = "lose", Next = "@currentStoryRound" },
                    ],
                },
            ],
        };
        var context = new GameContext(scenario, Catalog(), new SeededRandomSource(7)) { Bounties = new Dictionary<string, Scenario> { [BountyId] = bounty } };
        return new EngineDriver(scenario, context.Catalog, context, "Nightingale", "Rook", "Zeke");
    }

    private static string Refused(EngineDriver game, GameCommand command)
    {
        var result = GameEngine.Apply(game.State, command, game.Context);
        result.IsSuccess.Should().BeFalse();
        return result.Error!.Code;
    }

    private static EngineDriver Game() => new(Scenario(), Catalog(), "Nightingale", "Rook", "Zeke");

    private static Catalog Catalog() => new(
    [
        new Pack
        {
            Manifest = new PackManifest { Id = "hb", Name = En("Homebrew") },
            Combatants =
            [
                new Combatant
                {
                    Id = "hb:combatant/brute-1-3-common",
                    Family = "brute",
                    Kind = "intelligent",
                    LootLevel = "common",
                    Activation = "1-3",
                    Name = En("Brute"),
                    Stats = new CombatantStats { Health = new StatValue(10) },
                    InitiativeCards = ["hb:initiative/brute"],
                },
            ],
            Items =
            [
                new Item { Id = Sword, Name = En("Sword"), Type = "weapon", Tier = "common", Cost = 40 },
                new Item { Id = Potion, Name = En("Potion"), Type = "consumable", Tier = "common", Cost = 5 },
                new Item { Id = Claw, Name = En("Claw"), Type = "relic", Tier = "monster", Tags = ["MATERIAL"] },
                new Item { Id = Uniques[0], Name = En("Crown"), Type = "relic", Tier = "common", Unique = true, Cost = 90 },
                new Item { Id = Uniques[1], Name = En("Ring"), Type = "accessory", Tier = "common", Unique = true, Cost = 70 },
            ],
            ItemUpgrades = [new ItemUpgrade { Id = Spiked, Name = En("Spiked") }],
            Disciplines =
            [
                new Discipline { Id = "hb:discipline/jab", Name = En("Jab"), Tree = "martial", Level = 1, Cost = 3 },
                new Discipline { Id = "hb:discipline/kick", Name = En("Kick"), Tree = "martial", Level = 1, Cost = 3 },
                new Discipline { Id = "hb:discipline/hex", Name = En("Hex"), Tree = "cruor", Level = 1, Cost = 3 },
                new Discipline { Id = "hb:discipline/combo", Name = En("Combo"), Tree = "martial", Level = 2, Cost = 5 },
                new Discipline { Id = "hb:discipline/oath", Name = En("Oath"), Tree = "story", Story = true },
            ],
        },
    ]);

    private static Scenario Scenario() => new()
    {
        Id = "hb:scenario/story-round",
        Title = En("Story Round"),
        Start = "town",
        Nodes =
        [
            new Node
            {
                Id = "town",
                Type = Node.StoryRoundType,
                Name = En("The Town"),
                Narrative = En("Market day."),
                Mechanics =
                [
                    new ScenarioAction { Do = "gainGold", Amount = 100 },
                    new ScenarioAction { Do = "gainXp", Amount = 12, Each = true },
                    new ScenarioAction { Do = "joinParty", Extra = Extra(("adventurer", "Remi")) },
                ],
                Store = new Store { Items = [new StoreFilter { Tiers = ["common"] }], Unique = new StoreUnique("common") },
                SideQuests = [new StoryExit { Id = "rats", Node = "rats", Label = En("Rats in the cellar") }],
                VentureForth = [new StoryExit { Node = "fight", Label = En("Main Quest") }],
            },
            new Node
            {
                Id = "rats",
                Type = "scene",
                Narrative = En("Rook stays behind."),
                Mechanics =
                [
                    new ScenarioAction { Do = "gainGold", Amount = 20 },
                    new ScenarioAction { Do = "leaveParty", Extra = Extra(("adventurer", "Rook")) },
                ],
                Next = "@currentStoryRound",
            },
            new Node
            {
                Id = "fight",
                Type = Node.EncounterType,
                LootLevel = "common",
                Setup = new Setup { Combatants = [new CombatantPlacement { Family = "brute" }] },
                EndConditions = [new EndCondition { Id = "lose-all", Kind = "lose", Next = "@end" }],
            },
        ],
    };

    private static Dictionary<string, JsonElement> Extra(params (string Key, string Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    private static Dictionary<string, string> En(string text) => new() { ["en"] = text };
}

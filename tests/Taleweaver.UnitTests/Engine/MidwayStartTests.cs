using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Rooms;

namespace Taleweaver.UnitTests.Engine;

/// <summary>A game started midway (midway-start-spec, lot R0): the copied sheet, the chosen step, and the replay of it all.</summary>
public class MidwayStartTests
{
    private const string Blade = "hb:item/blade";
    private const string Vest = "hb:item/vest";
    private const string Spark = "hb:discipline/spark";

    [Fact]
    public void Start_Midway_WaitsForTheSheet_AndReadsNothing()
    {
        var game = Start();

        game.Log.Should().BeEmpty();
        game.Preparation!.Midway.Should().BeTrue();
        game.Preparation.Missing.Should().Be(MidwayCodes.NoEntryNode);
        game.Preparation.Adventurers.Select(a => a.Name).Should().Contain("Echo", "the adventurers unlocked on paper are offered");
        Apply(game, GameCommand.NextTurn()).Should().Be("Games.Preparing");
    }

    [Fact]
    public void AnAdventurer_IsCopied_WithoutBudget()
    {
        var game = Done(Start(), GameCommand.SetAdventurerSheet(new AdventurerSheet
        {
            Adventurer = "Echo", Xp = 2, Disciplines = [Spark], Equipped = [Blade], Pack = [Vest, Vest], Injured = true,
        }));

        var echo = game.Campaign.Party.Single();
        echo.Xp.Should().Be(5, "2 left on the sheet, 3 spent on Spark");
        echo.Disciplines.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = Spark, Xp = 3 });
        echo.Equipped.Select(i => i.Item).Should().Equal(Blade);
        echo.Pack.Select(i => i.Item).Should().Equal(Vest, Vest);
        echo.Injured.Should().BeTrue();
        game.Campaign.Items.Should().BeEquivalentTo([Blade, Vest, Vest]);
        game.Campaign.UnlockedAdventurers.Should().Equal("hb:adventurer/echo");
    }

    [Fact]
    public void ChangingASheet_LeavesNothingBehind()
    {
        var game = Done(Start(), GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook", Pack = [Vest] }));
        game = Done(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook", Pack = [] }));
        game = Done(game, GameCommand.SetSheet(new MidwaySheet { Stash = [Blade] }));
        game = Done(game, GameCommand.SetSheet(new MidwaySheet { Stash = [Vest] }));

        game.Campaign.Items.Should().Equal(Vest);
        game = Done(game, GameCommand.RemoveAdventurer("Rook"));
        game.Campaign.Party.Should().BeEmpty();
    }

    [Fact]
    public void UnknownCards_AreRefused()
    {
        var game = Start();

        Apply(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook", Equipped = ["hb:item/nothing"] })).Should().Be("Midway.UnknownItem");
        Apply(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook", Disciplines = ["hb:discipline/nothing"] })).Should().Be("Midway.UnknownDiscipline");
        Apply(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook", Xp = -1 })).Should().Be("Midway.NegativeXp");
        Apply(game, GameCommand.ChooseEntryNode("nowhere")).Should().Be("Midway.UnknownNode");
        Apply(game, GameCommand.SetLastEncounter("town")).Should().Be("Midway.NotAnEncounter");
        Apply(game, GameCommand.SetSheet(new MidwaySheet { Achievements = [new SheetAchievement("a", "Nobody")] })).Should().Be("Party.UnknownAdventurer");
    }

    [Fact]
    public void Achievement_IsTicked_WithoutSayingWho()
    {
        var game = Done(Start(), GameCommand.SetSheet(new MidwaySheet { Achievements = [new SheetAchievement("feat")] }));

        game.Campaign.Achievements.Should().ContainSingle().Which.Adventurer.Should().BeEmpty();
    }

    [Fact]
    public void SetOut_EntersTheChosenStep_WithTheSheetsFlags()
    {
        var game = Ready(Start(), "cellar");
        game = Done(game, GameCommand.SetSheet(new MidwaySheet { Gold = 40, Variables = new Dictionary<string, JsonElement?> { ["bouncer-bounced"] = JsonSerializer.SerializeToElement(true) } }));
        game = Done(game, GameCommand.SetOut());

        game.Preparation.Should().BeNull();
        game.Campaign.Gold.Should().Be(40);
        game.Campaign.VisitedNodes.Should().Equal("cellar");
        game.Campaign.Variables.Should().ContainKey("seen-the-bouncer", "the step's condition read the copied flag");
        game.Log.Select(l => l.Code).Should().Contain("midwayStart").And.NotContain("setOut");
        Apply(game, GameCommand.ChooseEntryNode("town")).Should().Be("Games.SetOut");
    }

    [Fact]
    public void TheEncounterPlayedBefore_ChoosesTheStartingZone()
    {
        var game = Done(Ready(Start(), "second"), GameCommand.SetLastEncounter("first"));
        game = Done(game, GameCommand.SetOut());

        game.Encounter!.Adventurers.Select(a => a.Position!.Value.X).Should().OnlyContain(x => x == 9);
    }

    [Fact]
    public void ALargeParty_IsToldToChooseItsGroup_WithoutBeingStopped()
    {
        var game = Ready(Start(), "cellar");
        foreach (var name in new[] { "Echo", "Ann", "Bob", "Cid" })
        {
            game = Done(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = name }));
        }

        game.Preparation!.Notices.Should().Equal(MidwayCodes.ChooseActiveGroup);
        game.Preparation.Missing.Should().BeNull();
        game = Done(game, GameCommand.SetActiveGroup("Rook", "Echo", "Ann", "Bob"));
        game.Preparation!.Notices.Should().BeEmpty();
    }

    [Fact]
    public void AGameNotStartedMidway_RefusesTheSheet()
    {
        var context = Context(midway: false);
        var game = GameEngine.Start(context, []);

        GameEngine.Apply(game, GameCommand.ChooseEntryNode("cellar"), context).Error!.Code.Should().Be("Midway.NotMidway");
    }

    [Fact]
    public void TheHistory_ReplaysTheSame_OnceSaved()
    {
        var commands = new[]
        {
            GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook", Xp = 1, Disciplines = [Spark], Equipped = [Blade] }),
            GameCommand.ImportSheet(Import(Played())),
            GameCommand.SetSheet(new MidwaySheet { Gold = 12, Stash = [Vest], Achievements = [new SheetAchievement("feat", "Rook")] }),
            GameCommand.ChooseEntryNode("cellar"),
            GameCommand.SetOut(),
        };
        static GameState Saved(GameState state) =>
            JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(state, JsonDefaults.FileOptions), JsonDefaults.FileOptions)!;
        var context = Context();
        static GameCommand SavedCommand(GameCommand command) =>
            JsonSerializer.Deserialize<GameCommand>(JsonSerializer.Serialize(command, JsonDefaults.FileOptions), JsonDefaults.FileOptions)!;

        var played = commands.Aggregate(Start(), (state, command) => Done(state, command));
        var replayed = commands.Select(SavedCommand).Aggregate(Saved(GameEngine.Start(context, [])),
            (state, command) => Saved(GameEngine.Apply(state, command, context).Value));

        JsonSerializer.Serialize(replayed, JsonDefaults.FileOptions).Should().Be(JsonSerializer.Serialize(played, JsonDefaults.FileOptions));
        played.Campaign.Achievements.Should().ContainSingle().Which.Node.Should().Be("@midway");
    }

    [Fact]
    public void AnImportedSave_FillsTheSheet_AtTheStepReached()
    {
        var file = Played();
        file.Party[0].Damage = 4;
        file.Party[0].Equipped[0].Exhausted = true;
        file.Party[0].Equipped[0].Upgrades = ["hb:upgrade/unknown"];

        var game = Done(Start(), GameCommand.ImportSheet(Import(file)));

        var rook = game.Campaign.Party.Single();
        rook.Should().BeEquivalentTo(new { Name = "Rook", Xp = 4, Damage = 0 });
        rook.Equipped.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Item = Blade, Exhausted = false });
        game.Campaign.Stash.Select(i => i.Item).Should().Equal(Vest);
        game.Campaign.Unassigned.Should().ContainSingle(i => i.Item == null, "a card still to be drawn stays to be drawn");
        game.Campaign.Items.Should().BeEquivalentTo([Blade, Vest]);
        game.Campaign.Party[0].Equipped.Concat(game.Campaign.Stash).Concat(game.Campaign.Unassigned).Select(i => i.Id).Should().OnlyHaveUniqueItems();
        game.Campaign.Variables.Should().ContainKey("bouncer-bounced").And.ContainKey("own");
        game.Preparation!.EntryNode.Should().Be("second");
        game.Preparation.LastEncounter.Should().Be("first");
        game.Preparation.LeftOut.Should().BeEquivalentTo("Stranger!", "hb:item/gone", "hb:upgrade/unknown");
        game.Preparation.Notices.Should().Equal(MidwayCodes.Imported);

        game = Done(game, GameCommand.SetOut());
        game.Campaign.VisitedNodes.Should().Equal("town", "first", "second");
        game.Encounter!.Adventurers.Select(a => a.Position!.Value.X).Should().OnlyContain(x => x == 9);
    }

    [Fact]
    public void ThePhones_ReadNeitherTheStepNorWhoIsStillToUnlock()
    {
        var game = Done(Start(), GameCommand.ImportSheet(Import(Played())));
        var view = PlayerViewProjector.Project("g", 1, game, null, ["Rook"]);

        view.Preparation!.Adventurers.Select(a => a.Name).Should().Equal("Rook");
        JsonSerializer.Serialize(view, JsonDefaults.Options).Should()
            .NotContain("Echo").And.NotContain("second").And.NotContain("bouncer").And.NotContain("Stranger");
        game = Done(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Echo" }));
        game.Preparation!.ForPhones().Adventurers.Select(a => a.Name).Should().Equal("Rook", "Echo");
    }

    [Fact]
    public void AnImportedSave_ResumedEarlier_ForgetsTheStepsAfter()
    {
        var game = Done(Start(), GameCommand.ImportSheet(Import(Played())));
        game = Done(game, GameCommand.ChooseEntryNode("first"));
        game = Done(Done(game, GameCommand.SetLastEncounter(null)), GameCommand.SetOut());

        game.Campaign.VisitedNodes.Should().Equal("first");
    }

    [Fact]
    public void AnotherScenariosExport_BringsTheParty_AndOnlyTheFlagsThisOneDeclares()
    {
        var game = Done(Start(), GameCommand.ImportSheet(Import(Played(), "hb:scenario/act-before")));

        game.Campaign.Variables.Keys.Should().Equal("bouncer-bounced");
        game.Campaign.StoreUniques.Should().BeEmpty();
        game.Preparation!.EntryNode.Should().BeNull();
        game.Preparation.Missing.Should().Be(MidwayCodes.NoEntryNode);
        game.Preparation.Notices.Should().Equal(MidwayCodes.Imported, MidwayCodes.OtherScenario);
    }

    [Fact]
    public void AFileWithNobodyKnown_IsRefused_AndChangesNothing()
    {
        var game = Done(Start(), GameCommand.SetSheet(new MidwaySheet { Gold = 7 }));
        var file = new CampaignState { Party = [new AdventurerState { Name = "Stranger!" }] };

        Apply(game, GameCommand.ImportSheet(Import(file))).Should().Be("Midway.NothingToImport");
        MidwayImport.From("hb:scenario/midway", new CampaignState()).Should().BeNull();
        game.Campaign.Gold.Should().Be(7);
    }

    [Fact]
    public void CorrectingAnImportedSheet_KeepsTheCardsThatStay()
    {
        var game = Done(Start(), GameCommand.ImportSheet(Import(Played())));
        var blade = game.Campaign.Party[0].Equipped[0].Id;
        game = Done(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook", Equipped = [Blade, Vest] }));

        game.Campaign.Party[0].Equipped.Select(i => i.Id).Should().StartWith(blade).And.OnlyHaveUniqueItems();
        game.Campaign.Items.Should().BeEquivalentTo([Blade, Vest, Vest]);
    }

    private static MidwayImport Import(CampaignState campaign, string scenario = "hb:scenario/midway") => MidwayImport.From(scenario, campaign)!;

    private static CampaignState Played() => new()
    {
        CurrentNode = "second",
        VisitedNodes = ["town", "first", "second"],
        Gold = 25,
        Party =
        [
            new AdventurerState { Name = "Rook", Xp = 4, Equipped = [new OwnedItem { Id = "item-1", Item = Blade }] },
            new AdventurerState { Name = "Stranger!" },
        ],
        Stash = [new OwnedItem { Id = "item-2", Item = Vest }, new OwnedItem { Id = "item-3", Item = "hb:item/gone" }],
        Unassigned = [new OwnedItem { Id = "item-4", Tiers = ["rare"] }],
        ItemCount = 4,
        Variables = new() { ["bouncer-bounced"] = JsonSerializer.SerializeToElement(true), ["own"] = JsonSerializer.SerializeToElement(2) },
        StoreUniques = new() { ["town"] = [Blade] },
    };

    private GameState Ready(GameState game, string entry) =>
        Done(Done(game, GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = "Rook" })), GameCommand.ChooseEntryNode(entry));

    private static GameState Start() => GameEngine.Start(Context(), []);

    private static string? Apply(GameState game, GameCommand command) => GameEngine.Apply(game, command, Context()).Error?.Code;

    private static GameState Done(GameState game, GameCommand command)
    {
        var result = GameEngine.Apply(game, command, Context());
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        return result.Value;
    }

    private static GameContext Context(bool midway = true)
    {
        var catalog = new Catalog([new Pack
        {
            Manifest = new PackManifest { Id = "hb", Name = En("hb") },
            Adventurers =
            [
                new Adventurer { Id = "hb:adventurer/rook", Name = En("Rook") },
                new Adventurer { Id = "hb:adventurer/echo", Name = En("Echo"), Hidden = true },
            ],
            Items =
            [
                new Item { Id = Blade, Name = En("Blade"), Type = "weapon", Tier = "mundane", Cost = 30 },
                new Item { Id = Vest, Name = En("Vest"), Type = "armor", Tier = "mundane", Cost = 10 },
            ],
            Disciplines = [new Discipline { Id = Spark, Name = En("Spark"), Tree = "cruor", Level = 1, Cost = 3 }],
        }]);
        Node[] nodes =
        [
            new() { Id = "town", Type = "scene", Next = "cellar" },
            Read<Node>("""
                {"id":"cellar","type":"scene","next":"@end","mechanics":[
                  {"do":"branch","if":[{"var":"bouncer-bounced","value":true}],"then":[{"do":"setVar","var":"seen-the-bouncer"}]}]}
                """),
            Read<Node>("""{"id":"first","type":"encounter","lootLevel":"common","endConditions":[{"id":"win","kind":"win","next":"second"}]}"""),
            Read<Node>("""
                {"id":"second","type":"encounter","lootLevel":"common",
                 "map":{"zones":[{"id":"west","kind":"startingZone","rect":{"x":0,"y":0,"w":1,"h":2}},
                                 {"id":"east","kind":"startingZone","rect":{"x":9,"y":0,"w":1,"h":2}}]},
                 "setup":{"adventurersStartWhen":[{"if":[{"var":"lastEncounter","value":"first"}],"zones":["east"]}]},
                 "endConditions":[{"id":"win","kind":"win","next":"@end"},{"id":"lose","kind":"lose"}]}
                """),
        ];
        var scenario = new Scenario { Id = "hb:scenario/midway", Title = En("Midway"), Start = "town", Nodes = nodes, Variables = [Read<JsonElement>("""{"id":"bouncer-bounced","type":"bool"}""")] };
        return new GameContext(scenario, catalog, new SeededRandomSource(7)) { Options = new GameOptions { Midway = midway } };
    }

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonDefaults.Options)!;

    private static Dictionary<string, string> En(string text) => new() { ["en"] = text };
}

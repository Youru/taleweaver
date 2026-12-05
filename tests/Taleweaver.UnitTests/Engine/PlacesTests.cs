using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>
/// Places and once-only things (data model §3.6, §3.7.2): ending a turn on a token or a tile, entering printed water,
/// several activation modes, figures moved by an event, once per Adventurer, a carried thing lost, adventurers unlocked.
/// </summary>
public class PlacesTests
{
    private const string Tiles = """
        "map":{"tiles":[{"ref":"hb:tile/pond","x":0,"y":0,"rotation":0},{"ref":"hb:tile/field","x":6,"y":0,"rotation":0}],
               "tokens":[{"id":"exit","type":"hb:token/exit","color":"blue","x":3,"y":3},{"id":"chest","type":"hb:token/objective","color":"red","x":4,"y":4}],
               "zones":[{"id":"pit","rect":{"x":8,"y":2}}]}
        """;

    private const string Exit = """
        "tokens":{"exit:blue":{"mode":["adjacentEncounterAction","endTurnOn"]},"objective:red":{"mode":"adjacentEncounterAction"}}
        """;

    // ---- Ending a turn on a token, several modes ----

    [Fact]
    public void AnExit_ReadByAnAdjacentAction_WonByEndingATurnOnIt()
    {
        var game = Game(Fight(events: """
            {"id":"read","trigger":{"on":"tokenActivated","token":"exit:blue","mode":"adjacentEncounterAction"},"actions":[{"do":"gainGold","amount":1}]},
            {"id":"won","trigger":{"on":"tokenActivated","token":"exit:blue","mode":"endTurnOn"},"actions":[{"do":"endEncounter","endCondition":"win"}]}
            """));

        // The GM's button: the first mode
        game.Do(GameCommand.ActivateToken("exit:blue"));
        game.State.Campaign.Gold.Should().Be(1);
        game.Codes.Should().NotContain("encounterEnd");

        game.Do(GameCommand.NextTurn()).Do(GameCommand.Move(game.CurrentCard, new Cell(3, 3))).Do(GameCommand.NextTurn());

        game.Codes.Should().Contain("encounterEnd");
        game.State.Campaign.Gold.Should().Be(1);
        SameWhenReplayed(game);
    }

    [Fact]
    public void AModeTheTokenHasNot_IsRefused()
    {
        var game = Game(Fight());

        GameEngine.Apply(game.State, GameCommand.ActivateToken("objective:red", "endTurnOn"), game.Context).IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void EndingATurnElsewhere_ActivatesNothing()
    {
        var game = Game(Fight(events: """{"id":"won","trigger":{"on":"tokenActivated","token":"exit:blue","mode":"endTurnOn"},"actions":[{"do":"gainGold","amount":1}]}"""));

        game.Do(GameCommand.NextTurn()).Do(GameCommand.Move(game.CurrentCard, new Cell(3, 4))).Do(GameCommand.NextTurn());

        game.State.Campaign.Gold.Should().Be(0);
    }

    // ---- Ending a turn on a tile ----

    [Fact]
    public void TurnEnd_OnATile_OnlyThere()
    {
        var game = Game(Fight(events: """{"id":"on-pond","trigger":{"on":"turnEnd","tile":"hb:tile/pond"},"actions":[{"do":"gainGold","amount":1}]}"""));

        game.Do(GameCommand.NextTurn()).Do(GameCommand.Move(game.CurrentCard, new Cell(7, 1))).Do(GameCommand.NextTurn());
        game.State.Campaign.Gold.Should().Be(0);

        game.Do(GameCommand.Move(game.CurrentCard, new Cell(1, 1))).Do(GameCommand.NextTurn());
        game.State.Campaign.Gold.Should().Be(1);
    }

    [Fact]
    public void TurnEnd_OnAToken_NeedsAKnownSquare()
    {
        var game = Game(Fight(events: """{"id":"on-exit","trigger":{"on":"turnEnd","token":"exit:blue"},"actions":[{"do":"gainGold","amount":1}]}"""));

        game.Do(GameCommand.NextTurn()).Do(GameCommand.NextTurn());

        game.State.Campaign.Gold.Should().Be(0);
    }

    // ---- Entering water ----

    [Fact]
    public void EnteringPrintedWater_FiresOnlyOnTheWayIn()
    {
        var game = Game(Fight(events: """{"id":"splash","trigger":{"on":"enterTerrain","terrain":"water","tile":["hb:tile/pond"],"printed":true},"actions":[{"do":"gainGold","amount":1}]}"""));

        game.Do(GameCommand.Move("adventurer:A", new Cell(3, 3)));
        game.State.Campaign.Gold.Should().Be(0);

        game.Do(GameCommand.Move("adventurer:A", new Cell(0, 0))).Do(GameCommand.Move("adventurer:A", new Cell(1, 0)));
        game.State.Campaign.Gold.Should().Be(1);

        game.Do(GameCommand.Move("adventurer:A", new Cell(2, 2))).Do(GameCommand.Move("adventurer:A", new Cell(1, 0)));
        game.State.Campaign.Gold.Should().Be(2);
        SameWhenReplayed(game);
    }

    [Fact]
    public void AnEnterToken_IsActivatedOnce_WhenAnAdventurerMovesOntoIt()
    {
        var game = Game(Fight(
            events: """{"id":"onto","trigger":{"on":"tokenActivated","token":"objective:red"},"actions":[{"do":"gainGold","amount":1}]}""",
            tokens: """ "tokens":{"objective:red":{"mode":"enter"}} """));

        game.Do(GameCommand.Move("adventurer:A", new Cell(4, 4))).Do(GameCommand.Move("adventurer:A", new Cell(4, 3))).Do(GameCommand.Move("adventurer:A", new Cell(4, 4)));

        game.State.Campaign.Gold.Should().Be(1);
    }

    // ---- Figures moved by an event ----

    [Fact]
    public void MoveFigure_IntoAZone_TheGmIsToldWhenNoSquareIsLeft()
    {
        var game = Game(Fight("""{"family":"imp"},{"family":"imp"}""",
            start: """{"do":"moveFigure","family":"imp","at":{"zone":"pit"},"text":{"en":"Move the Imps into the pit."}}"""));

        game.Encounter.Combatants.Count(c => c.Position == new Cell(8, 2)).Should().Be(1);
        game.Codes.Should().Contain("figureMoved").And.Contain("figureMoveManual");
        SameWhenReplayed(game);
    }

    [Fact]
    public void MoveFigure_TheAuthor_OntoAToken()
    {
        var game = Game(Fight(events: """
            {"id":"jump","trigger":{"on":"tokenActivated","token":"objective:red"},"actions":[{"do":"moveFigure","who":"author","at":{"on":"token:exit:blue"},"text":{"en":"Place your figure on the Exit."}}]}
            """));

        game.Do(GameCommand.ActivateToken("objective:red") with { Author = "B" });

        game.Encounter.Adventurers.Single(a => a.Name == "B").Position.Should().Be(new Cell(3, 3));
    }

    // ---- Once per Adventurer ----

    [Fact]
    public void OncePerAdventurer_EachMayDoItOnce()
    {
        var game = Game(Fight(events: """{"id":"chest","trigger":{"on":"tokenActivated","token":"objective:red"},"oncePerAdventurer":true,"actions":[{"do":"gainGold","amount":1}]}"""));

        game.Do(GameCommand.ActivateToken("objective:red") with { Author = "A" })
            .Do(GameCommand.ActivateToken("objective:red") with { Author = "A" })
            .Do(GameCommand.ActivateToken("objective:red") with { Author = "B" });

        game.State.Campaign.Gold.Should().Be(2);
    }

    // ---- A carried thing lost ----

    [Fact]
    public void CarriedLost_IsATrigger()
    {
        var game = Game(Fight(
            start: """{"do":"carry","id":"gem","who":"A"},{"do":"loseCarried","id":"gem"}""",
            events: """{"id":"gone","trigger":{"on":"carriedLost","carried":"gem"},"actions":[{"do":"gainGold","amount":3}]}"""));

        game.State.Campaign.Gold.Should().Be(3);
    }

    // ---- Adventurers unlocked ----

    [Fact]
    public void UnlockAdventurer_IsKeptInTheCampaign()
    {
        var game = Game(Fight(start: """{"do":"unlockAdventurer","ref":"hb:adventurer/hidden"}"""));

        game.State.Campaign.UnlockedAdventurers.Should().Equal("hb:adventurer/hidden");
        game.Codes.Should().Contain("adventurerUnlocked");
    }

    [Fact]
    public void ACompanysUnlockedAdventurer_IsOffered_NotAsASpoiler()
    {
        var catalog = Catalog();
        var before = new PartyPreparation();
        PartyRules.Describe(before, null, catalog);
        before.Adventurers.Should().NotContain(a => a.Id == "hb:adventurer/hidden");

        var after = new PartyPreparation();
        PartyRules.Describe(after, null, catalog, unlocked: ["hb:adventurer/hidden"]);
        after.Adventurers.Should().ContainSingle(a => a.Id == "hb:adventurer/hidden").Which.Hidden.Should().BeFalse();
    }

    // ---- Helpers ----

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonDefaults.Options)!;

    private static void SameWhenReplayed(EngineDriver game)
    {
        GameState Saved(GameState state) =>
            JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(state, JsonDefaults.FileOptions), JsonDefaults.FileOptions)!;
        var replayed = game.History.Aggregate(Saved(GameEngine.Start(game.Context, game.Party)),
            (state, command) => Saved(GameEngine.Apply(state, command, game.Context).Value));
        JsonSerializer.Serialize(replayed, JsonDefaults.FileOptions).Should().Be(JsonSerializer.Serialize(game.State, JsonDefaults.FileOptions));
    }

    private static Node Fight(string setup = "", string start = "", string events = "", string tokens = Exit)
    {
        var all = new[] { start.Length > 0 ? $$$"""{"id":"start","trigger":{"on":"encounterStart"},"actions":[{{{start}}}]}""" : "", events };
        return Read<Node>($$$"""
            {"id":"fight","type":"encounter","lootLevel":"common","setup":{"combatants":[{{{setup}}}]},
             "events":[{{{string.Join(',', all.Where(e => e.Length > 0))}}}],
             "endConditions":[{"id":"win","kind":"win","next":"@end"},{"id":"lose","kind":"lose"}],
             {{{Tiles}}},{{{tokens}}}}
            """);
    }

    private static Catalog Catalog()
    {
        var name = new Dictionary<string, string> { ["en"] = "Places" };
        var pack = new Pack
        {
            Manifest = new PackManifest { Id = "hb", Name = name },
            Rules = Read<PackRules>("""{"lootDecks":[{"lootLevel":"common","cards":[{"kind":"gold","value":5,"count":9}]}]}"""),
            Combatants =
            [
                Read<Combatant>("""
                    {"id":"hb:combatant/imp","family":"imp","name":{"en":"Imp"},"kind":"intelligent","lootLevel":"common","activation":"1-3",
                     "initiativeCards":["hb:initiative/imp"],"stats":{"health":4,"armor":1},
                     "aiSteps":[{"condition":{"text":{"en":"Always"},"kind":"always"},"instructions":[{"text":{"en":"Bite."}}]}]}
                    """),
            ],
            Adventurers =
            [
                Read<Adventurer>("""{"id":"hb:adventurer/open","name":{"en":"Open"}}"""),
                Read<Adventurer>("""{"id":"hb:adventurer/hidden","name":{"en":"Hidden"},"hidden":true}"""),
            ],
            Tiles =
            [
                Read<Tile>("""{"id":"hb:tile/pond","name":"Pond","terrain":["www...","......","......","......","......","......"]}"""),
                Read<Tile>("""{"id":"hb:tile/field","name":"Field","terrain":["......","......","......","......","......","......"]}"""),
            ],
            Tokens =
            [
                Read<TokenType>("""{"id":"hb:token/exit","name":{"en":"Exit"},"category":"exit"}"""),
                Read<TokenType>("""{"id":"hb:token/objective","name":{"en":"Objective"},"category":"objective"}"""),
            ],
        };
        return new Catalog([pack]);
    }

    private static EngineDriver Game(Node node) =>
        new(new Scenario { Id = "hb:scenario/places", Title = new Dictionary<string, string> { ["en"] = "Places" }, Start = "fight", Nodes = [node] }, Catalog(), "A", "B");
}

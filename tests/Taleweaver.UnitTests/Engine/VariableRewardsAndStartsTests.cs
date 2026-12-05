using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>Compound Item types, rewards that count, starting zones chosen by a condition, tokens already gone.</summary>
public class VariableRewardsAndStartsTests
{
    // ---- gainItem: "armor/core" ----

    [Fact]
    public void GainItem_CompoundType_DrawsAnyOfItsTypes()
    {
        var game = Game(Scene("""{"do":"gainItem","pick":"random","type":"armor/core","count":6,"who":"A"}"""));

        var drawn = Member(game, "A").Pack.Select(o => o.Item).ToList();
        drawn.Should().HaveCount(6).And.OnlyContain(id => id == "hb:item/vest" || id == "hb:item/gem");
        SameWhenReplayed(game);
    }

    [Fact]
    public void GainItem_CompoundType_IsOfferedAsAChoice()
    {
        var game = Game(Scene("""{"do":"gainItem","pick":"choice","type":"armor/core","who":"A"}"""));

        game.State.Prompt!.Options.Should().HaveCount(2);
    }

    // ---- amountPer ----

    [Fact]
    public void GainXp_PerLootCollected_CountsEachAdventurersCards()
    {
        var game = Game(Fight(imps: 3, events: """
            {"id":"x","trigger":{"on":"tokenActivated","token":"loot:red"},"actions":[{"do":"gainXp","amount":1,"each":true,"amountPer":"lootCollected"}]}
            """));

        game.Do(Command("""{"type":"damage","instance":"imp-1","value":4,"author":"adventurer:A"}"""));
        game.Do(Command("""{"type":"damage","instance":"imp-2","value":4,"author":"adventurer:A"}"""));
        game.Do(Command("""{"type":"damage","instance":"imp-3","value":4,"author":"adventurer:B"}"""));
        game.Do(GameCommand.ActivateToken("loot:red"));

        Member(game, "A").Xp.Should().Be(2);
        Member(game, "B").Xp.Should().Be(1);
        SameWhenReplayed(game);
    }

    [Fact]
    public void GainGold_PerVariable_MultipliesTheAmount()
    {
        var game = Game(Scene("""{"do":"setVar","var":"nests","value":3},{"do":"gainGold","amount":10,"amountPer":"nests"}"""));

        game.State.Campaign.Gold.Should().Be(30);
    }

    [Fact]
    public void GainXp_PerVariable_WithoutAmount_GivesOneEach()
    {
        var game = Game(Scene("""{"do":"setVar","var":"nests","value":2},{"do":"gainXp","each":true,"amountPer":"nests"}"""));

        game.State.Campaign.Party.Select(a => a.Xp).Should().Equal(2, 2);
    }

    // ---- adventurersStartWhen ----

    [Fact]
    public void StartingZone_FollowsTheLastEncounter()
    {
        var game = Game(Fight(id: "start", next: "second"), Second());

        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Prompt?.Kind == "continue")
        {
            game.Answer("continue");
        }

        game.State.Encounter!.Node.Should().Be("second");
        game.Encounter.Adventurers.Select(a => a.Position!.Value.X).Should().OnlyContain(x => x == 9);
        SameWhenReplayed(game);
    }

    [Fact]
    public void StartingZone_WithoutTheCondition_TakesTheOthers()
    {
        var game = Game(Read<Node>("""{"id":"start","type":"scene","next":"second"}"""), Second());
        while (game.State.Prompt?.Kind == "continue")
        {
            game.Answer("continue");
        }

        game.Encounter.Adventurers.Select(a => a.Position!.Value.X).Should().OnlyContain(x => x == 0);
    }

    // ---- a token that left the board ----

    [Fact]
    public void ActivateToken_AlreadyRemoved_IsRefused()
    {
        var game = Game(Fight(map: ""","map":{"tokens":[{"id":"red","type":"hb:token/loot","color":"red","x":1,"y":1}]}"""));
        game.Do(GameCommand.ActivateToken("loot:red"));

        var again = GameEngine.Apply(game.State, GameCommand.ActivateToken("loot:red"), game.Context);

        again.IsSuccess.Should().BeFalse();
        again.Error!.Code.Should().Be("Encounters.TokenRemoved");
    }

    private static Node Second() => Read<Node>("""
        {"id":"second","type":"encounter","lootLevel":"common",
         "map":{"zones":[{"id":"west","kind":"startingZone","rect":{"x":0,"y":0,"w":1,"h":2}},
                         {"id":"east","kind":"startingZone","rect":{"x":9,"y":0,"w":1,"h":2}}]},
         "setup":{"adventurersStartWhen":[{"if":[{"var":"lastEncounter","value":"start"}],"zones":["east"]}]},
         "endConditions":[{"id":"win","kind":"win","next":"@end"},{"id":"lose","kind":"lose"}]}
        """);

    private static AdventurerState Member(EngineDriver game, string name) => game.State.Campaign.Party.Single(a => a.Name == name);

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonDefaults.Options)!;

    private static GameCommand Command(string json) => Read<GameCommand>(json);

    private static void SameWhenReplayed(EngineDriver game)
    {
        GameState Saved(GameState state) =>
            JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(state, JsonDefaults.FileOptions), JsonDefaults.FileOptions)!;
        var replayed = game.History.Aggregate(Saved(GameEngine.Start(game.Context, game.Party)),
            (state, command) => Saved(GameEngine.Apply(state, command, game.Context).Value));
        JsonSerializer.Serialize(replayed, JsonDefaults.FileOptions).Should().Be(JsonSerializer.Serialize(game.State, JsonDefaults.FileOptions));
    }

    private static Node Scene(string mechanics) =>
        Read<Node>($$"""{"id":"start","type":"scene","mechanics":[{{mechanics}}],"next":"@end"}""");

    private static Node Fight(string events = "", int imps = 0, string id = "start", string map = "", string next = "@end")
    {
        var setup = string.Join(',', Enumerable.Repeat("""{"family":"imp"}""", imps));
        return Read<Node>($$$"""
            {"id":"{{{id}}}","type":"encounter","lootLevel":"common","setup":{"combatants":[{{{setup}}}]},
             "tokens":{"loot:red":{}},"events":[{{{events}}}],
             "endConditions":[{"id":"win","kind":"win","next":"{{{next}}}"},{"id":"lose","kind":"lose"}]{{{map}}}}
            """);
    }

    private static EngineDriver Game(params Node[] nodes)
    {
        var name = new Dictionary<string, string> { ["en"] = "Rewards" };
        var pack = new Pack
        {
            Manifest = new PackManifest { Id = "hb", Name = name },
            Rules = Read<PackRules>("""{"lootDecks":[{"lootLevel":"common","cards":[{"kind":"gold","value":5,"count":9}]}]}"""),
            Combatants =
            [
                Read<Combatant>("""
                    {"id":"hb:combatant/imp","family":"imp","name":{"en":"Imp"},"kind":"intelligent","lootLevel":"common","activation":"1-3",
                     "initiativeCards":["hb:initiative/imp"],"stats":{"health":4}}
                    """),
            ],
            Items =
            [
                Read<Item>("""{"id":"hb:item/blade","name":{"en":"Blade"},"type":"weapon","tier":"common"}"""),
                Read<Item>("""{"id":"hb:item/vest","name":{"en":"Vest"},"type":"armor","tier":"common"}"""),
                Read<Item>("""{"id":"hb:item/gem","name":{"en":"Gem"},"type":"core","tier":"common"}"""),
            ],
        };
        return new EngineDriver(new Scenario { Id = "hb:scenario/rewards", Title = name, Start = "start", Nodes = nodes }, new Catalog([pack]), "A", "B");
    }
}

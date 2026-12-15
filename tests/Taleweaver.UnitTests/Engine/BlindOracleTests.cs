using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>
/// Blind oracles: expectations written from the rules alone, without reading the engine (cases INI, URG, EFF and DTH
/// of the bench's blind-oracle file, kept outside this repository). They are copied as written: a failure is a gap
/// to judge, never a value to adjust here. Generic figures only, no game text.
/// </summary>
public class BlindOracleTests
{
    private const string Paralyze = "paralyze";
    private const string ImpCard = "hb:initiative/imp";

    [Fact]
    public void Ini01_DefeatedFigure_LeavesTheTrackAtOnce()
    {
        var game = Game(Fight(imps: 1));
        game.Do(GameCommand.NextTurn());

        game.Do(GameCommand.Defeat("imp-1"));

        game.Encounter.InitiativeTrack.Should().NotContain(ImpCard);
    }

    [Fact]
    public void Ini03_GroupCard_StaysWhileAFigureOfTheGroupRemains()
    {
        var game = Game(Fight(imps: 2));
        game.Do(GameCommand.NextTurn());

        game.Do(GameCommand.Defeat("imp-1"));
        game.Encounter.InitiativeTrack.Should().Contain(ImpCard);

        game.Do(GameCommand.Defeat("imp-2"));
        game.Encounter.InitiativeTrack.Should().NotContain(ImpCard);
    }

    [Fact]
    public void Eff02_Paralyze_SkipsTheNextTurn_ThenImmunity()
    {
        var game = Game(Fight(imps: 2));
        game.Do(GameCommand.SetEffect("imp-1", Paralyze, true));

        for (var i = 0; i < 4 && game.State.Prompt is null; i++)
        {
            game.Do(GameCommand.NextTurn());
        }

        game.State.Prompt!.Instance.Should().Be("imp-2", "the paralyzed imp-1 takes no action");
        game.Combatant("imp-1").Effects.Should().NotContain(Paralyze);
        game.Do(GameCommand.SetEffect("imp-1", Paralyze, true));
        game.Combatant("imp-1").Effects.Should().NotContain(Paralyze, "it is now immune");
    }

    [Fact]
    public void Urg01_RoundWithNoTrueStep_NoDefeat_NoSpawn_AddsUrgency()
    {
        var game = Game(Fight()).PlayRound().Turn();

        game.Encounter.Urgency.Should().Be(1);
    }

    [Fact]
    public void Urg03_OpponentParalyzedForItsWholeTurn_AddsNoUrgency()
    {
        var game = Game(Fight());
        game.Do(GameCommand.SetEffect("imp-1", Paralyze, true));

        game.PlayRound().Turn();

        game.Encounter.Urgency.Should().Be(0);
    }

    [Fact]
    public void Urg04_DefeatInTheRound_AddsNoUrgency()
    {
        var game = Game(Fight(imps: 2));
        game.Do(GameCommand.NextTurn()).Do(GameCommand.Defeat("imp-1"));

        game.PlayRound().Turn();

        game.Encounter.Urgency.Should().Be(0);
    }

    [Fact]
    public void Urg04_SpawnInTheRound_AddsNoUrgency()
    {
        var spawn = new ScenarioAction { Do = "spawn", Family = "imp", Count = 1 };
        var game = Game(Fight(events: On("roundEnd", spawn))).PlayRound().Turn();

        game.Encounter.Urgency.Should().Be(0);
    }

    [Fact]
    public void Urg05_FourthUrgency_DefeatsTheAdventurers()
    {
        var game = Game(Fight());

        for (var round = 0; round < 4 && !game.Encounter.Ended && game.State.Prompt?.Kind != PromptKinds.Choice; round++)
        {
            game.PlayRound().Turn();
        }

        game.Codes.Should().Contain("urgencyDefeat");
    }

    [Fact]
    public void Urg06_NoOpponentLeft_RoundAddsUrgency()
    {
        var game = Game(Fight());
        game.Do(GameCommand.NextTurn()).Do(GameCommand.Defeat("imp-1"));
        game.PlayRound().Turn();
        var before = game.Encounter.Urgency;
        var round = game.Encounter.Round;

        for (var i = 0; i < 10 && game.Encounter.Round == round && !game.Encounter.Ended; i++)
        {
            game.Do(GameCommand.NextTurn());
        }

        game.Encounter.Round.Should().Be(round + 1);
        game.Encounter.Urgency.Should().Be(before + 1);
    }

    [Fact]
    public void Dth03_DefeatedIntelligent_LosesItsTokens_OthersKeepTheirs()
    {
        var game = Game(Fight(imps: 2));
        game.Do(GameCommand.Damage("imp-2", 2)).Do(GameCommand.Damage("imp-1", 3));

        game.Do(GameCommand.Damage("imp-1", 1));

        game.Encounter.Combatants.Where(c => c.Instance == "imp-1" && !c.Defeated).Should().BeEmpty();
        game.Combatant("imp-2").Damage.Should().Be(2);
        game.Encounter.InitiativeTrack.Should().Contain(ImpCard);
    }

    private static ScenarioEvent On(string trigger, ScenarioAction action) =>
        new() { Id = "event", Trigger = new EventTrigger { On = trigger }, Once = true, Actions = [action] };

    private static Dictionary<string, string> Text(string text) => new() { ["en"] = text };

    private static Node Fight(int imps = 1, ScenarioEvent? events = null)
    {
        var placed = string.Join(',', Enumerable.Repeat("""{"family":"imp"}""", imps));
        var node = Read<Node>($$$"""
            {"id":"fight","type":"encounter","lootLevel":"common","setup":{"combatants":[{{{placed}}}]},
             "endConditions":[{"id":"win","kind":"win"},{"id":"lose","kind":"lose"}]}
            """);
        return events is null ? node : node with { Events = [events] };
    }

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonDefaults.Options)!;

    private static EngineDriver Game(Node node) => new(
        new Scenario { Id = "hb:scenario/oracles", Title = Text("Oracles"), Start = node.Id, Nodes = [node] },
        new Catalog([new Pack
        {
            Manifest = new PackManifest { Id = "hb", Name = Text("Homebrew") },
            Combatants =
            [
                Read<Combatant>("""
                    {"id":"hb:combatant/imp","family":"imp","name":{"en":"Imp"},"kind":"intelligent","lootLevel":"common","activation":"1-3",
                     "initiativeCards":["hb:initiative/imp"],"stats":{"health":4},
                     "aiSteps":[{"condition":{"text":{"en":"Adjacent?"}},"instructions":[]}]}
                    """),
            ],
        }]),
        "A");
}

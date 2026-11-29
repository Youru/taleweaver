using System.Text.Json;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>"inParty.&lt;name&gt;": a branch on who is still in the party.</summary>
public class PartyConditionTests
{
    private static readonly Catalog Catalog = new([new Pack { Manifest = new PackManifest { Id = "hb", Name = En("Homebrew") } }]);

    [Fact]
    public void InParty_MemberStillThere_BranchIsTaken() =>
        Game(IfInParty("rook")).State.Campaign.Gold.Should().Be(Game().State.Campaign.Gold + 5);

    [Fact]
    public void InParty_AfterLeaveParty_BranchIsNotTaken() =>
        Game(new ScenarioAction { Do = "leaveParty", Extra = new Dictionary<string, JsonElement> { ["adventurer"] = JsonSerializer.SerializeToElement("Rook") } }, IfInParty("Rook"))
            .State.Campaign.Gold.Should().Be(Game().State.Campaign.Gold);

    private static ScenarioAction IfInParty(string name) => new()
    {
        Do = "branch",
        If = [new EventCondition { Var = $"inParty.{name}", Value = JsonSerializer.SerializeToElement(true) }],
        Then = [new ScenarioAction { Do = "gainGold", Amount = 5 }],
    };

    private static EngineDriver Game(params ScenarioAction[] actions) =>
        new(new Scenario
        {
            Id = "hb:scenario/party",
            Title = En("Party"),
            Start = "town",
            Nodes = [new Node { Id = "town", Type = "scene", Next = "@end", Mechanics = actions }],
        }, Catalog);

    private static Dictionary<string, string> En(string text) => new() { ["en"] = text };
}

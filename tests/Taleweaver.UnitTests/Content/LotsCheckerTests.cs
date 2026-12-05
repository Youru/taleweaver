using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;

namespace Taleweaver.UnitTests.Content;

/// <summary>The fields of the play-spec lots 2 to 4, as the checker reads them.</summary>
public class LotsCheckerTests
{
    [Fact]
    public void WhatTheEngineNowPlays_IsNotFlagged()
    {
        var report = Check("""
            {"id":"fight","type":"encounter","lootLevel":"common","setup":{"combatants":[{"ref":"figure:altar"},{"ref":"figure:root"}]},
             "figures":[{"id":"altar","stats":{"health":3}}],"endConditions":[{"id":"win","kind":"win","next":"@end"}],
             "events":[{"id":"start","trigger":{"on":"encounterStart"},"actions":[{"do":"setCounter","id":"time"},{"do":"delay","rounds":1,"actions":[{"do":"modifyFigure","instance":"altar"}]}]},
                       {"id":"late","trigger":{"on":"counter","counter":"time","value":3},"conditions":[{"var":"counter.time","op":">=","value":3},{"var":"carried.idol","value":true}]},
                       {"id":"end","trigger":{"on":"turnEnd"}}]}
            """);

        report.Errors.Should().BeEmpty();
        report.Warnings.Select(w => w.Code).Should().NotContain(["Scenarios.UnknownAction", "Scenarios.UnknownTrigger", "Scenarios.UnknownVariable", "Scenarios.UnknownCounter"]);
    }

    [Fact]
    public void BrokenLinks_AreFlagged()
    {
        var report = Check("""
            {"id":"fight","type":"encounter","lootLevel":"common","keepBoardFrom":"nowhere","setup":{"combatants":[{"ref":"figure:ghost"}]},
             "encounterEspers":[{"ref":"hb:combatant/none","summoner":"boss"}],"endConditions":[{"id":"win","kind":"win","next":"@end"}],
             "events":[{"id":"late","trigger":{"on":"counter","counter":"time"},"actions":[{"do":"gainItem","pick":"maybe"},{"do":"askSkillCheck","mode":"group"}]}]}
            """);

        report.Errors.Select(e => e.Code).Should().Contain(
            ["Scenarios.UnknownBoard", "Scenarios.UnknownFigure", "Scenarios.UnknownEsper", "Scenarios.BadPick", "Scenarios.BadCheckMode"]);
        report.Warnings.Select(w => w.Code).Should().Contain("Scenarios.UnknownCounter");
    }

    [Fact]
    public void EveryExitUnderACondition_IsFlagged()
    {
        var report = Check("""{"id":"fight","type":"storyRound","ventureForth":[{"node":"@end","if":[{"var":"key","value":true}]}]}""");

        report.Warnings.Select(w => w.Code).Should().Contain(["Scenarios.NoUnconditionalExit", "Scenarios.UnknownVariable"]);
    }

    [Fact]
    public void ItemTypes_AmountPer_AndConditionalStarts_AreChecked()
    {
        var report = Check("""
            {"id":"fight","type":"encounter","lootLevel":"common",
             "map":{"zones":[{"id":"west","kind":"startingZone","rect":{"x":0,"y":0}},{"id":"east","kind":"startingZone","rect":{"x":5,"y":0}}]},
             "setup":{"adventurersStartWhen":[{"if":[{"var":"lastEncounter","value":"nowhere"}],"zones":["north"]}]},
             "endConditions":[{"id":"win","kind":"win","next":"@end","mechanics":[
               {"do":"gainItem","pick":"random","type":"armor/ring"},
               {"do":"gainXp","each":true,"amountPer":"counter.never"},
               {"do":"gainGold","amountPer":"lastEncounter"},
               {"do":"showText","amountPer":"round"}]}]}
            """);

        report.Errors.Select(e => e.Code).Should().Contain(
            ["Scenarios.UnknownItemType", "Scenarios.UnknownAmountPer", "Scenarios.UnknownStartingZone", "Scenarios.UnknownEncounter"]);
        report.Errors.Where(e => e.Code == "Scenarios.UnknownAmountPer").Should().HaveCount(2);
        report.Warnings.Select(w => w.Code).Should().Contain("Scenarios.IgnoredAmountPer");
    }

    [Fact]
    public void ItemTypes_AmountPer_AndConditionalStarts_WellFormed_PassClean()
    {
        var report = Check("""
            {"id":"fight","type":"encounter","lootLevel":"common",
             "map":{"zones":[{"id":"west","kind":"startingZone","rect":{"x":0,"y":0}},{"id":"east","kind":"startingZone","rect":{"x":5,"y":0}}]},
             "setup":{"adventurersStartWhen":[{"if":[{"var":"lastEncounter","value":"fight"}],"zones":["east"]}]},
             "endConditions":[{"id":"win","kind":"win","next":"@end","mechanics":[
               {"do":"gainItem","pick":"random","type":"armor/core"},
               {"do":"gainXp","each":true,"amountPer":"lootCollected"},
               {"do":"gainGold","amount":5,"amountPer":"defeated.imp"}]}]}
            """);

        report.Errors.Select(e => e.Code).Should().NotContain(
            ["Scenarios.UnknownItemType", "Scenarios.UnknownAmountPer", "Scenarios.UnknownStartingZone", "Scenarios.UnknownEncounter"]);
        report.Warnings.Select(w => w.Code).Should().NotContain(["Scenarios.IgnoredAmountPer", "Scenarios.UnknownVariable"]);
    }

    private static ScenarioReport Check(string node)
    {
        var name = new Dictionary<string, string> { ["en"] = "Lots" };
        var scenario = new Scenario
        {
            Id = "hb:scenario/lots",
            Title = name,
            Start = "fight",
            Nodes = [JsonSerializer.Deserialize<Node>(node, JsonDefaults.Options)!],
        };
        Item[] items =
        [
            new() { Id = "hb:item/vest", Name = name, Type = "armor" },
            new() { Id = "hb:item/gem", Name = name, Type = "core" },
        ];
        return ScenarioChecker.Check(scenario, new Catalog([new Pack { Manifest = new PackManifest { Id = "hb", Name = name }, Items = items }]));
    }
}

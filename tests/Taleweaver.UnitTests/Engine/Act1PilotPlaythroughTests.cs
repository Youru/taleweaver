using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>The pilot of Act 1 (The MAST, scenarios/um1/act1-pilot.json) played through the engine, as a GM would.</summary>
public class Act1PilotPlaythroughTests
{
    private static async Task<EngineDriver> StartAsync()
    {
        var scenario = await RepositoryContent.CreateStore().GetScenarioAsync("um1:scenario/act1", CancellationToken.None)
                       ?? throw new InvalidOperationException("Act 1 pilot not found.");
        return new EngineDriver(scenario, await RepositoryContent.CatalogAsync(), "Nightingale", "Remi", "Zeke", "Rook");
    }

    [ContentFact]
    public async Task Play_TheMastToTheGraduation_GradesThePartyAndPaysTheRightReward()
    {
        var game = await StartAsync();

        // Before the MAST, then Day 1: the red totem spawns 3 Cave Sickles, the blue loot gives 2 bonus points
        game.Continue();
        game.Encounter.Node.Should().Be("the-mast-day-1");
        game.Do(GameCommand.ActivateToken("totem:red"));
        game.Encounter.Combatants.Should().HaveCount(3).And.OnlyContain(c => c.Family == "cave-sickle");
        game.Do(GameCommand.ActivateToken("loot:blue"));
        game.Do(GameCommand.ReachEndCondition("win"));
        game.State.Prompt!.Kind.Should().Be(PromptKinds.Number);
        game.Do(GameCommand.AnswerNumber(16));
        game.State.Campaign.Variables["mast-grade"].GetInt32().Should().Be(18);
        game.Continue();

        // Wrong Way → Setting up Camp: Zeke passes his Perception check → Check out the Loot → Cozy Fire
        game.Continue();
        game.State.Prompt!.Kind.Should().Be(PromptKinds.SkillCheck);
        game.Answer("pass-0").Continue().Continue();

        // Day 2: a negative score counts as 0
        game.Encounter.Node.Should().Be("the-mast-day-2");
        game.Encounter.Combatants.Select(c => c.Family).Should().BeEquivalentTo(["cave-sickle", "cave-sickle", "cave-sickle", "gevaudan"]);
        game.Do(GameCommand.ReachEndCondition("lose")).Do(GameCommand.AnswerNumber(-5)).Continue();
        game.State.Campaign.Variables["mast-grade"].GetInt32().Should().Be(18);

        // Scramble Away → The Second Night: let the man pass (+5) → Sleep Tight
        game.Continue();
        game.Answer("1").Continue().Continue();
        game.State.Campaign.Variables["mast-grade"].GetInt32().Should().Be(23);

        // Chamber 1, lost twice: Good Try the first time, then Back to School (game over)
        game.Encounter.Node.Should().Be("the-gauntlet-chamber-1");
        game.Do(GameCommand.ReachEndCondition("lose")).Do(GameCommand.AnswerNumber(0));
        game.State.Campaign.CurrentNode.Should().Be("good-try-lets-go-again");
        game.Continue();
        game.Encounter.Node.Should().Be("the-gauntlet-chamber-1");
        game.Do(GameCommand.ActivateToken("totem:blue"));
        game.Encounter.Tokens.Should().Contain(t => t.Key == "loot:blue" && !t.Removed);
        game.Do(GameCommand.ActivateToken("loot:blue"));
        game.Do(GameCommand.ReachEndCondition("win")).Do(GameCommand.AnswerNumber(4)).Continue();

        // Chamber 2: the random loot is drawn, the totems lay diagrams 1 and 3, the lever pays 10 Gold
        game.Encounter.Node.Should().Be("the-gauntlet-chamber-2");
        game.Encounter.Tokens.Should().Contain(t => t.Id == "loot-random" && t.Key != "loot:random");
        game.Do(GameCommand.ActivateToken("objective:blue"));
        game.Encounter.Tokens.Single(t => t.Id == "objective-blue").Removed.Should().BeTrue();
        game.Do(GameCommand.ActivateToken("totem:blue")).Do(GameCommand.ActivateToken("totem:green"));
        game.Encounter.PlacedDiagrams.Should().Equal("diagram-1", "diagram-3");
        game.Encounter.Tokens.Should().Contain(t => t.Key == "exit:blue" && !t.Removed);

        // The lever was pulled: the red totem spawns the Animate without the Presence check
        game.Do(GameCommand.ActivateToken("totem:red"));
        game.Encounter.Combatants.Should().Contain(c => c.Family == "animate");
        game.State.Prompt.Should().BeNull();
        game.Do(GameCommand.ReachEndCondition("win")).Do(GameCommand.AnswerNumber(20)).Continue();

        // 23 + 5 (coin) + 4 + 20 = 52: 280 Gold and 4 XP each
        game.State.Campaign.Variables["mast-grade"].GetInt32().Should().Be(52);
        game.State.Campaign.CurrentNode.Should().Be("making-the-grade");
        game.Continue();
        game.State.Campaign.Gold.Should().Be(10 + 280);
        game.State.Campaign.Party.Should().OnlyContain(a => a.Xp == 4);

        // Shop and Train (p. 21): a Story Round with no Side Quest, the Store of Mundane Items and Accessories
        game.State.Campaign.StoryRound!.Node.Should().Be("making-the-grade-shop");
        game.Answer("explore");
        game.State.Prompt!.Options.Select(o => o.Id).Should().Equal("venture:0");
        game.Answer("venture:0");
        game.State.Campaign.CurrentNode.Should().Be("path-to-citizenship");

        // The graduation, Yun's party, then the White Vaults (p. 33): a loot of 10 Gold, 1 XP each
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("a-dangerous-path");
        game.Do(GameCommand.ActivateToken("loot:blue")).Do(GameCommand.ReachEndCondition("win")).Continue();
        game.State.Campaign.Gold.Should().Be(300);
        game.State.Campaign.Party.Should().OnlyContain(a => a.Xp == 5);

        // Rumble in the Dark (p. 34): the Animate is not impressed, the party charges it (D)
        game.Encounter.Node.Should().Be("rumble-in-the-dark");
        game.Do(GameCommand.ActivateToken("objective:blue"));
        while (game.State.Prompt?.Options.Any(o => o.Id == "fail") != true)
        {
            game.Continue();
        }

        game.Answer("fail");
        SkipTexts(game);
        game.State.Prompt!.Options.Should().HaveCount(2, "play it safe (C) or charge (D)");
        game.Answer("1");
        SkipTexts(game);
        game.Do(GameCommand.ReachEndCondition("lose")).Continue();

        // Into the Gloom (p. 36), then Hogrifar, Suri, the Jeong house and the castle
        game.Encounter.Node.Should().Be("into-the-gloom");
        game.Do(GameCommand.ActivateToken("loot:blue")).Do(GameCommand.ReachEndCondition("win")).Continue();
        game.State.Campaign.Party.Should().OnlyContain(a => a.Xp == 6);
        while (game.State.Campaign.CurrentNode != "the-arsen-castle")
        {
            game.Continue();
        }

        // 6 XP earned: 40 Gold, then the Story Round of p. 47
        SkipTexts(game);
        game.Answer("2");
        while (game.State.Campaign.StoryRound is null)
        {
            game.Continue();
        }

        game.State.Campaign.Gold.Should().Be(310 + 40);
        game.State.Campaign.StoryRound!.Node.Should().Be("the-city-of-elenia");

        // Loa Problems (p. 48): the altar is reached, one Loa is defeated, then the party falls: 40 Gold anyway
        game.Answer("explore");
        game.Answer("quest:loa-problems");
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("loa-altar");
        while (game.State.Prompt is not null)
        {
            game.Answer(game.State.Prompt.Options[0].Id);
        }

        game.Do(GameCommand.ActivateToken("objective:blue"));
        SkipTexts(game);
        game.State.Campaign.Variables["loas-defeated"].GetInt32().Should().Be(0);
        game.Do(GameCommand.ReachEndCondition("lose"));
        while (game.State.Campaign.CurrentNode != "the-city-of-elenia")
        {
            game.Continue();
        }

        game.State.Campaign.Gold.Should().Be(350 + 50);
        game.Answer("explore");
        game.State.Prompt!.Options.Select(o => o.Id).Should().NotContain("quest:loa-problems");

        // Cave Sickle Extermination (p. 49): down the chasm to the Dank Grotto, then the bomb is set and time runs out
        game.Answer("quest:cave-sickle-extermination");
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("bombing-the-sickles");
        while (game.State.Prompt is not null)
        {
            game.Answer(game.State.Prompt.Options[0].Id);
        }

        game.Do(GameCommand.ReachEndCondition("alt-win")).Continue();
        game.Encounter.Node.Should().Be("dank-grotto");
        game.Do(GameCommand.ReachEndCondition("win")).Continue();
        game.Encounter.Node.Should().Be("sickles-upon-sickles");
        SkipTexts(game);
        game.Do(GameCommand.ActivateToken("objective:blue"));
        SkipTexts(game);
        game.Do(GameCommand.ReachEndCondition("time-out"));
        while (game.State.Campaign.CurrentNode != "the-city-of-elenia")
        {
            game.Continue();
        }

        game.State.Campaign.Gold.Should().Be(400 + 60);
        game.State.Campaign.Party.Should().OnlyContain(a => a.Xp == 7);
        game.Answer("explore");
        game.Answer("venture:0");

        // Back to the Vaults (p. 66): the party falls once, then wins the last two encounters
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("retracing-their-steps");
        game.Do(GameCommand.ReachEndCondition("lose")).Continue();
        game.Encounter.Node.Should().Be("an-alternate-path");
        game.Do(GameCommand.ActivateToken("objective:blue"));
        SkipTexts(game);
        game.Do(GameCommand.ReachEndCondition("win-red")).Continue();
        game.Encounter.Node.Should().Be("finding-their-way");
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Campaign.StoryRound?.Node != "rhamsted-exploration")
        {
            if (game.State.Prompt is { Kind: not PromptKinds.Continue } prompt)
            {
                game.Answer(prompt.Options[0].Id);
            }
            else
            {
                game.Continue();
            }
        }

        // Chapter 2 (p. 74-81): the scenes up to the next Story Round
        game.State.Campaign.Party.Should().OnlyContain(a => a.Xp == 8);

        // The Side Quest of p. 82: its encounter won, back to the Story Round
        game.Answer("explore");
        game.Answer("quest:maliks-mission");
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("bungled-caper");
        game.Do(GameCommand.ActivateToken("totem:red"));
        game.Encounter.Combatants.Should().Contain(c => c.Family == "earth-loa", "Fragors are on the board: A");
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Campaign.CurrentNode != "rhamsted-exploration")
        {
            game.Continue();
        }

        game.State.Campaign.Party.Should().OnlyContain(a => a.Xp == 9);
        game.Answer("explore");
        game.Answer("venture:0");

        // The Main Quest (p. 87): the party loses its encounter, then answers the decision with its second option
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.State.Campaign.RevealedHiddenCards.Should().Contain(c => c.Contains("UM5"));
        game.Do(GameCommand.ReachEndCondition("lose"));
        while (game.State.Prompt?.Options.Count != 2)
        {
            game.Continue();
        }

        game.Answer(game.State.Prompt.Options[1].Id);
        while (game.State.Campaign.CurrentNode != "rhamsted-recreation")
        {
            game.Continue();
        }

        // The second Side Quest: the party does not pay, then plays the dice game and all four stay in
        var gold = game.State.Campaign.Gold;
        game.Answer("explore");
        game.Answer("quest:a-curious-game");
        SkipTexts(game);
        game.Answer(game.State.Prompt!.Options[1].Id);
        while (game.State.Prompt?.Kind != PromptKinds.Abraxis)
        {
            game.Continue();
        }

        while (game.State.Abraxis is { } abraxis)
        {
            game.Do(GameCommand.AnswerAbraxis(abraxis.Players.Where(p => p.Points > 0).Select(_ => 0).ToList()));
        }

        game.State.Campaign.Gold.Should().Be(gold + 25, "four survivors: every tier, the second one is gold");
        while (game.State.Campaign.CurrentNode != "rhamsted-recreation")
        {
            game.Continue();
        }

        // The first Side Quest: a story ally fights beside the party, which takes the other way, then leaves empty-handed
        game.Answer("explore");
        game.Answer("quest:padrics-lost-shotgun");
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("gevaudan-ambush");
        game.Encounter.Allies.Should().ContainSingle("the ally plays with its Command card");
        game.Encounter.InitiativeTrack[^1].Should().Be(game.Encounter.Allies[0].TrackCard, "the ally starts at the back");
        game.Do(GameCommand.ActivateToken("totem:green"));
        SkipTexts(game);
        game.Do(GameCommand.ReachEndCondition("win-red"));
        while (game.State.Encounter is null || game.Encounter.Node == "gevaudan-ambush")
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("a-team-split-apart");
        game.Do(GameCommand.ReachEndCondition("win")).Continue();
        game.Encounter.Node.Should().Be("treacherous-rivulet");
        game.Do(GameCommand.ReachEndCondition("lose-empty-handed"));
        while (game.State.Campaign.CurrentNode != "rhamsted-recreation")
        {
            game.Continue();
        }

        game.State.Campaign.Variables["padric-discount"].GetBoolean().Should().BeTrue("leaving empty-handed: half price");
        game.Answer("explore");
        game.Answer("venture:0");

        // The Main Quest: one member is taken away (Unselectable), the story ally fights in their place
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Node.Should().Be("rhamsted-cliffsides");
        game.State.Campaign.Party.Single(a => a.Name == "Remi").Unselectable.Should().BeTrue();
        game.Encounter.Allies.Should().ContainSingle("the story ally plays with its Command card");
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter is null || game.Encounter.Node == "rhamsted-cliffsides")
        {
            game.Continue();
        }

        // The member escapes and can be chosen again; the party loses, then the board is kept for the boss
        game.Encounter.Node.Should().Be("more-monsters-more-problems");
        game.State.Campaign.Party.Single(a => a.Name == "Remi").Unselectable.Should().BeFalse();
        game.Do(GameCommand.ReachEndCondition("lose"));
        while (game.State.Encounter is null || game.Encounter.Node == "more-monsters-more-problems")
        {
            game.Continue();
        }

        game.State.Campaign.Variables["leg-wound"].GetBoolean().Should().BeTrue();
        game.Encounter.Combatants.Should().HaveCount(11, "the kept board and the two figures of the final fight");

        // The boss falls; the wounded member passes the check, the party hands the prisoner to the ally
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Prompt?.Kind != PromptKinds.SkillCheck)
        {
            game.Continue();
        }

        game.Answer("pass-0");
        while (game.State.Prompt?.Options.Count != 2)
        {
            game.Continue();
        }

        game.Answer("0");
        while (game.State.Campaign.StoryRound is null)
        {
            game.Continue();
        }

        game.State.Campaign.StoryRound.Node.Should().Be("dragon-arms");
        game.State.Campaign.Variables["padric-free-item"].GetBoolean().Should().BeTrue();
        game.Answer("explore");
        game.Answer("venture:0");

        // Chapter 3: the road to the next town, whatever the checks answer, up to its Story Round
        while (game.State.Campaign.StoryRound?.Node != "hyde")
        {
            if (game.State.Prompt?.Options.Count == 2)
            {
                game.Answer(game.State.Prompt.Options[0].Id);
            }
            else
            {
                game.Continue();
            }
        }

        // A Side Quest: an ally joins from the setup and a counter is set; the party wins, then defies the decision
        game.Answer("explore");
        game.Answer("quest:a-distress-call");
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Encounter.Allies.Should().ContainSingle("the ally of the setup plays with its Command card");
        game.State.Campaign.Counters.Should().ContainSingle(c => c.Id == "time");
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Prompt?.Options.Count != 2)
        {
            game.Continue();
        }

        game.Answer(game.State.Prompt.Options[1].Id);
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        // The boss fight keeps the board and the counter of the encounter before
        game.Encounter.Node.Should().StartWith("boss-fight-");
        game.State.Campaign.Counters.Should().ContainSingle(c => c.Id == "time");
        game.Encounter.Allies.Should().ContainSingle();
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Prompt?.Options.Count != 2)
        {
            game.Continue();
        }

        game.Answer(game.State.Prompt.Options[1].Id);
        while (game.State.Campaign.CurrentNode != "hyde")
        {
            game.Continue();
        }

        // Another Side Quest: a flag check picks one of two encounters; after the win, a decision marks a story flag
        game.Answer("explore");
        game.Answer("quest:patel-family-influences");
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        var flags = game.State.Campaign.Variables.Values.Count(v => v.ValueKind == System.Text.Json.JsonValueKind.True);
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Prompt?.Options.Count != 2)
        {
            game.Continue();
        }

        game.Answer(game.State.Prompt.Options[1].Id);
        while (game.State.Campaign.CurrentNode != "hyde")
        {
            game.Continue();
        }

        game.State.Campaign.Variables.Values.Count(v => v.ValueKind == System.Text.Json.JsonValueKind.True).Should().Be(flags + 1);
        // The Main Quest: a failed group Check leads through two encounters; a new member joins before the next Story Round
        game.Answer("explore");
        game.Answer("venture:0");
        while (game.State.Prompt?.Kind != PromptKinds.SkillCheck)
        {
            game.Continue();
        }

        game.Answer("fail");
        var members = game.State.Campaign.Party.Count;
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter?.Node.StartsWith("boss-fight-", StringComparison.Ordinal) != true)
        {
            game.Continue();
        }

        game.Do(GameCommand.ReachEndCondition("win"));

        while (game.State.Campaign.StoryRound?.Node != "hyde-exploration")
        {
            game.Continue();
        }

        game.State.Campaign.Party.Should().HaveCount(members + 1);
        game.Answer("explore");
        game.Answer("venture:0");

        // Four encounters in a row, the last a boss fight, then the next Story Round
        string? previous = null;
        for (var i = 0; i < 4; i++)
        {
            while (game.State.Encounter is null || game.State.Encounter.Node == previous)
            {
                game.Continue();
            }

            previous = game.State.Encounter.Node;

            game.Do(GameCommand.ReachEndCondition("win"));
        }

        while (game.State.Campaign.StoryRound?.Node != "hyde-the-aftermath")
        {
            game.Continue();
        }

        // The Main Quest: a decision, then another member joins and the chapter ends
        members = game.State.Campaign.Party.Count;
        game.Answer("explore");
        game.Answer("venture:0");
        while (game.State.Prompt?.Options.Count != 2)
        {
            game.Continue();
        }

        game.Answer(game.State.Prompt.Options[0].Id);

        // The next chapter: one encounter, then a Story Round
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        game.State.Campaign.Party.Should().HaveCount(members + 1);
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Campaign.StoryRound?.Node != "lakshmi-the-traveling-merchant")
        {
            game.Continue();
        }

        game.Answer("explore");
        game.Answer("venture:0");
        while (game.State.Encounter is null)
        {
            game.Continue();
        }

        // The party falls: one member is Injured, another is separated from it (Unselectable)
        game.State.Campaign.Party.Single(a => a.Name == "Remi").Injured.Should().BeTrue();
        game.State.Campaign.Party.Single(a => a.Name == "Nightingale").Unselectable.Should().BeTrue();
        var fall = game.State.Encounter!.Node;
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter is null || game.State.Encounter.Node == fall)
        {
            game.Continue();
        }

        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter is null || game.State.Encounter.Node != "gatekeepers-of-gehenna")
        {
            game.Continue();
        }

        // A dual encounter: the GM says how the second setup ended
        var xp = game.State.Campaign.Party.Single(a => a.Name == "Nightingale").Xp;
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter is null || game.State.Encounter.Node != "dangers-in-the-dark")
        {
            AnswerOrContinue(game);
        }

        game.State.Campaign.Party.Single(a => a.Name == "Nightingale").Xp.Should().Be(xp + 1);

        // A second dual encounter: Remi untouched in the second setup marks a flag that the next scene checks
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter is null || game.State.Encounter.Node != "can-of-wurms"
               || game.State.Prompt?.Kind == PromptKinds.Choice)
        {
            AnswerOrContinue(game);
        }

        // The Wurm retreats: the GM records the damage dealt and the Time tokens for later
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter is null || game.State.Encounter.Node != "critical-timing")
        {
            if (game.State.Prompt?.Kind == PromptKinds.Number)
            {
                game.Do(GameCommand.AnswerNumber(7));
            }
            else
            {
                AnswerOrContinue(game);
            }
        }

        // Nightingale's jail break: Ursy reaches the exit, then the party reunites for the boss fight
        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Encounter is null || game.State.Encounter.Node != "the-lich-wurm-alana")
        {
            AnswerOrContinue(game);
        }

        game.Do(GameCommand.ReachEndCondition("win"));
        while (game.State.Status == GameStatus.InProgress)
        {
            AnswerOrContinue(game);
        }

        game.State.Ending.Should().Be("@ill-repay-you-one-day");
        // Sickles Upon Sickles calls 6 more Cave Sickles than their cards allow (p. 59): only those cannot spawn
        game.Codes.Should().NotContain(["manualAction", "unknownNode", "unknownEndCondition"]);
        game.Codes.Count(c => c == "spawnImpossible").Should().Be(1);
    }

    /// <summary>Takes the first option of a choice, or reads on.</summary>
    private static void AnswerOrContinue(EngineDriver game)
    {
        if (game.State.Prompt?.Kind == PromptKinds.Choice)
        {
            game.Answer(game.State.Prompt.Options[0].Id);
        }
        else
        {
            game.Continue();
        }
    }

    /// <summary>Reads on through the texts shown to the GM, up to the next question.</summary>
    private static void SkipTexts(EngineDriver game)
    {
        while (game.State.Prompt?.Kind == PromptKinds.Continue)
        {
            game.Continue();
        }
    }
}

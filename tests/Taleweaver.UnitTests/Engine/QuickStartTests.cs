using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>A Bounty played out of a campaign (its Quick Start Rules): budget, draws, Hidden Cards, Disciplines.</summary>
public class QuickStartTests
{
    private const string Unique1 = "hb:item/unique-1";
    private const string Unique2 = "hb:item/unique-2";
    private const string Hide = "hb:item/hide";

    [Fact]
    public void Budget_CountsTheAdventurersWhoCome()
    {
        var context = Context(new QuickStart { Id = "normal", XpPerAdventurer = 8, GoldPerAdventurer = 100, Items = new StartItems { Tiers = ["mundane"] } });

        var game = Done(Done(GameEngine.Start(context, []), context, GameCommand.ChooseAdventurer("Rook")), context, GameCommand.ChooseAdventurer("Echo"));

        game.Preparation!.Gold.Should().Be(200);
        game.Preparation.Items.Select(i => i.Item).Should().Equal("hb:item/sword");
        game.Campaign.Party.Should().OnlyContain(a => a.Xp == 8);
    }

    [Fact]
    public void Draws_OneIsOnSale_TheOthersWaitToBeHandedOut_NoneTwice()
    {
        var context = Context(new QuickStart
        {
            Id = "normal",
            Draws =
            [
                new QuickDraw { Buy = true, From = [new QuickDeck { Deck = "unique", Tiers = ["mundane"] }] },
                new QuickDraw { From = [new QuickDeck { Deck = "unique", Tiers = ["mundane"] }] },
                new QuickDraw { Count = 2, From = [new QuickDeck { Deck = "monster", Families = ["wolf"] }] },
                new QuickDraw { OneOf = true, From = [new QuickDeck { Deck = "itemLoot", Tiers = ["mundane"] }] },
            ],
            Items = new StartItems { Tiers = ["mundane"] },
        });

        var game = GameEngine.Start(context, []);
        var onSale = game.Preparation!.Items.Single(i => i.Unique).Item;
        var given = game.Preparation.Drawn.Select(d => d.Item).ToList();
        given.Should().HaveCount(3, "one Monster Loot card exists, the second draw finds none");
        given.Should().Contain(Hide).And.Contain((string?)null).And.NotContain(onSale);

        game = Done(Done(game, context, GameCommand.ChooseAdventurer("Rook")), context, GameCommand.SetOut());

        game.Campaign.Unassigned.Select(o => o.Item).Should().BeEquivalentTo(given);
        game.Campaign.Unassigned.Single(o => o.Item is null).Tiers.Should().Equal("mundane");
        game.Campaign.StoreUniques.Should().BeEmpty("the Unique nobody bought goes back with the others");
    }

    [Fact]
    public void SettingOut_RevealsTheCards_AndTheNamedAdventurerLearns()
    {
        var context = Context(new QuickStart
        {
            Id = "normal",
            RevealHiddenCards = [new HiddenCardReveal("UM4", "small")],
            Learns = [new QuickLearning("hb:adventurer/rook", ["hb:discipline/story"])],
        });

        var game = Done(Done(GameEngine.Start(context, []), context, GameCommand.ChooseAdventurer("Rook")), context, GameCommand.ChooseAdventurer("Echo"));
        game = Done(game, context, GameCommand.SetOut());

        game.Campaign.RevealedHiddenCards.Should().Equal("small:UM4");
        game.Campaign.Party.Single(a => a.Name == "Rook").Disciplines.Should().ContainSingle(d => d.Id == "hb:discipline/story" && d.Xp == 0);
        game.Campaign.Party.Single(a => a.Name == "Echo").Disciplines.Should().BeEmpty();
    }

    [ContentFact]
    public async Task EveryPresetOfTheBounties_DrawsAllItsCards_AndSetsOut()
    {
        var token = TestContext.Current.CancellationToken;
        var store = RepositoryContent.CreateStore();
        var catalog = await RepositoryContent.CatalogAsync();
        foreach (var id in new[] { "be1:scenario/the-cave-sickle-queen", "be2:scenario/the-pit-boss", "fon:scenario/fury-of-nature" })
        {
            var scenario = (await store.GetScenarioAsync(id, token))!;
            scenario.QuickStart.Should().HaveCount(2);
            foreach (var preset in scenario.QuickStart!)
            {
                var context = new GameContext(scenario, catalog, new SeededRandomSource(3)) { Options = new GameOptions { QuickStart = preset.Id } };
                var game = GameEngine.Start(context, []);
                game.Preparation!.Drawn.Should().HaveCount(preset.Draws.Where(d => !d.Buy).Sum(d => d.Count), $"{id} {preset.Id}");
                game.Preparation.Items.Count(i => i.Unique).Should().Be(1);

                foreach (var name in new[] { "Nightingale", "Rook", "Remi", "Zeke" })
                {
                    game = Done(game, context, GameCommand.ChooseAdventurer(name));
                }

                game.Preparation!.Gold.Should().Be(4 * preset.GoldPerAdventurer);
                game = Done(game, context, GameCommand.SetOut());
                game.Campaign.CurrentNode.Should().Be(scenario.Start);
            }
        }
    }

    private static GameState Done(GameState state, GameContext context, GameCommand command)
    {
        var result = GameEngine.Apply(state, command, context);
        result.IsSuccess.Should().BeTrue(result.Error?.ToString());
        return result.Value;
    }

    private static GameContext Context(QuickStart preset)
    {
        var catalog = new Catalog([new Pack
        {
            Manifest = new PackManifest { Id = "hb", Name = En("hb") },
            Adventurers = [new Adventurer { Id = "hb:adventurer/rook", Name = En("Rook") }, new Adventurer { Id = "hb:adventurer/echo", Name = En("Echo") }],
            Combatants = [new Combatant { Id = "hb:combatant/wolf", Name = En("Wolf"), Family = "wolf", Kind = "intelligent", MonsterLoot = [Hide] }],
            Items =
            [
                new Item { Id = "hb:item/sword", Name = En("Sword"), Type = "weapon", Tier = "mundane", Cost = 30 },
                new Item { Id = Unique1, Name = En("One"), Type = "weapon", Tier = "mundane", Cost = 50, Unique = true },
                new Item { Id = Unique2, Name = En("Two"), Type = "weapon", Tier = "mundane", Cost = 50, Unique = true },
                new Item { Id = Hide, Name = En("Hide"), Type = "relic", Tier = "monster" },
            ],
            Disciplines = [new Discipline { Id = "hb:discipline/story", Name = En("Story"), Tree = "story", Story = true }],
        }]);
        var scenario = new Scenario
        {
            Id = "hb:scenario/bounty",
            Title = En("Bounty"),
            Packs = ["hb"],
            QuickStart = [preset],
            Start = "town",
            Nodes = [new Node { Id = "town", Type = "scene", Next = "@end" }],
        };
        return new GameContext(scenario, catalog, new SeededRandomSource(7)) { Options = new GameOptions { QuickStart = preset.Id } };
    }

    private static Dictionary<string, string> En(string text) => new() { ["en"] = text };
}

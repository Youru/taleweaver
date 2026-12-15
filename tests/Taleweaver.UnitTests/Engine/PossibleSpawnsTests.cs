using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Engine;

/// <summary>Possible Spawns, Alternate and Variation cards (rulebook ch. 9, p. 79-82) on a small homebrew pack.</summary>
public class PossibleSpawnsTests
{
    private const string Lair = "hb:scenario/lair";

    [Fact]
    public void Setup_NeverConsidersPossibleSpawns()
    {
        var game = Game(setupBrutes: 3, attempted: true);

        game.Encounter.Combatants.Select(c => (c.Instance, c.Card)).Should().Equal(
            ("brute-1", "hb:combatant/brute-1-2"), ("brute-2", "hb:combatant/brute-1-2"), ("brute-3", "hb:combatant/brute-3-4"));
        game.Codes.Should().NotContain("possibleSpawn");
    }

    [Fact]
    public void Setup_NumbersOfTheDiagram_GivesEachFigureItsNumberAndCard()
    {
        var game = Game(setupBrutes: 3, attempted: false, numbers: [3, 1, 2]);

        game.Encounter.Combatants.Select(c => (c.Instance, c.Number, c.Card)).Should().Equal(
            ("brute-3", 3, "hb:combatant/brute-3-4"), ("brute-1", 1, "hb:combatant/brute-1-2"), ("brute-2", 2, "hb:combatant/brute-1-2"));
    }

    [Fact]
    public void Setup_NumberAlreadyTaken_FallsBackToTheLowestFree()
    {
        var game = Game(setupBrutes: 2, attempted: false, numbers: [1, 1]);

        game.Encounter.Combatants.Select(c => c.Number).Should().Equal(1, 2);
    }

    [Fact]
    public void Spawn_CardInUseWithAFreeNumber_CompletesItsGroupWithoutDrawing()
    {
        var game = Game(setupBrutes: 1, attempted: true);

        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Combatant("brute-2").Card.Should().Be("hb:combatant/brute-1-2");
        game.Codes.Should().NotContain("possibleSpawn");
    }

    [Fact]
    public void Spawn_NewCardRequiredAndBaseGroupsInUse_DrawsTheAlternate()
    {
        var game = Game(setupBrutes: 4, attempted: true);

        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Combatant("ogre-1").Card.Should().Be("hb:combatant/ogre");
        game.Encounter.InitiativeTrack.Should().Contain("hb:initiative/ogre");
        game.State.Log.Should().Contain(l => l.Code == "possibleSpawn" && l.Args!["card"] == "hb:combatant/ogre");
    }

    [Fact]
    public void Spawn_PrerequisiteNotMet_LeavesTheAlternateOut()
    {
        var game = Game(setupBrutes: 4, attempted: false);

        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Encounter.Combatants.Should().HaveCount(4);
        game.Codes.Should().Contain("spawnImpossible");
    }

    [Fact]
    public void Spawn_VariationDrawn_CompletesItsGroupWithTheBaseInitiativeCard()
    {
        var game = Enumerable.Range(0, 40)
            .Select(seed => Game(setupBrutes: 0, attempted: true, totemSpawns: 2, seed: seed).Do(GameCommand.ActivateToken("totem:red")))
            .First(g => g.Encounter.Combatants[0].Card == "hb:combatant/brute-rager-1-2");

        game.Encounter.Combatants.Select(c => (c.Instance, c.Number, c.Card)).Should().Equal(
            ("brute-rager-1", 1, "hb:combatant/brute-rager-1-2"), ("brute-rager-2", 2, "hb:combatant/brute-rager-1-2"));
        game.Combatant("brute-rager-1").InitiativeCards.Should().Equal("hb:initiative/brute-1-2");
    }

    [Fact]
    public void Spawn_AlternateWithOneFigure_DrawsAgainForTheNextFigure()
    {
        var game = Enumerable.Range(0, 40)
            .Select(seed => Game(setupBrutes: 0, attempted: true, totemSpawns: 2, seed: seed).Do(GameCommand.ActivateToken("totem:red")))
            .First(g => g.Encounter.Combatants[0].Card == "hb:combatant/ogre");

        game.Encounter.Combatants[1].Card.Should().BeOneOf("hb:combatant/brute-1-2", "hb:combatant/brute-rager-1-2");
        game.Encounter.Combatants[1].Number.Should().Be(1);
    }

    [Fact]
    public void Spawn_EveryPossibleSpawnDrawnOverManySeeds_DrawsEachCandidate()
    {
        var cards = Enumerable.Range(0, 40).Select(seed =>
        {
            var game = Game(setupBrutes: 0, attempted: true, seed: seed);
            game.Do(GameCommand.ActivateToken("totem:red"));
            return game.Encounter.Combatants[0].Card;
        }).ToHashSet();

        cards.Should().BeEquivalentTo(["hb:combatant/brute-1-2", "hb:combatant/brute-rager-1-2", "hb:combatant/ogre"]);
    }

    [Fact]
    public void Spawn_AlternateWithOneCardPerLootLevel_DrawsOnlyTheEncountersOne()
    {
        var cards = Enumerable.Range(0, 40).Select(seed =>
        {
            var game = Game(setupBrutes: 0, attempted: true, seed: seed);
            game.Do(GameCommand.ActivateToken("totem:red"));
            return game.Encounter.Combatants[0].Card;
        }).ToHashSet();

        cards.Should().Contain("hb:combatant/ogre").And.NotContain("hb:combatant/ogre-uncommon");
    }

    [Fact]
    public void Spawn_VariationOfAPackTheScenarioDoesNotUse_IsNeverDrawn()
    {
        var cards = Enumerable.Range(0, 40).Select(seed =>
        {
            var game = Game(setupBrutes: 0, attempted: true, seed: seed, withExpansion: true);
            game.Do(GameCommand.ActivateToken("totem:red"));
            return game.Encounter.Combatants[0].Card;
        }).ToHashSet();

        cards.Should().BeEquivalentTo(["hb:combatant/brute-1-2", "hb:combatant/brute-rager-1-2", "hb:combatant/ogre"]);
    }

    [Fact]
    public void Spawn_VariationOfADeclaredPack_IsAmongTheDraws()
    {
        var cards = Enumerable.Range(0, 60).Select(seed =>
        {
            var game = Game(setupBrutes: 0, attempted: true, seed: seed, withExpansion: true, packs: ["hb", "xp"]);
            game.Do(GameCommand.ActivateToken("totem:red"));
            return game.Encounter.Combatants[0].Card;
        }).ToHashSet();

        cards.Should().Contain("xp:combatant/brute-glowing-1-2");
    }

    [Fact]
    public void DefeatVariation_MonsterLoot_ComesFromTheBaseCombatant()
    {
        var game = Game(setupBrutes: 4, attempted: true, lootDeck: [new LootCard("monster", null, 1)]);
        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Do(GameCommand.Defeat("ogre-1"));

        game.State.Campaign.Items.Should().Equal("hb:item/brute-tooth");
    }

    [Fact]
    public void Finish_Scenario_IsRecordedAsAttempted()
    {
        var game = Game(setupBrutes: 1, attempted: false);

        game.Do(GameCommand.ReachEndCondition("lose-all")).Continue();

        game.State.Campaign.AttemptedScenarios.Should().Equal(Lair);
    }

    [Fact]
    public void Spawn_LargerAlternate_CoversTheSquareMeantAndNoOtherFigure()
    {
        // The square meant is in the corner left of a Brute: only the squares above it are free
        var game = Game(setupBrutes: 4, attempted: true, ogreBase: "2x2", at: new Cell(2, 5), first: new Cell(3, 5));

        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Combatant("ogre-1").Position.Should().Be(new Cell(1, 4));
        game.Codes.Should().Contain("spawnFitted");
    }

    [Fact]
    public void Spawn_LargerAlternateWithoutRoomOnTheSquareMeant_TakesTheNearestFreeOnes()
    {
        var game = Game(setupBrutes: 4, attempted: true, ogreBase: "2x2", at: new Cell(0, 0), first: new Cell(0, 0));

        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Combatant("ogre-1").Position.Should().BeOneOf(new Cell(1, 0), new Cell(0, 1), new Cell(1, 1));
    }

    [Fact]
    public void Spawn_LargerAlternateWithoutASquare_TellsTheGmTheRule()
    {
        var game = Game(setupBrutes: 4, attempted: true, ogreBase: "2x2");

        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Combatant("ogre-1").Position.Should().BeNull();
        game.Codes.Should().Contain("spawnFitManual");
    }

    [Fact]
    public void Spawn_AlternateOfTheSameSize_StaysOnTheSquareMeant()
    {
        var game = Game(setupBrutes: 4, attempted: true, at: new Cell(2, 5));

        game.Do(GameCommand.ActivateToken("totem:red"));

        game.Combatant("ogre-1").Position.Should().Be(new Cell(2, 5));
        game.Codes.Should().NotContain("spawnFitted");
    }

    private static EngineDriver Game(int setupBrutes, bool attempted, int totemSpawns = 1, int seed = 7, LootCard[]? lootDeck = null, int?[]? numbers = null,
        bool withExpansion = false, string[]? packs = null, string? ogreBase = null, Cell? at = null, Cell? first = null)
    {
        var expansion = new Pack
        {
            Manifest = new PackManifest { Id = "xp", Name = En("Expansion"), DependsOn = ["hb"] },
            Combatants =
            [
                Card("brute-glowing-1-2", "brute-glowing", "1-2", []) with
                {
                    Id = "xp:combatant/brute-glowing-1-2",
                    SpawnRule = new SpawnRule { BaseFamily = "brute", VariationOf = "brute-1-2" },
                },
            ],
        };
        var catalog = new Catalog(
        [
            new Pack
            {
                Manifest = new PackManifest { Id = "hb", Name = En("Homebrew") },
                Combatants =
                [
                    Card("brute-1-2", "brute", "1-2", ["hb:initiative/brute-1-2"]) with { MonsterLoot = ["hb:item/brute-tooth"] },
                    Card("brute-3-4", "brute", "3-4", ["hb:initiative/brute-3-4"]) with { MonsterLoot = ["hb:item/brute-tooth"] },
                    Card("brute-rager-1-2", "brute-rager", "1-2", []) with
                    {
                        SpawnRule = new SpawnRule { BaseFamily = "brute", VariationOf = "brute-1-2", Requires = [new SpawnPrerequisite { Attempted = Lair }] },
                    },
                    Card("ogre", "ogre", "1", ["hb:initiative/ogre"]) with
                    {
                        BaseSize = ogreBase,
                        SpawnRule = new SpawnRule { BaseFamily = "brute", Requires = [new SpawnPrerequisite { Attempted = Lair }, new SpawnPrerequisite { OncePerEncounter = true }] },
                    },
                    // Like the Cave Sickle Queen's Special Note (BE1): one Extra Large card per Loot LVL.
                    Card("ogre-uncommon", "ogre", "1", ["hb:initiative/ogre"]) with
                    {
                        LootLevel = "uncommon",
                        SpawnRule = new SpawnRule { BaseFamily = "brute", Requires = [new SpawnPrerequisite { Attempted = Lair }, new SpawnPrerequisite { OncePerEncounter = true }] },
                    },
                ],
                Items = [new Item { Id = "hb:item/brute-tooth", Name = En("Brute Tooth"), Type = "relic", Tier = "monster", MonsterOf = "brute" }],
                Rules = new PackRules { LootDecks = [new LootDeck { LootLevel = "common", Cards = lootDeck ?? [new LootCard("gold", 5, 10)] }] },
            },
            .. withExpansion ? [expansion] : Array.Empty<Pack>(),
        ]);
        var scenario = new Scenario
        {
            Id = Lair,
            Packs = packs ?? ["hb"],
            Title = En("Lair"),
            Start = "fight",
            Nodes =
            [
                new Node
                {
                    Id = "fight",
                    Type = Node.EncounterType,
                    LootLevel = "common",
                    Map = new BoardMap { Tiles = [new MapTile("hb:tile/1a", 0, 0, null)] },
                    Setup = new Setup { Combatants = Enumerable.Range(0, setupBrutes).Select(i => new CombatantPlacement { Family = "brute", Number = numbers?[i], At = i == 0 ? first : null }).ToList() },
                    Tokens = new Dictionary<string, TokenRule> { ["totem:red"] = new() { Events = ["totem"] } },
                    Events =
                    [
                        new ScenarioEvent
                        {
                            Id = "totem",
                            Trigger = new EventTrigger { On = "tokenActivated", Token = ["totem:red"] },
                            Actions = [new ScenarioAction { Do = "spawn", Family = "brute", Count = totemSpawns, At = at is null ? null : System.Text.Json.JsonSerializer.SerializeToElement(new { x = at.Value.X, y = at.Value.Y }) }],
                        },
                    ],
                    EndConditions = [new EndCondition { Id = "lose-all", Kind = "lose", Next = "@end" }],
                },
            ],
        };
        var context = new GameContext(scenario, catalog, new SeededRandomSource(seed));
        var driver = new EngineDriver(scenario, catalog, context);
        if (attempted)
        {
            driver.State.Campaign.AttemptedScenarios.Add(Lair);
        }

        return driver;
    }

    private static Combatant Card(string name, string family, string activation, string[] initiative) => new()
    {
        Id = $"hb:combatant/{name}",
        Family = family,
        Kind = "intelligent",
        LootLevel = "common",
        Activation = activation,
        Name = En(family),
        Stats = new CombatantStats { Health = new StatValue(10) },
        InitiativeCards = initiative,
        AiSteps = [],
    };

    private static Dictionary<string, string> En(string text) => new() { ["en"] = text };
}

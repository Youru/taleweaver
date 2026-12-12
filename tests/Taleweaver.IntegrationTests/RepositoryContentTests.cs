using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Storage;

namespace Taleweaver.IntegrationTests;

/// <summary>The API on the real content: the official scenario must validate as with tools/check_scenario.py.</summary>
public class RepositoryContentTests(RepositoryFactory factory) : IClassFixture<RepositoryFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [ContentFact]
    public async Task ValidateScenario_BlightOfRhamsted_NoErrorAndOneKnownWarning()
    {
        var scenario = await _client.GetFromJsonAsync<Scenario>("/api/scenarios/um1/blight-of-rhamsted", JsonDefaults.Options, TestContext.Current.CancellationToken);

        var response = await _client.PostAsJsonAsync("/api/scenarios/validate", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);

        var report = await response.Content.ReadFromJsonAsync<ScenarioReport>(JsonDefaults.Options, TestContext.Current.CancellationToken);
        report!.Errors.Should().BeEmpty();
        report.Warnings.Select(w => w.Code).Should().BeEquivalentTo(
            ["Scenarios.BeyondCards", "Scenarios.BeyondCards", "Scenarios.TokenNeverPlaced", "Scenarios.JumpNeeded"]);
        report.Cards.Should().HaveCount(9);
    }

    [ContentFact]
    public async Task ValidateScenario_ThePitBoss_NoErrorAndTheNavigatedBoardApart()
    {
        var scenario = await _client.GetFromJsonAsync<Scenario>("/api/scenarios/be2/the-pit-boss", JsonDefaults.Options, TestContext.Current.CancellationToken);

        var response = await _client.PostAsJsonAsync("/api/scenarios/validate", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);

        var report = await response.Content.ReadFromJsonAsync<ScenarioReport>(JsonDefaults.Options, TestContext.Current.CancellationToken);
        report!.Errors.Should().BeEmpty();
        // The Chapel: Diagram 13 replaces the board (NAVIGATE) and lays UM28 and UM30 again; Rapid Falls: Planks bridge the gap
        report.Warnings.Should().NotContain(w => w.Where != null && w.Where.StartsWith("the-chapel/") && w.Code == "Scenarios.TerrainOverlap");
    }

    [ContentFact]
    public async Task ValidateScenario_Act1Pilot_NoError()
    {
        var scenario = await _client.GetFromJsonAsync<Scenario>("/api/scenarios/um1/act1", JsonDefaults.Options, TestContext.Current.CancellationToken);

        var response = await _client.PostAsJsonAsync("/api/scenarios/validate", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);

        var report = await response.Content.ReadFromJsonAsync<ScenarioReport>(JsonDefaults.Options, TestContext.Current.CancellationToken);
        report!.Errors.Should().BeEmpty();
        // As in the book: The MAST: Day 1 is blocked (the party pushes the rock into the pits), the Red Exit of Bombing the
        // Sickles and two vault encounters lie past pits, some families outnumber their cards, bosses are hidden cards,
        // the mod's tiles clash, a cave is set up apart from the board (diagram 11), a satchel hangs over a pit, a boss keeps
        // the Loot of the board before and stands walled in. Where a boss hides is left unnamed. Only the cards of the
        // scenario's packs count: without be1, Cave Sickles stop at 6.
        // An encounter that sets up a hidden card is a boss too, whatever its id
        var bosses = report.Warnings.Where(w => w.Code == "Scenarios.HiddenCard").Select(w => w.Where ?? "").ToHashSet();
        report.Warnings.Select(w => (w.Code, w.Where?.StartsWith("boss-fight-") == true || (w.Where is { } at && bosses.Contains(at)) ? "(boss)" : w.Where)).Should().Equal(
            ("Scenarios.BeyondCards", "the-mast-day-1"),
            ("Scenarios.JumpNeeded", "the-mast-day-1/map"),
            ("Scenarios.BeyondCards", "bombing-the-sickles"),
            ("Scenarios.ThemesApart", "bombing-the-sickles"),
            ("Scenarios.JumpNeeded", "bombing-the-sickles/map"),
            ("Scenarios.BeyondCards", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.JumpNeeded", "retracing-their-steps/map"),
            ("Scenarios.BeyondCards", "an-alternate-path"),
            ("Scenarios.JumpNeeded", "an-alternate-path/map"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.BeyondCards", "bungled-caper"),
            ("Scenarios.ThemesApart", "bungled-caper"),
            ("Scenarios.TilesApart", "bungled-caper"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.BeyondCards", "gevaudan-ambush"),
            ("Scenarios.ThemesApart", "gevaudan-ambush"),
            ("Scenarios.BeyondCards", "a-team-split-apart"),
            ("Scenarios.BeyondCards", "treacherous-rivulet"),
            ("Scenarios.BeyondCards", "treacherous-rivulet"),
            ("Scenarios.ThemesApart", "treacherous-rivulet"),
            ("Scenarios.ColoursApart", "treacherous-rivulet"),
            ("Scenarios.ColoursApart", "treacherous-rivulet"),
            ("Scenarios.BeyondCards", "sticking-to-the-road"),
            ("Scenarios.ThemesApart", "sticking-to-the-road"),
            ("Scenarios.ColoursApart", "sticking-to-the-road"),
            ("Scenarios.JumpNeeded", "sticking-to-the-road/map"),
            ("Scenarios.BeyondCards", "rhamsted-cliffsides"),
            ("Scenarios.ThemesApart", "rhamsted-cliffsides"),
            ("Scenarios.BeyondCards", "more-monsters-more-problems"),
            ("Scenarios.ThemesApart", "more-monsters-more-problems"),
            ("Scenarios.ThemesApart", "(boss)"),
            ("Scenarios.TokenNeverPlaced", "(boss)"),
            ("Scenarios.TokenNeverPlaced", "(boss)"),
            ("Scenarios.TokenNeverPlaced", "(boss)"),
            ("Scenarios.TokenNeverPlaced", "(boss)"),
            ("Scenarios.JumpNeeded", "(boss)"),
            ("Scenarios.BeyondCards", "a-collection-of-corpses"),
            ("Scenarios.BeyondCards", "the-corpse-pond"),
            ("Scenarios.BeyondCards", "the-hidden-tunnel"),
            ("Scenarios.BeyondCards", "the-hidden-tunnel"),
            ("Scenarios.TokenNeverPlaced", "the-hidden-tunnel"),
            ("Scenarios.TokenNeverPlaced", "the-hidden-tunnel"),
            ("Scenarios.TokenNeverPlaced", "the-hidden-tunnel"),
            ("Scenarios.TokenNeverPlaced", "the-hidden-tunnel"),
            ("Scenarios.NoWayThrough", "the-hidden-tunnel/map"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.BeyondCards", "the-mines-of-hyde"),
            ("Scenarios.BeyondCards", "the-mines-of-hyde"),
            ("Scenarios.ThemesApart", "the-mines-of-hyde"),
            ("Scenarios.NoWayThrough", "the-mines-of-hyde/map"),
            ("Scenarios.BeyondCards", "monsters-monsters-everywhere"),
            ("Scenarios.ThemesApart", "monsters-monsters-everywhere"),
            ("Scenarios.BeyondCards", "through-the-rubble"),
            ("Scenarios.BeyondCards", "through-the-rubble"),
            ("Scenarios.BeyondCards", "through-the-rubble"),
            ("Scenarios.ThemesApart", "through-the-rubble"),
            ("Scenarios.JumpNeeded", "through-the-rubble/map"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.ThemesApart", "miner-rescue"),
            ("Scenarios.NoWayThrough", "miner-rescue/map"),
            ("Scenarios.BeyondCards", "sunken-streets-of-gehenna"),
            ("Scenarios.BeyondCards", "chasm-games"),
            ("Scenarios.BeyondCards", "chasm-games"),
            ("Scenarios.ThemesApart", "chasm-games"),
            ("Scenarios.TilesApart", "chasm-games"),
            ("Scenarios.BeyondCards", "traps-on-traps"),
            ("Scenarios.ThemesApart", "traps-on-traps"),
            ("Scenarios.ColoursApart", "traps-on-traps"),
            ("Scenarios.BeyondCards", "gatekeepers-of-gehenna"),
            ("Scenarios.ThemesApart", "gatekeepers-of-gehenna"),
            ("Scenarios.TilesApart", "gatekeepers-of-gehenna"),
            ("Scenarios.ColoursApart", "dangers-in-the-dark"),
            ("Scenarios.TilesApart", "dangers-in-the-dark"),
            ("Scenarios.JumpNeeded", "dangers-in-the-dark/map"),
            ("Scenarios.ColoursApart", "can-of-wurms"),
            ("Scenarios.ColoursApart", "can-of-wurms"),
            ("Scenarios.AmbiguousDefeat", "critical-timing"),
            ("Scenarios.ThemesApart", "critical-timing"),
            ("Scenarios.NoWayThrough", "critical-timing/map"),
            ("Scenarios.AmbiguousDefeat", "nymphs-in-peril"),
            ("Scenarios.ThemesApart", "nymphs-in-peril"),
            ("Scenarios.NoWayThrough", "nymphs-in-peril/map"),
            ("Scenarios.ThemesApart", "the-lich-wurm-alana"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.BeyondCards", "dense-foliage"),
            ("Scenarios.BeyondCards", "dense-foliage"),
            ("Scenarios.ThemesApart", "dense-foliage"),
            ("Scenarios.ColoursApart", "dense-foliage"),
            ("Scenarios.TilesApart", "dense-foliage"),
            ("Scenarios.BeyondCards", "night-fighting"),
            ("Scenarios.ThemesApart", "night-fighting"),
            ("Scenarios.ColoursApart", "night-fighting"),
            ("Scenarios.BeyondCards", "fresh-meat"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.BeyondCards", "escorting-a-coffin"),
            ("Scenarios.BeyondCards", "trapped-souls"),
            ("Scenarios.BeyondCards", "trapped-souls"),
            ("Scenarios.ColoursApart", "trapped-souls"),
            ("Scenarios.ColoursApart", "trapped-souls"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.BeyondCards", "(boss)"),
            ("Scenarios.HiddenCard", "(boss)"),
            ("Scenarios.ThemesApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"),
            ("Scenarios.ColoursApart", "(boss)"));
    }

    /// <summary>reference/act1/item-cards/symbols.json, through tools/build_items.py: the weapons' band reaches the duel.</summary>
    [ContentFact]
    public async Task Weapons_CarryTheirSymbolAbilities()
    {
        var items = await _client.GetFromJsonAsync<List<Item>>("/api/catalog/items", JsonDefaults.Options, TestContext.Current.CancellationToken);

        var weapons = items!.Where(i => i.Type == "weapon" && i.Id.StartsWith("um1:", StringComparison.Ordinal)).ToList();
        weapons.Count(w => w.SymbolAbilities is { Count: > 0 }).Should().BeGreaterThan(100);
        weapons.Count(w => w.BackSide?.SymbolAbilities is { Count: > 0 }).Should().BeGreaterThan(15);
    }

    /// <summary>tools/build_hidden_cards.py: every code points at a card of the catalogue, or at a picture that exists.</summary>
    [ContentFact]
    public async Task EveryHiddenCardCode_PointsAtACardOrAPicture()
    {
        var catalog = await factory.Services.GetRequiredService<CatalogProvider>().GetAsync(TestContext.Current.CancellationToken);
        var root = new DirectoryInfo(ContentRoot.Path!);

        var known = catalog.Packs.SelectMany(p => p.Combatants.Select(c => c.Id).Concat(p.Items.Select(i => i.Id)).Concat(p.Disciplines.Select(d => d.Id))
            .Concat(p.InitiativeCards.Select(c => c.Id)).Concat(p.Adventurers.Select(a => a.Id))).ToHashSet();

        var values = catalog.Packs.SelectMany(p => p.Manifest.HiddenCards.Values).SelectMany(v => v).ToList();

        values.Should().HaveCountGreaterThan(200);
        values.Where(v => !known.Contains(v) && !(v.StartsWith("assets/", StringComparison.Ordinal) && File.Exists(Path.Combine(root.FullName, v)))).Should().BeEmpty();
    }

    [ContentFact]
    public async Task GetAdventurers_FromAPhone_LeavesOutThoseStillToUnlock()
    {
        var token = TestContext.Current.CancellationToken;
        var started = await _client.PostAsJsonAsync("/api/games", new StartGame.Request("um1:scenario/act1", []), JsonDefaults.Options, token);
        var game = await started.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, token);
        (await _client.PostAsync($"/api/games/{game!.Id}/room", null, token)).EnsureSuccessStatusCode();
        var phone = factory.CreateClient();
        phone.DefaultRequestHeaders.Add("X-Forwarded-For", "192.168.1.20");

        var seen = await phone.GetFromJsonAsync<List<Adventurer>>("/api/catalog/adventurers", JsonDefaults.Options, token);

        // The four of the core box, and Nyx (Hungry Tide); Marisele stays hidden
        seen!.Should().HaveCount(5).And.OnlyContain(a => !a.Hidden);
        // The GM sees them all, those still to unlock included (their number grows with the packs)
        var all = await _client.GetFromJsonAsync<List<Adventurer>>("/api/catalog/adventurers", JsonDefaults.Options, token);
        all.Should().Contain(a => a.Hidden).And.HaveCount(seen.Count + all!.Count(a => a.Hidden));
        all.Select(a => a.Id).Should().Contain(seen.Select(a => a.Id));
        (await phone.GetAsync("/api/catalog/allies", token)).StatusCode.Should().Be(System.Net.HttpStatusCode.Forbidden);
    }

    [ContentFact]
    public async Task ListScenarios_RepositoryFiles_NoneSkipped()
    {
        // A scenario file the API cannot read is skipped with a mere log line: the Python checker does not see it
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "scenarios")))
        {
            root = Path.GetDirectoryName(root)!;
        }

        // A campaign folder (campaign.json and its chapters) is one scenario
        var scenariosRoot = Path.Combine(root, "scenarios");
        var campaigns = Directory.EnumerateFiles(scenariosRoot, "campaign.json", SearchOption.AllDirectories).Select(Path.GetDirectoryName).ToList();
        var files = Directory.EnumerateFiles(scenariosRoot, "*.json", SearchOption.AllDirectories)
            .Count(f => !campaigns.Any(c => f.StartsWith(c + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))) + campaigns.Count;

        var scenarios = await _client.GetFromJsonAsync<List<ScenarioSummary>>("/api/scenarios", JsonDefaults.Options, TestContext.Current.CancellationToken);

        scenarios.Should().HaveCount(files, "each file of scenarios/ must deserialize (see the API log for the one skipped)");
        // The placeholders of what is not encoded yet are marked, so that nothing launches or offers them
        // (counted from the files, as the placeholders get encoded one by one)
        var placeholders = Directory.EnumerateFiles(scenariosRoot, "*.json", SearchOption.AllDirectories)
            .Count(f => File.ReadAllText(f).Contains("\"status\": \"wip\"", StringComparison.Ordinal));
        scenarios!.Count(s => s.Status == "wip").Should().Be(placeholders);
    }

    [ContentFact]
    public async Task GetBoardPieces_WithBe1_GivesTokensTheirPicturesVariantsAndFiguresTheirPortrait()
    {
        var pieces = await _client.GetFromJsonAsync<Taleweaver.Api.Features.Packs.GetBoardPieces.Response>("/api/catalog/board", JsonDefaults.Options, TestContext.Current.CancellationToken);

        pieces!.Tokens["be1:token/terrain/bug-creep"].Image.Should().Be("assets/expansions/be1/tokens/bug-creep-1x1-plain.jpg");
        pieces.Tokens["be1:token/terrain/bug-creep"].Variants.Should().HaveCount(2);
        pieces.Tokens["um1:token/terrain/dangerous"].Variants.Should().Contain("assets/expansions/be1/tokens/dangerous-1x1-hole.jpg");
        pieces.Figures["cave-sickle-warrior"].Portrait.Should().Be("assets/expansions/be1/portraits/cave-sickle-warrior.png");
        pieces.Figures["fragor"].Portrait.Should().Be("assets/templates/encounter/map/basic-monsters/fragor.png");
    }

    [ContentFact]
    public async Task ValidateScenario_CaveSickleQueen_NoError()
    {
        var token = TestContext.Current.CancellationToken;
        var scenario = await _client.GetFromJsonAsync<Scenario>("/api/scenarios/be1/the-cave-sickle-queen", JsonDefaults.Options, token);

        var response = await _client.PostAsJsonAsync("/api/scenarios/validate", scenario, JsonDefaults.Options, token);

        var report = await response.Content.ReadFromJsonAsync<ScenarioReport>(JsonDefaults.Options, token);
        report!.Errors.Should().BeEmpty();
    }

    [ContentFact]
    public async Task StartGame_BlightOfRhamsted_EntersTheFirstEncounterAfterTheIntro()
    {
        var token = TestContext.Current.CancellationToken;
        var start = await _client.PostAsJsonAsync("/api/games", new StartGame.Request("um1:scenario/blight-of-rhamsted", ["Nightingale", "Rook"]), JsonDefaults.Options, token);
        var game = (await start.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, token))!;

        var response = await _client.PostAsJsonAsync($"/api/games/{game.Id}/answer", new AnswerQuestion.Request("continue", null), JsonDefaults.Options, token);

        var state = (await response.Content.ReadFromJsonAsync<GameView>(JsonDefaults.Options, token))!.State;
        state.Encounter!.Node.Should().Be("search-for-the-lair");
        state.Encounter.Combatants.Should().HaveCount(6);
    }

    [ContentFact]
    public async Task GetDice_CorePackOfSixFaces_ThePitBossNamedWithoutFaces()
    {
        var dice = await _client.GetFromJsonAsync<Dictionary<string, Die>>("/api/catalog/dice", JsonDefaults.Options, TestContext.Current.CancellationToken);
        string[] core = ["purple", "white", "orange", "teal", "red", "green", "grey", "blue", "black"];

        dice!.Keys.Should().BeEquivalentTo([.. core, "fire", "sky", "brown", "pale-yellow"]);
        core.Should().AllSatisfy(d => dice[d].Faces.Should().HaveCount(6));
        dice["fire"].Faces.Should().BeEmpty("neither the booklet nor the cards give the faces of the new dice");
        dice["blue"].Faces.Average(f => f.Value).Should().Be(7.5);
    }

    [ContentFact]
    public async Task Catalog_RealPacks_HaveTheHealthIconsOfDisciplinesAndUpgrades()
    {
        var provider = factory.Services.GetRequiredService<CatalogProvider>();

        var catalog = await provider.GetAsync(TestContext.Current.CancellationToken);

        catalog.FindDiscipline("um1:discipline/nirvana-s-mark")!.Health.Should().Be(2);
        catalog.FindDiscipline("um1:discipline/physically-perfected")!.HealthPerHighestLevel.Should().Be("martial");
        catalog.FindUpgrade("um1:item-upgrade/sentient")!.Health.Should().Be(2);
    }

    [ContentFact]
    public async Task Catalog_RealPacks_TheCorrectedCardsOfThePitBossReplaceThoseOfAct1()
    {
        var provider = factory.Services.GetRequiredService<CatalogProvider>();

        var catalog = await provider.GetAsync(TestContext.Current.CancellationToken);

        var corrected = catalog.Packs.Single(p => p.Manifest.Id == "be2").Manifest.Overrides;
        corrected.Should().Contain(["um1:item/morbid-leather", "um1:adventurer/zeke"]);
        catalog.FindItem("um1:item/morbid-leather")!.Image.Should().Contain("v1.2-items");
        catalog.FindAdventurer("zeke")!.Image.Should().Contain("v1.2-adventurers");
    }

    [ContentFact]
    public async Task GetEffects_RealPacks_ListsTheRulebookElevenThePitBossSedateAndHungryTideBleedAndBurn()
    {
        var effects = await _client.GetFromJsonAsync<List<RuleEntry>>("/api/catalog/effects", JsonDefaults.Options, TestContext.Current.CancellationToken);

        effects!.Select(e => e.Id).Should().BeEquivalentTo(
            "condemn", "darkness", "disease", "paralyze", "poison", "wilt", "barrier", "courage", "haste", "tether", "nemesis", "sedate", "bleed", "burn");
        effects!.Single(e => e.Id == "poison").Condition.Should().Be("status");
        effects!.Single(e => e.Id == "sedate").Condition.Should().Be("passive");
    }
}

using System.Net;
using System.Net.Http.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Storage;

namespace Taleweaver.IntegrationTests;

public class ScenariosEndpointsTests(HomebrewFactory factory) : IClassFixture<HomebrewFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task ListScenarios_HomebrewContent_ReturnsTheScenario()
    {
        var scenarios = await _client.GetFromJsonAsync<List<ScenarioSummary>>("/api/scenarios", JsonDefaults.Options, TestContext.Current.CancellationToken);

        scenarios.Should().Contain(s => s.Id == "hb:scenario/meadow-ambush");
    }

    [Fact]
    public async Task ListScenarios_UnreadableFileInTheWorkshop_ListsTheOthers()
    {
        // A setup "at" given as a zone name: not a square, the file cannot be read
        var broken = Path.Combine(factory.HomebrewPath, "broken.json");
        await File.WriteAllTextAsync(broken,
            """{ "id": "homebrew:scenario/broken", "title": { "fr": "Cassé" }, "start": "x", "nodes": [ { "id": "x", "type": "encounter", "setup": { "combatants": [ { "family": "brute", "at": "spawn-a" } ] } } ] }""",
            TestContext.Current.CancellationToken);
        try
        {
            var scenarios = await _client.GetFromJsonAsync<List<ScenarioSummary>>("/api/scenarios", JsonDefaults.Options, TestContext.Current.CancellationToken);

            scenarios.Should().Contain(s => s.Id == "hb:scenario/meadow-ambush").And.NotContain(s => s.Id == "homebrew:scenario/broken");
        }
        finally
        {
            File.Delete(broken);
        }
    }

    [Fact]
    public async Task SaveScenario_NewHomebrewScenario_IsListedAsEditableThenDeleted()
    {
        var scenario = (await FixtureScenarioAsync()) with
        {
            Id = "homebrew:scenario/my-bounty",
            Title = new Dictionary<string, string> { ["fr"] = "Ma prime" },
            Editor = System.Text.Json.JsonDocument.Parse("{\"positions\":{\"intro\":{\"x\":0,\"y\":0}}}").RootElement,
        };

        var saved = await _client.PutAsJsonAsync("/api/scenarios/homebrew/my-bounty", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);

        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        (await saved.Content.ReadFromJsonAsync<ScenarioReport>(JsonDefaults.Options, TestContext.Current.CancellationToken))!.IsValid.Should().BeTrue();
        var list = await _client.GetFromJsonAsync<List<ScenarioSummary>>("/api/scenarios", JsonDefaults.Options, TestContext.Current.CancellationToken);
        list.Should().ContainSingle(s => s.Id == "homebrew:scenario/my-bounty").Which.Editable.Should().BeTrue();
        list.Should().ContainSingle(s => s.Id == "hb:scenario/meadow-ambush").Which.Editable.Should().BeFalse();
        var read = await _client.GetFromJsonAsync<Scenario>("/api/scenarios/homebrew/my-bounty", JsonDefaults.Options, TestContext.Current.CancellationToken);
        read!.Editor!.Value.GetProperty("positions").GetProperty("intro").GetProperty("x").GetInt32().Should().Be(0);

        var deleted = await _client.DeleteAsync("/api/scenarios/homebrew/my-bounty", TestContext.Current.CancellationToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _client.GetAsync("/api/scenarios/homebrew/my-bounty", TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SaveScenario_IdOfAnotherScenario_ReturnsBadRequest()
    {
        var scenario = await FixtureScenarioAsync();

        var response = await _client.PutAsJsonAsync("/api/scenarios/homebrew/meadow-ambush", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SaveScenario_OfficialScenarioWithoutTheSetting_ReturnsForbidden()
    {
        var scenario = await FixtureScenarioAsync();

        var response = await _client.PutAsJsonAsync("/api/scenarios/hb/meadow-ambush", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeleteScenario_OfficialScenario_IsNotFoundAmongHomebrew()
    {
        var response = await _client.DeleteAsync("/api/scenarios/homebrew/meadow-ambush", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _client.GetAsync("/api/scenarios/hb/meadow-ambush", TestContext.Current.CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetScenario_KnownId_ReturnsNodes()
    {
        var scenario = await _client.GetFromJsonAsync<Scenario>("/api/scenarios/hb/meadow-ambush", JsonDefaults.Options, TestContext.Current.CancellationToken);

        scenario!.Nodes.Select(n => n.Id).Should().Equal("intro", "ambush");
    }

    [Fact]
    public async Task GetScenario_UnknownId_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/scenarios/hb/missing", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ValidateScenario_ValidScenario_ReturnsReportWithChosenCard()
    {
        var report = await ValidateAsync(await FixtureScenarioAsync());

        report.IsValid.Should().BeTrue();
        report.Cards.Should().ContainSingle().Which.CombatantId.Should().Be("hb:combatant/brute-mundane");
    }

    [Fact]
    public async Task ValidateScenario_BrokenReference_ReturnsErrorInReport()
    {
        var scenario = await FixtureScenarioAsync();
        var broken = scenario with { Nodes = [scenario.Nodes[0] with { Next = "nowhere" }, scenario.Nodes[1]] };

        var report = await ValidateAsync(broken);

        report.Errors.Should().ContainSingle().Which.Code.Should().Be("Scenarios.UnknownNext");
    }

    [Fact]
    public async Task ValidateScenario_ScenarioWithoutNodes_ReturnsValidationProblem()
    {
        var scenario = await FixtureScenarioAsync() with { Nodes = [] };

        var response = await _client.PostAsJsonAsync("/api/scenarios/validate", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<Scenario> FixtureScenarioAsync() =>
        (await _client.GetFromJsonAsync<Scenario>("/api/scenarios/hb/meadow-ambush", JsonDefaults.Options, TestContext.Current.CancellationToken))!;

    private async Task<ScenarioReport> ValidateAsync(Scenario scenario)
    {
        var response = await _client.PostAsJsonAsync("/api/scenarios/validate", scenario, JsonDefaults.Options, TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<ScenarioReport>(JsonDefaults.Options, TestContext.Current.CancellationToken))!;
    }
}

/// <summary>With EditOfficialScenarios, an official scenario is saved in place (on a copy of the fixtures).</summary>
public class CorrectOfficialScenarioTests(CorrectingFactory factory) : IClassFixture<CorrectingFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task SaveScenario_OfficialScenarioWithTheSetting_WritesItsFileInPlace()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var listed = await _client.GetFromJsonAsync<List<ScenarioSummary>>("/api/scenarios", JsonDefaults.Options, cancellationToken);
        listed.Should().Contain(s => s.Id == "hb:scenario/meadow-ambush" && s.Correctable && !s.Editable);
        var scenario = (await _client.GetFromJsonAsync<Scenario>("/api/scenarios/hb/meadow-ambush", JsonDefaults.Options, cancellationToken))!;

        var response = await _client.PutAsJsonAsync(
            "/api/scenarios/hb/meadow-ambush",
            scenario with { Title = new Dictionary<string, string> { ["fr"] = "Embuscade corrigée" } },
            JsonDefaults.Options,
            cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var file = Directory.EnumerateFiles(Path.Combine(factory.RootPath, "scenarios"), "meadow-ambush.json", SearchOption.AllDirectories).Single();
        (await File.ReadAllTextAsync(file, cancellationToken)).Should().Contain("Embuscade corrigée");
        // Corrected, never deleted: only the workshop's own scenarios have a DELETE
        (await _client.DeleteAsync("/api/scenarios/hb/meadow-ambush", cancellationToken)).IsSuccessStatusCode.Should().BeFalse();
        File.Exists(file).Should().BeTrue();
    }

    [Fact]
    public async Task SaveScenario_UnknownOfficialScenario_IsNotCreated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scenario = (await _client.GetFromJsonAsync<Scenario>("/api/scenarios/hb/meadow-ambush", JsonDefaults.Options, cancellationToken))!;

        var response = await _client.PutAsJsonAsync("/api/scenarios/hb/new-one", scenario with { Id = "hb:scenario/new-one" }, JsonDefaults.Options, cancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}

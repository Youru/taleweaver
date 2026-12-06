using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Companies;

namespace Taleweaver.UnitTests.Content;

/// <summary>crawl-spec K5: the generated crawl, on the demo's modules (taleweaver/demo/crawl-modules).</summary>
public class ContractGeneratorTests
{
    private static string DemoRoot
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                var demo = Path.Combine(dir.FullName, "demo");
                if (File.Exists(Path.Combine(demo, "packs", "demo", "pack.json")))
                {
                    return demo;
                }
            }

            throw new InvalidOperationException("taleweaver/demo not found.");
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<(ContractGenerator Generator, Catalog Catalog, IReadOnlyList<CrawlModule> Modules)> LoadAsync()
    {
        var store = RepositoryContent.CreateStore(DemoRoot);
        var catalog = new Catalog(PackSelection.Choose(await store.GetPacksAsync(Token), []).Enabled);
        var generator = new ContractGenerator(() => [DemoRoot]);
        var (_, modules) = await generator.ReadAsync(Token);
        return (generator, catalog, modules);
    }

    [Fact]
    public async Task AHundredSeeds_GiveAHundredValidContracts_EveryKeyBeforeItsLock()
    {
        var (generator, catalog, modules) = await LoadAsync();
        var lengths = new HashSet<int>();

        for (var seed = 0; seed < 100; seed++)
        {
            var scenario = await generator.GenerateAsync(2, seed, Token);

            scenario.Should().NotBeNull($"seed {seed}");
            var report = ScenarioChecker.Check(scenario!, catalog);
            report.Errors.Should().BeEmpty($"seed {seed}: {string.Join("; ", report.Errors.Select(e => e.Message))}");
            scenario!.Id.Should().Be(ContractGenerator.IdOf(2, seed));
            scenario.Kind.Should().Be("crawl");

            // In the order played: a key is given before the module that needs it, no family twice
            var played = scenario.Nodes.Where(n => n.IsEncounter)
                .Select(n => modules.Single(m => n.Name is { } name && m.Name!["en"] == name["en"]))
                .ToList();
            var keys = new HashSet<string>();
            foreach (var module in played)
            {
                module.Needs.Should().BeSubsetOf(keys, $"seed {seed}");
                keys.UnionWith(module.Gives);
            }

            played.SelectMany(m => m.Families).Should().OnlyHaveUniqueItems();
            played[^1].Roles.Should().Contain("climax");
            lengths.Add(scenario.Nodes.Count(n => n.IsEncounter));

            var conclusion = scenario.Nodes.Single(n => n.Id == "conclusion");
            conclusion.Next.Should().Be("@victory");
            conclusion.Mechanics.Should().ContainSingle(a => a.Do == "gainGold");
            scenario.Title["en"].Should().NotContain("{").And.NotContain("}");
        }

        lengths.Should().BeEquivalentTo([2, 3], "short and longer templates are both drawn");
    }

    [Fact]
    public async Task TheSameSeed_GivesTheSameContract()
    {
        var (generator, _, _) = await LoadAsync();

        var once = System.Text.Json.JsonSerializer.Serialize(await generator.GenerateAsync(2, 4242, Token), Taleweaver.Api.Common.JsonDefaults.Options);
        var again = System.Text.Json.JsonSerializer.Serialize(await generator.GenerateAsync(2, 4242, Token), Taleweaver.Api.Common.JsonDefaults.Options);

        again.Should().Be(once);
    }

    [Fact]
    public async Task ARankWithoutBudget_GivesNothing()
    {
        var (generator, _, _) = await LoadAsync();

        (await generator.GenerateAsync(5, 1, Token)).Should().BeNull();
        ContractGenerator.TryParse(ContractGenerator.IdOf(3, 77), out var rank, out var seed).Should().BeTrue();
        (rank, seed).Should().Be((3, 77));
    }

    [ContentTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task TheModulesOfTheRepository_GiveValidContracts_AtRanks1To4(int rank)
    {
        var catalog = await RepositoryContent.CatalogAsync();
        var generator = new ContractGenerator(() => [RepositoryContent.Root]);

        for (var seed = 0; seed < 100; seed++)
        {
            var scenario = await generator.GenerateAsync(rank, seed, Token);

            scenario.Should().NotBeNull($"seed {seed}");
            var report = ScenarioChecker.Check(scenario!, catalog);
            report.Errors.Should().BeEmpty($"seed {seed}: {string.Join("; ", report.Errors.Select(e => e.Message))}");
        }
    }
}

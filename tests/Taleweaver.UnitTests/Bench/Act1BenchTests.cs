using System.Text;
using System.Text.Json;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Bench;

/// <summary>
/// The Act 1 test bench, engine level (docs/design/act1-testbench-spec.md): the games of the plan, a report for each
/// and a summary in docs/testbench/ (outside the public submodule). Runs only with BENCH=1, never in the CI.
/// </summary>
public class Act1BenchTests
{
    [ContentFact]
    [Trait("Category", "Bench")]
    public async Task Act1_Bench()
    {
        if (Environment.GetEnvironmentVariable("BENCH") != "1")
        {
            return;
        }

        var store = RepositoryContent.CreateStore();
        var scenario = await store.GetScenarioAsync("um1:scenario/act1", CancellationToken.None) ?? throw new InvalidOperationException("Act 1 not found.");
        var catalog = await RepositoryContent.CatalogAsync();
        var bounties = new Dictionary<string, Scenario>();
        foreach (var summary in (await store.ListScenariosAsync(CancellationToken.None)).Where(s => s.Kind == "bounty" && s.Status != "wip"))
        {
            if (await store.GetScenarioAsync(summary.Id, CancellationToken.None) is { } bounty)
            {
                bounties[bounty.Id] = bounty;
            }
        }

        var only = Environment.GetEnvironmentVariable("BENCH_PERSONA");
        var plans = BenchPlan.Act1().Where(p => only is null || p.Persona.Id == only).ToList();
        var folder = Path.Combine(RepositoryContent.Root, "docs", "testbench");
        Directory.CreateDirectory(Path.Combine(folder, "runs"));
        var runs = new List<BenchRunner>();
        var uncovered = scenario.Nodes.Select(n => n.Id).ToHashSet();
        foreach (var plan in plans)
        {
            var context = new GameContext(scenario, catalog, new SeededRandomSource(plan.Seed)) { Bounties = bounties, Options = plan.Persona.Options };
            var run = new BenchRunner(context, plan) { Uncovered = uncovered };
            run.Play();
            uncovered.ExceptWith(run.Visits.Keys);
            runs.Add(run);
            var name = $"{plan.Number:00}-{plan.Persona.Id}";
            await File.WriteAllTextAsync(Path.Combine(folder, "runs", name + ".md"), BenchReport.Report(run, scenario, null));
            await File.WriteAllTextAsync(Path.Combine(folder, "runs", name + ".commands.json"),
                JsonSerializer.Serialize(run.History, JsonDefaults.FileOptions));
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "summary.md"), BenchReport.Summary(runs, scenario, "moteur"));
    }
}

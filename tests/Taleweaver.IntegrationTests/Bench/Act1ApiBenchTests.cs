using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Taleweaver.Api.Content;
using Taleweaver.Api.Storage;
using Taleweaver.UnitTests.Bench;

namespace Taleweaver.IntegrationTests.Bench;

/// <summary>
/// The Act 1 bench at the API level, with the room open (act1-testbench-spec §3.1, §5.7): the games of the plan that
/// have several players or a seat behaviour of their own. Runs only with BENCH=1; reports in docs/testbench/api/.
/// </summary>
public class Act1ApiBenchTests
{
    private static readonly int[] Games = [1, 3, 4, 6, 8, 9, 11, 14, 15, 19];

    [ContentFact]
    [Trait("Category", "Bench")]
    public async Task Act1_ApiBench()
    {
        if (Environment.GetEnvironmentVariable("BENCH") != "1")
        {
            return;
        }

        var factory = new RepositoryFactory();
        var content = factory.Services.GetRequiredService<IContentStore>();
        var scenario = (await content.GetScenarioAsync("um1:scenario/act1", CancellationToken.None))!;
        var bounties = new Dictionary<string, Scenario>();
        foreach (var summary in (await content.ListScenariosAsync(CancellationToken.None)).Where(s => s.Kind == "bounty" && s.Status != "wip"))
        {
            if (await content.GetScenarioAsync(summary.Id, CancellationToken.None) is { } bounty)
            {
                bounties[bounty.Id] = bounty;
            }
        }

        var only = Environment.GetEnvironmentVariable("BENCH_GAME");
        var plans = BenchPlan.Act1().Where(p => Games.Contains(p.Number) && (only is null || p.Number.ToString() == only)).ToList();
        var folder = Path.Combine(ContentRoot.Path!, "docs", "testbench", "api");
        Directory.CreateDirectory(folder);

        // A game takes about an hour, nearly all of it on the disk: several tables at once on the same server
        var played = new System.Collections.Concurrent.ConcurrentBag<ApiBenchRunner>();
        await Parallel.ForEachAsync(plans, new ParallelOptions { MaxDegreeOfParallelism = 5 }, async (plan, _) =>
        {
            var run = await ApiBenchRunner.CreateAsync(factory, plan, bounties);
            await Task.Factory.StartNew(run.Play, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            played.Add(run);
            await File.WriteAllTextAsync(Path.Combine(folder, $"{plan.Number:00}-{plan.Persona.Id}.md"), BenchReport.Report(run, scenario, Players(run)), CancellationToken.None);
        });

        var runs = played.OrderBy(r => r.Plan.Number).ToList();

        var all = new StringBuilder();
        all.AppendLine("## Côté joueurs");
        all.AppendLine();
        all.AppendLine("| Partie | Sièges | Vues lues | Fuites | Écarts | Demandes | Issues des demandes |");
        all.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var r in runs)
        {
            all.AppendLine($"| {r.Plan.Number:00} | {r.Seats.Count} | {r.Seats.Sum(s => s.Views)} | {r.Seats.Sum(s => s.Leaks)} | {r.Seats.Sum(s => s.Gaps)} | {r.Seats.Sum(s => s.Requests.Values.Sum())} | {string.Join(" ; ", r.RequestOutcomes.OrderByDescending(o => o.Value).Select(o => $"{o.Key} {o.Value}"))} |");
        }

        all.AppendLine();
        await File.WriteAllTextAsync(Path.Combine(folder, "summary.md"), BenchReport.Summary(runs, scenario, "api", all.ToString()));
    }

    private static string Players(ApiBenchRunner run)
    {
        var b = new StringBuilder();
        b.AppendLine("## Côté joueurs");
        b.AppendLine();
        foreach (var seat in run.Seats)
        {
            b.AppendLine($"- **{seat.Name}** ({string.Join(", ", seat.Adventurers)}) : {seat.Views} vues lues, {seat.Leaks} fuite(s), {seat.Gaps} écart(s), {seat.Reconnections} reconnexion(s) ; demandes : {(seat.Requests.Count == 0 ? "aucune" : string.Join(" ; ", seat.Requests.Select(r => $"{r.Key} {r.Value}")))}");
        }

        b.AppendLine();
        b.AppendLine($"Issues des demandes vues par le MJ : {(run.RequestOutcomes.Count == 0 ? "aucune" : string.Join(" ; ", run.RequestOutcomes.Select(o => $"{o.Key} {o.Value}")))}.");
        b.AppendLine();
        b.AppendLine("Non couvert ici : le temps réel (SignalR : la vue est relue par HTTP), l'écran de table et les images servies (`PhoneCards`).");
        return b.ToString();
    }
}

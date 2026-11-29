using System.Text;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;

namespace Taleweaver.UnitTests.Bench;

/// <summary>The reports of the bench (spec §8): one per game, and the summary.</summary>
public static class BenchReport
{
    private static readonly string[] Marks = ["🔴", "🟠", "🟡", "⚪"];

    public static string Mark(Severity severity) => Marks[(int)severity];

    private static string Page(Scenario scenario, string node) =>
        scenario.Nodes.FirstOrDefault(n => n.Id == node)?.Page is { } page ? $"{node} (p. {page})" : node;

    public static string Report(BenchRunner run, Scenario scenario, string? players)
    {
        var plan = run.Plan;
        var p = plan.Persona;
        var s = run.State;
        var b = new StringBuilder();
        b.AppendLine($"# Partie {plan.Number:00} : {p.Id} {p.Name}");
        b.AppendLine();
        b.AppendLine($"- Visée : {plan.Aim}");
        b.AppendLine($"- Graine : {plan.Seed} ; options : {Options(p.Options)} ; joueurs : {p.Players} ; aventuriers : {string.Join(", ", p.Party)}");
        b.AppendLine($"- Fin : **{run.End}** ; commandes : {run.History.Count} ; étapes distinctes : {run.Visits.Count} ; rencontres : {run.Encounters.Count} ({run.Encounters.Count(e => e.Outcome == "gagnée")} gagnées, {run.Encounters.Count(e => e.Outcome == "perdue")} perdues) ; reprises : {run.Restarts}");
        b.AppendLine($"- Bilan : or {s.Campaign.Gold} ; XP {string.Join(", ", s.Campaign.Party.Select(m => $"{m.Name} {m.Xp}"))} ; Disciplines {s.Campaign.Party.Sum(m => m.Disciplines.Count)} (oubliées {run.Forgotten.Values.Sum()}) ; objets {s.Campaign.Party.Sum(m => m.Equipped.Count + m.Pack.Count) + s.Campaign.Stash.Count} ; variables {s.Campaign.Variables.Count} ; succès {s.Campaign.Achievements.Count}");
        b.AppendLine();
        b.AppendLine("## Anomalies");
        b.AppendLine();
        if (run.Anomalies.Count == 0)
        {
            b.AppendLine("Aucune.");
        }

        foreach (var a in run.Anomalies.OrderBy(a => a.Severity))
        {
            b.AppendLine($"- {Marks[(int)a.Severity]} [{a.Oracle}] {Page(scenario, a.Node)}, commande {a.Command} : {a.Detail}");
        }

        b.AppendLine();
        b.AppendLine("## Triches (actions laissées au MJ : features manquantes)");
        b.AppendLine();
        b.AppendLine(run.Cheats.Count == 0 ? "Aucune." : string.Join(Environment.NewLine, run.Cheats.OrderByDescending(c => c.Value).Select(c => $"- {c.Key} : {c.Value}")));
        b.AppendLine();
        b.AppendLine("## Refus du moteur (commandes tentées par le bot)");
        b.AppendLine();
        b.AppendLine(run.Refusals.Count == 0 ? "Aucun." : string.Join(Environment.NewLine, run.Refusals.OrderByDescending(c => c.Value).Select(c => $"- {c.Key} : {c.Value}")));
        b.AppendLine();
        b.AppendLine("## Décisions");
        b.AppendLine();
        b.AppendLine(string.Join(" ; ", run.Decisions.OrderByDescending(d => d.Value).Select(d => $"{d.Key} {d.Value}")));
        b.AppendLine();
        b.AppendLine("## Rencontres");
        b.AppendLine();
        foreach (var e in run.Encounters)
        {
            b.AppendLine($"- {Page(scenario, e.Node)} : {e.Outcome} ({e.Turns} tours)");
        }

        b.AppendLine();
        b.AppendLine("## Parcours");
        b.AppendLine();
        b.AppendLine(string.Join(" → ", run.Path));
        b.AppendLine();
        b.AppendLine(players ?? "Côté joueurs : non couvert à ce niveau (la room vit dans l'API).");
        return b.ToString();
    }

    private static string Options(GameOptions? o) => o is null ? "aucune" : string.Join(", ", new[]
    {
        o.NoPlayerElimination ? "NoPlayerElimination" : null,
        o.TougherMobs ? "TougherMobs" : null,
        o.UrgencyLimit is { } u ? $"Urgence {u}" : null,
    }.OfType<string>());

    public static string Summary(IReadOnlyList<BenchRunner> runs, Scenario scenario, string level, string? players = null)
    {
        var b = new StringBuilder();
        b.AppendLine($"# Banc de test de l'Acte 1 : résumé ({DateTime.Now:yyyy-MM-dd})");
        b.AppendLine();
        b.AppendLine(level == "moteur"
            ? "Niveau **moteur** (spec §3.1) : combats à issue décidée par le profil, sans room ni téléphones. Rapports par partie dans `runs/`."
            : "Niveau **API + room** (spec §3.1) : le MJ joue par le serveur, un bot par siège rejoint la room depuis une adresse de téléphone. Rapports par partie dans `api/`.");
        b.AppendLine();
        b.AppendLine("| Partie | Profil | Fin | Commandes | Rencontres (G/P) | Reprises | 🔴 | 🟠 | 🟡 | ⚪ |");
        b.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var r in runs)
        {
            var c = Enumerable.Range(0, 4).Select(i => r.Anomalies.Count(a => (int)a.Severity == i)).ToArray();
            b.AppendLine($"| {r.Plan.Number:00} | {r.Plan.Persona.Id} {r.Plan.Persona.Name} | {r.End} | {r.History.Count} | {r.Encounters.Count(e => e.Outcome == "gagnée")}/{r.Encounters.Count(e => e.Outcome == "perdue")} | {r.Restarts} | {c[0]} | {c[1]} | {c[2]} | {c[3]} |");
        }

        b.AppendLine();
        b.AppendLine("## Anomalies dédoublonnées");
        b.AppendLine();
        var grouped = runs.SelectMany(r => r.Anomalies.Select(a => (r, a)))
            .GroupBy(x => (x.a.Severity, x.a.Oracle, x.a.Node, x.a.Detail))
            .OrderBy(g => g.Key.Severity).ThenByDescending(g => g.Count());
        foreach (var g in grouped)
        {
            b.AppendLine($"- {Marks[(int)g.Key.Severity]} [{g.Key.Oracle}] {Page(scenario, g.Key.Node)} : {g.Key.Detail} (parties {string.Join(", ", g.Select(x => x.r.Plan.Number).Distinct())})");
        }

        b.AppendLine();
        b.AppendLine("## Triches cumulées");
        b.AppendLine();
        foreach (var c in runs.SelectMany(r => r.Cheats).GroupBy(c => c.Key).OrderByDescending(g => g.Sum(x => x.Value)))
        {
            b.AppendLine($"- {c.Key} : {c.Sum(x => x.Value)}");
        }

        b.AppendLine();
        if (players is not null)
        {
            b.AppendLine(players);
        }

        b.AppendLine("## Couverture");
        b.AppendLine();
        var visited = runs.SelectMany(r => r.Visits.Keys).ToHashSet();
        var never = scenario.Nodes.Where(n => !visited.Contains(n.Id)).ToList();
        b.AppendLine($"- Étapes visitées : {scenario.Nodes.Count - never.Count} sur {scenario.Nodes.Count}.");
        b.AppendLine($"- Rencontres jouées : {scenario.Nodes.Count(n => n.IsEncounter && visited.Contains(n.Id))} sur {scenario.Nodes.Count(n => n.IsEncounter)}.");
        var ends = scenario.Nodes.SelectMany(n => n.EndConditions.Select(e => (n, e))).ToList();
        b.AppendLine($"- Fins atteintes : {runs.Count(r => r.End == "@end")} victoires, {runs.Count(r => r.End == "@game-over")} fins de partie, {runs.Count(r => r.End is "impasse" or "limite")} impasses.");
        b.AppendLine();
        b.AppendLine("Étapes jamais visitées (identifiants) :");
        b.AppendLine();
        b.AppendLine(string.Join(", ", never.Select(n => n.Page is { } p ? $"{n.Id} (p. {p})" : n.Id)));
        return b.ToString();
    }
}

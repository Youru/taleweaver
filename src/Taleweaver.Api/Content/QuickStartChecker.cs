namespace Taleweaver.Api.Content;

/// <summary>The "quickStart" presets: budgets that stand, decks that hold cards.</summary>
internal static class QuickStartChecker
{
    public static List<ScenarioIssue> Check(IReadOnlyList<QuickStart>? presets, Catalog catalog)
    {
        var errors = new List<ScenarioIssue>();
        foreach (var twice in (presets ?? []).GroupBy(p => p.Id).Where(g => g.Count() > 1))
        {
            errors.Add(new ScenarioIssue("Scenarios.DuplicateQuickStart", "quickStart", $"preset '{twice.Key}' is declared {twice.Count()} times"));
        }

        foreach (var preset in presets ?? [])
        {
            void Error(string code, string message) => errors.Add(new ScenarioIssue($"Scenarios.{code}", $"quickStart.{preset.Id}", message));

            if (preset.XpPerAdventurer < 0 || preset.GoldPerAdventurer < 0)
            {
                Error("QuickStartBudget", "xpPerAdventurer and goldPerAdventurer cannot be negative");
            }

            foreach (var tier in preset.Items?.Tiers.Where(t => !LootLevels.IsKnown(t)) ?? [])
            {
                Error("UnknownTier", $"items: unknown tier '{tier}'");
            }

            foreach (var draw in preset.Draws)
            {
                if (draw.Count < 1 || draw.From.Count == 0)
                {
                    Error("QuickStartDraw", "a draw needs a count of 1 or more and a deck");
                }

                if (draw.Buy && draw.From.Any(d => d.Deck != "unique"))
                {
                    Error("QuickStartDraw", "only a Unique Item is put on sale");
                }

                foreach (var deck in draw.From)
                {
                    if (!QuickDeck.Known.Contains(deck.Deck))
                    {
                        Error("QuickStartDraw", $"unknown deck '{deck.Deck}'");
                    }

                    foreach (var family in (deck.Families ?? []).Where(f => catalog.Combatants.All(c => c.Family != f || c.MonsterLoot.Count == 0)))
                    {
                        Error("QuickStartDraw", $"family '{family}' has no Monster Loot");
                    }
                }
            }

            foreach (var id in preset.Learns.SelectMany(l => l.Disciplines).Where(id => catalog.FindDiscipline(id) is null))
            {
                Error("QuickStartLearns", $"'{id}' is not in the catalogue");
            }
        }

        return errors;
    }
}

using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Features.Rooms;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Companies;

/// <summary>
/// Back at the Vanguard's office (crawl-spec §3 bis): when a company's contract ends, its gains go back to the company,
/// or, on a Game Over, the company stays as it entered. Told by the runner after each saved change; also asked when the
/// company is read, in case a change was missed.
/// </summary>
public sealed class CompanySettler(CompanyStore companies, IContentStore content, ContractCatalog contracts, RoomService rooms, TimeProvider time) : IGameObserver
{
    public const string Victory = "@victory";

    public const string Defeat = "@defeat";

    public async Task GameChangedAsync(Game game, CancellationToken cancellationToken)
    {
        if (game.State.Status != GameStatus.Finished || game.Options?.Company?.Id is not { } id)
        {
            return;
        }

        await companies.OneAtATimeAsync(id, async () =>
        {
            if (await companies.GetAsync(id, cancellationToken) is { } company && company.CurrentGame == game.Id)
            {
                await companies.SaveAsync(await SettleAsync(company, game, cancellationToken), cancellationToken);
                // A new visit, a new board: the votes start again
                await rooms.ClearVotesAsync(id, cancellationToken);
            }

            return true;
        }, cancellationToken);
    }

    /// <summary>The company after its contract: a pure change, apart from reading the contract's title.</summary>
    public async Task<Company> SettleAsync(Company company, Game game, CancellationToken cancellationToken)
    {
        var scenario = await content.GetScenarioAsync(game.Scenario, cancellationToken);
        var before = game.Options?.Company?.Party;
        var after = game.State.Campaign;
        var outcome = game.State.Ending switch
        {
            Defeat => ChronicleOutcomes.GameOver,
            Session.Abandoned => ChronicleOutcomes.Abandoned,
            Victory => ChronicleOutcomes.Success,
            // A Bounty ends on "@currentStoryRound": won or lost by its last encounter, a loss is a Game Over in Crawl Mode
            _ => game.State.Log.LastOrDefault(l => l.Code == "encounterEnd")?.Args?.GetValueOrDefault("kind") switch
            {
                "win" => ChronicleOutcomes.Success,
                "lose" => ChronicleOutcomes.GameOver,
                _ => ChronicleOutcomes.Ended,
            },
        };
        var rank = game.Options?.Company?.Rank ?? company.Rank;
        var gainedItems = after.Items.ToList();
        foreach (var held in before?.Items ?? [])
        {
            gainedItems.Remove(held);
        }

        // The Vanguard's deadline and the affix (C2, C6): what becomes of the conclusion's bonus of a contract won
        var launch = game.Options?.Company;
        var bonus = outcome == ChronicleOutcomes.Success && launch is not null ? ContractTerms.Settle(game.State, launch) : null;
        if (bonus is not null && (bonus.GoldChange != 0 || bonus.ItemTier is not null))
        {
            after = Paid(after, bonus);
        }

        var xpBefore = before?.Party.Sum(a => a.Xp) ?? (scenario?.Party?.StartingXp ?? 0) * after.Party.Count;
        var entry = new ChronicleEntry
        {
            Game = game.Id,
            Scenario = game.Scenario,
            Title = scenario?.Title,
            Rank = rank,
            Outcome = outcome,
            Ending = game.State.Ending,
            At = time.GetUtcNow(),
            GoldGained = outcome == ChronicleOutcomes.GameOver ? 0 : after.Gold - (before?.Gold ?? scenario?.Party?.StartingGold ?? 0),
            XpGained = outcome == ChronicleOutcomes.GameOver ? 0 : after.Party.Sum(a => a.Xp) - xpBefore,
            ItemsGained = outcome == ChronicleOutcomes.GameOver ? [] : gainedItems.Where(i => i.Contains(':')).ToList(),
            Encounters = after.VisitedNodes.Distinct()
                .Select(id => scenario?.Nodes.FirstOrDefault(n => n.Id == id))
                .Where(n => n is { IsEncounter: true })
                .Select(n => n!.Name ?? n.Title ?? new Dictionary<string, string> { ["en"] = n.Id })
                .ToList(),
            Fallen = after.Party.Where(a => a.Defeated).Select(a => a.Name).ToList(),
            Rounds = launch?.RoundLimit is null ? null : ContractTerms.RoundsPlayed(game.State),
            RoundLimit = launch?.RoundLimit,
            Affix = launch?.Affix,
            Bonus = bonus?.Outcome,
            BonusGold = bonus?.Bonus ?? 0,
        };

        var next = company with
        {
            CurrentGame = null,
            CurrentScenario = null,
            UpdatedAt = time.GetUtcNow(),
            Chronicle = [.. company.Chronicle, entry],
            // A new visit to the office: a new board
            Board = new ContractBoard { Seed = Random.Shared.Next() },
        };
        if (outcome == ChronicleOutcomes.GameOver)
        {
            // Everything gained in the contract is lost (rulebook p. 9): the party as it entered
            return company.Rule == CompanyRules.Epic ? next with { Status = CompanyStatuses.Finished } : next;
        }

        next = next with
        {
            Party = CompanyContract.Keep(after),
            UnlockedAdventurers = [.. company.UnlockedAdventurers.Union(after.UnlockedAdventurers)],
        };
        if (outcome == ChronicleOutcomes.Success && company.Rule is CompanyRules.Ordered or CompanyRules.Epic)
        {
            return await NextRankAsync(next, rank, cancellationToken);
        }

        return next;
    }

    /// <summary>
    /// The party once the bonus is settled: Gold withheld or added, and paid in kind, an item of the Rank's Loot Level
    /// in the Party Stash, for the table to draw (like an item of Item Loot).
    /// </summary>
    private static CampaignState Paid(CampaignState party, BonusSettlement bonus)
    {
        // A copy: the game's own state is not touched
        var copy = System.Text.Json.JsonSerializer.Deserialize<CampaignState>(
            System.Text.Json.JsonSerializer.Serialize(party, Common.JsonDefaults.Options), Common.JsonDefaults.Options)!;
        copy.Gold = Math.Max(0, copy.Gold + bonus.GoldChange);
        if (bonus.ItemTier is { } tier)
        {
            copy.ItemCount++;
            copy.Stash.Add(new OwnedItem { Id = $"item-{copy.ItemCount}", Tiers = [tier], Source = "scenario" });
        }

        return copy;
    }

    /// <summary>The Rank after a success: the next one, or, at the last Rank, the end of an Epic run.</summary>
    private async Task<Company> NextRankAsync(Company company, int won, CancellationToken cancellationToken)
    {
        var maxRank = Math.Max(won, ContractCatalog.MaxRank(await contracts.AllAsync(cancellationToken)));
        if (won >= maxRank)
        {
            return company.Rule == CompanyRules.Epic ? company with { Status = CompanyStatuses.Finished, Rank = won } : company with { Rank = won };
        }

        return company with { Rank = won + 1 };
    }
}

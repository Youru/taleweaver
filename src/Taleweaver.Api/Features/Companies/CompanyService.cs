using Taleweaver.Api.Common;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Features.Rooms;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Companies;

/// <summary>A company as the GM's office shows it: the company, its board of contracts and what its rule allows.</summary>
public sealed record CompanyView(
    Company Company,
    int BoardRank,
    IReadOnlyList<ContractCard> Board,
    bool CanRedraw,
    int MaxRank,
    IReadOnlyList<int> Ranks,
    bool CurrentGameFinished);

/// <summary>The list of the companies: enough for a card each.</summary>
public sealed record CompanySummary(
    string Id,
    string Name,
    string Rule,
    int Rank,
    string Status,
    int Gold,
    IReadOnlyList<string> Adventurers,
    int Successes,
    int Failures,
    DateTimeOffset UpdatedAt,
    string? CurrentGame)
{
    public static CompanySummary Of(Company c) => new(
        c.Id, c.Name, c.Rule, c.Rank, c.Status, c.Party?.Gold ?? 0,
        c.Party?.Party.Select(a => a.Name).ToList() ?? [],
        c.Chronicle.Count(e => e.Outcome == ChronicleOutcomes.Success),
        c.Chronicle.Count(e => e.Outcome is ChronicleOutcomes.GameOver or ChronicleOutcomes.Abandoned),
        c.UpdatedAt,
        c.CurrentGame);
}

public sealed class CompanyService(CompanyStore companies, ContractCatalog contracts, CompanySettler settler, GameRunner runner, IGameStore games, RoomService rooms, TimeProvider time,
    GeneratedContracts generated)
{
    public static class Errors
    {
        public static Error NotFound(string id) => Error.NotFound("Companies.NotFound", $"No company '{id}'.");

        public static Error UnknownRule(string? rule) => Error.Validation("Companies.UnknownRule", $"'{rule}' is not a progression rule (free, ordered, epic).");

        public static Error RankOutOfRange(int rank, int max) => Error.Validation("Companies.RankOutOfRange", $"Rank {rank} is not between 1 and {max}.");

        public static readonly Error EpicStartsAtOne = Error.Validation("Companies.EpicStartsAtOne", "An Epic run starts at Rank 1.");

        public static readonly Error RankFixed = Error.Conflict("Companies.RankFixed", "Only a Free company chooses its Rank.");

        public static readonly Error NotActive = Error.Conflict("Companies.NotActive", "The company is finished or archived.");

        public static readonly Error ContractInProgress = Error.Conflict("Companies.ContractInProgress", "A contract is in progress: finish it first.");

        public static readonly Error AlreadyRedrawn = Error.Conflict("Companies.AlreadyRedrawn", "The board was drawn again already: once per visit.");

        public static Error NotOnBoard(string scenario) => Error.Validation("Companies.NotOnBoard", $"'{scenario}' is not on the board of contracts.");

        public static readonly Error BadFile = Error.Validation("Companies.BadFile", "This file is not a company.");
    }

    public async Task<IReadOnlyList<CompanySummary>> ListAsync(CancellationToken cancellationToken) =>
        (await companies.ListAsync(cancellationToken)).Select(CompanySummary.Of).ToList();

    public async Task<Result<CompanyView>> CreateAsync(string name, string? rule, int? startRank, CancellationToken cancellationToken,
        CompanyOptions? options = null)
    {
        rule ??= CompanyRules.Ordered;
        if (!CompanyRules.IsKnown(rule))
        {
            return Errors.UnknownRule(rule);
        }

        var rank = startRank ?? 1;
        var all = await contracts.AllAsync(cancellationToken);
        var max = ContractCatalog.MaxRank(all);
        if (rule == CompanyRules.Epic && rank != 1)
        {
            return Errors.EpicStartsAtOne;
        }

        if (rank < 1 || rank > max)
        {
            return Errors.RankOutOfRange(rank, max);
        }

        var now = time.GetUtcNow();
        var company = new Company
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name.Trim(),
            Rule = rule,
            StartRank = rank,
            Rank = rank,
            CreatedAt = now,
            UpdatedAt = now,
            Board = new ContractBoard { Seed = Random.Shared.Next() },
            Options = options ?? new CompanyOptions(),
        };
        await companies.SaveAsync(company, cancellationToken);
        return View(company, all, false, await GeneratedAsync(company, cancellationToken));
    }

    public Task<Result<CompanyView>> GetAsync(string id, CancellationToken cancellationToken) =>
        ChangeAsync(id, (company, _) => Task.FromResult<Result<Company>>(company), cancellationToken);

    public async Task<Result<CompanyView>> UpdateAsync(string id, string? name, int? rank, bool? archived, CancellationToken cancellationToken,
        IReadOnlyList<string>? unlocked = null, CompanyOptions? options = null)
    {
        var view = await ChangeRulesAsync(id, name, rank, archived, unlocked, options, cancellationToken);
        if (view.IsSuccess && (rank is not null || options is not null))
        {
            // Another Rank (or other options: other cards), another board
            await rooms.ClearVotesAsync(id, cancellationToken);
        }

        return view;
    }

    private Task<Result<CompanyView>> ChangeRulesAsync(string id, string? name, int? rank, bool? archived, IReadOnlyList<string>? unlocked,
        CompanyOptions? options, CancellationToken cancellationToken) =>
        ChangeAsync(id, (company, all) =>
        {
            // A contract in progress keeps the terms it was launched with: the next ones change
            if (options is not null)
            {
                company = company with { Options = options };
            }

            // The GM ticks an unlock by hand (a Hidden Card read elsewhere, the book's "all, spoiler accepted")
            if (unlocked is not null)
            {
                company = company with { UnlockedAdventurers = [.. unlocked.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct()] };
            }

            if (rank is { } chosen)
            {
                if (company.Rule != CompanyRules.Free)
                {
                    return Task.FromResult<Result<Company>>(Errors.RankFixed);
                }

                var max = ContractCatalog.MaxRank(all);
                if (chosen < 1 || chosen > max)
                {
                    return Task.FromResult<Result<Company>>(Errors.RankOutOfRange(chosen, max));
                }

                company = company with { Rank = chosen, Board = company.Board with { Rank = null } };
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                company = company with { Name = name.Trim() };
            }

            if (archived is { } archive && company.Status != CompanyStatuses.Finished)
            {
                company = company with { Status = archive ? CompanyStatuses.Archived : CompanyStatuses.Active };
            }

            return Task.FromResult<Result<Company>>(company with { UpdatedAt = time.GetUtcNow() });
        }, cancellationToken);

    /// <summary>Once per visit, three other contracts (C1).</summary>
    public async Task<Result<CompanyView>> RedrawAsync(string id, CancellationToken cancellationToken)
    {
        var view = await ChangeAsync(id, (company, _) => Task.FromResult<Result<Company>>(
            company.Board.Redraws > 0 ? Errors.AlreadyRedrawn : company with { Board = company.Board with { Redraws = 1 }, UpdatedAt = time.GetUtcNow() }),
            cancellationToken);
        if (view.IsSuccess)
        {
            await rooms.ClearVotesAsync(id, cancellationToken);
        }

        return view;
    }

    /// <summary>
    /// A contract of the board, played by the company: its party brought in (the entry snapshot), or, for the first
    /// contract, prepared within the contract's rules.
    /// </summary>
    public async Task<Result<(CompanyView Company, Game Game)>> LaunchAsync(string id, string scenario, CancellationToken cancellationToken)
    {
        Game? started = null;
        var changed = await ChangeAsync(id, async (company, all) =>
        {
            if (company.Status != CompanyStatuses.Active)
            {
                return Errors.NotActive;
            }

            if (company.CurrentGame is not null)
            {
                return Errors.ContractInProgress;
            }

            var rank = company.Board.Rank ?? company.Rank;
            var board = ContractCatalog.Draw(all, rank, company.Board, Won(company), company.Options, await GeneratedAsync(company, cancellationToken));
            // A generated contract may also be asked by its seed (shared at the table), at the board's Rank
            var card = board.FirstOrDefault(c => c.Scenario == scenario)
                ?? (company.Options.Generated && ContractGenerator.TryParse(scenario, out var asked, out var seed) && asked == rank
                    ? await generated.CardAsync(rank, seed, cancellationToken) is { } asked1
                        ? asked1 with { RoundLimit = company.Options.Deadline ? ContractTerms.RoundLimit(asked1.Encounters, null) : null }
                        : null
                    : null);
            if (card is null)
            {
                return Errors.NotOnBoard(scenario);
            }

            var launch = new CompanyLaunch
            {
                Id = company.Id, Name = company.Name, Rule = company.Rule, Rank = rank, Party = company.Party,
                UnlockedAdventurers = company.UnlockedAdventurers,
                // The card's terms (C2, C6) and the company's choice (C3), kept with the game
                RoundLimit = card.RoundLimit, Affix = card.Affix, ReturnEarly = company.Options.ReturnEarly,
            };
            var game = await runner.StartAsync(scenario, [], new GameOptions { Company = launch }, cancellationToken);
            if (!game.IsSuccess)
            {
                return game.Error!;
            }

            started = game.Value;
            return company with { CurrentGame = game.Value.Id, CurrentScenario = scenario, UpdatedAt = time.GetUtcNow() };
        }, cancellationToken);

        if (!changed.IsSuccess)
        {
            return changed.Error!;
        }

        await rooms.ClearVotesAsync(id, cancellationToken);
        return (changed.Value, started!);
    }

    public async Task<Company?> FindAsync(string id, CancellationToken cancellationToken) => await companies.GetAsync(id, cancellationToken);

    public async Task<Result<CompanyView>> ImportAsync(Company file, CancellationToken cancellationToken)
    {
        if (file.Format != Company.FileFormat || !CompanyRules.IsKnown(file.Rule) || string.IsNullOrWhiteSpace(file.Name))
        {
            return Errors.BadFile;
        }

        // Its game is not imported with it: the company comes back to its office
        var company = file with { Id = Guid.NewGuid().ToString("N"), CurrentGame = null, CurrentScenario = null, UpdatedAt = time.GetUtcNow() };
        await companies.SaveAsync(company, cancellationToken);
        return View(company, await contracts.AllAsync(cancellationToken), false, await GeneratedAsync(company, cancellationToken));
    }

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken) => companies.DeleteAsync(id, cancellationToken);

    /// <summary>Load, settle a contract that ended unseen, change, save: one change of a company at a time.</summary>
    private Task<Result<CompanyView>> ChangeAsync(string id, Func<Company, IReadOnlyList<ContractCard>, Task<Result<Company>>> change, CancellationToken cancellationToken) =>
        companies.OneAtATimeAsync<Result<CompanyView>>(id, async () =>
        {
            if (await companies.GetAsync(id, cancellationToken) is not { } company)
            {
                return Errors.NotFound(id);
            }

            var finished = false;
            if (company.CurrentGame is { } current)
            {
                var game = await games.GetAsync(current, cancellationToken);
                if (game is null)
                {
                    // The game was deleted: the contract is forgotten, the company as it entered
                    company = company with { CurrentGame = null, CurrentScenario = null };
                }
                else if (game.State.Status == GameStatus.Finished)
                {
                    company = await settler.SettleAsync(company, game, cancellationToken);
                    finished = true;
                }
            }

            var all = await contracts.AllAsync(cancellationToken);
            var changed = await change(company, all);
            if (!changed.IsSuccess)
            {
                return changed.Error!;
            }

            await companies.SaveAsync(changed.Value, cancellationToken);
            return View(changed.Value, all, finished, await GeneratedAsync(changed.Value, cancellationToken));
        }, cancellationToken);

    private static HashSet<string> Won(Company company) =>
        company.Chronicle.Where(e => e.Outcome == ChronicleOutcomes.Success).Select(e => e.Scenario).ToHashSet();

    /// <summary>The generated contracts of the company's board (C5), when it plays them.</summary>
    private async Task<IReadOnlyList<ContractCard>?> GeneratedAsync(Company company, CancellationToken cancellationToken) =>
        company.Options.Generated ? await generated.ForBoardAsync(company.Board.Rank ?? company.Rank, company.Board, cancellationToken) : null;

    private static CompanyView View(Company company, IReadOnlyList<ContractCard> all, bool finished, IReadOnlyList<ContractCard>? generated)
    {
        var max = ContractCatalog.MaxRank(all);
        var rank = company.Board.Rank ?? company.Rank;
        var ranks = all.Select(c => c.Rank).Distinct().Order().ToList();
        return new CompanyView(company, rank, ContractCatalog.Draw(all, rank, company.Board, Won(company), company.Options, generated),
            company.Board.Redraws == 0 && company.CurrentGame is null && company.Status == CompanyStatuses.Active, max, ranks, finished);
    }
}

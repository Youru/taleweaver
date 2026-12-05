using Taleweaver.Api.Engine;

namespace Taleweaver.Api.Features.Companies;

/// <summary>
/// A crawl company (crawl-spec §3 bis, palier B): the party kept from one contract to the next, its progression rule,
/// its board of contracts and its chronicle. A local file beside the games, exported and imported whole.
/// </summary>
public sealed record Company
{
    public const string FileFormat = "taleweaver.company";

    public string Format { get; init; } = FileFormat;

    public int SchemaVersion { get; init; } = 1;

    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary><see cref="CompanyRules"/>.</summary>
    public string Rule { get; init; } = CompanyRules.Ordered;

    public int StartRank { get; init; } = 1;

    /// <summary>The Rank of the next contract.</summary>
    public int Rank { get; init; } = 1;

    /// <summary><see cref="CompanyStatuses"/>.</summary>
    public string Status { get; init; } = CompanyStatuses.Active;

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>
    /// The party between two contracts (same shape as the Act export's, roadmap §5.2 ter): adventurers with their XP,
    /// Disciplines and items, Party Stash, Gold. Null until a first contract is concluded: it is prepared in that one.
    /// </summary>
    public CampaignState? Party { get; init; }

    /// <summary>The contract in progress: the company waits for its end.</summary>
    public string? CurrentGame { get; init; }

    public string? CurrentScenario { get; init; }

    public ContractBoard Board { get; init; } = new();

    /// <summary>
    /// Adventurers unlocked for this company (crawl-spec §7 q. 3): offered with the 4 base ones when its party is made.
    /// Brought back by a contract concluded (lost with it on a Game Over), or ticked by the GM.
    /// </summary>
    public IReadOnlyList<string> UnlockedAdventurers { get; init; } = [];

    public IReadOnlyList<ChronicleEntry> Chronicle { get; init; } = [];
}

public static class CompanyStatuses
{
    public const string Active = "active";

    /// <summary>An Epic run is over (a defeat, or the last Rank won).</summary>
    public const string Finished = "finished";

    public const string Archived = "archived";
}

/// <summary>
/// The draw of the board of contracts at the Vanguard's office (C1): a seed per visit, so that reloading the page draws
/// nothing new; one more draw allowed per visit.
/// </summary>
public sealed record ContractBoard
{
    public int Seed { get; init; }

    /// <summary>Draws made this visit: 0, or 1 once the GM drew again.</summary>
    public int Redraws { get; init; }

    /// <summary>The Rank shown (Free rule: the GM may look at another).</summary>
    public int? Rank { get; init; }
}

/// <summary>One contract in the chronicle (C7): what was played, how it ended, what it brought.</summary>
public sealed record ChronicleEntry
{
    public required string Game { get; init; }

    public required string Scenario { get; init; }

    public LocalizedText? Title { get; init; }

    public int Rank { get; init; }

    /// <summary><see cref="ChronicleOutcomes"/>.</summary>
    public required string Outcome { get; init; }

    /// <summary>The game's ending ("@victory", "@defeat"…).</summary>
    public string? Ending { get; init; }

    public DateTimeOffset At { get; init; }

    public int GoldGained { get; init; }

    public int XpGained { get; init; }

    /// <summary>Catalogue ids of the items the contract brought.</summary>
    public IReadOnlyList<string> ItemsGained { get; init; } = [];

    /// <summary>The encounters played, by name.</summary>
    public IReadOnlyList<LocalizedText> Encounters { get; init; } = [];

    /// <summary>The adventurers Defeated at the end.</summary>
    public IReadOnlyList<string> Fallen { get; init; } = [];
}

public static class ChronicleOutcomes
{
    /// <summary>Concluded ("@victory"): the gains are kept, the next Rank may follow.</summary>
    public const string Success = "success";

    /// <summary>Concluded otherwise than by a victory or a defeat: the gains are kept.</summary>
    public const string Ended = "ended";

    /// <summary>Game Over ("@defeat"): back to the party as it entered.</summary>
    public const string GameOver = "gameOver";
}

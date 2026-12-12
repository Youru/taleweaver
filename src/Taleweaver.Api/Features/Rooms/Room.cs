namespace Taleweaver.Api.Features.Rooms;

/// <summary>
/// The room of a game (docs/design/room-spec.md §9): the players' phones joined to it, each holding some
/// adventurers. Session metadata next to the game, never part of its state: the engine knows nothing of it.
/// </summary>
public sealed class Room
{
    public required string GameId { get; set; }

    /// <summary>6 letters without 0/O/1/I/L ("KRVAMP"): what the players type or the QR code carries; it lasts as long as the room.</summary>
    public required string Code { get; set; }

    public string Status { get; set; } = RoomStatus.Open;

    public List<Seat> Seats { get; set; } = [];

    /// <summary>
    /// The GM's tablet: the hash of its token, which runs this game (<see cref="ScreenAccess"/>) while the room is
    /// open. Not the former "screenTokenHash": that token sat on the players' table with the GM's rights.
    /// </summary>
    public string? GmScreenHash { get; set; }

    /// <summary>The screens that show the table to the players: the hash of each one's token. Replaced, never edited in place.</summary>
    public List<string> TableHashes { get; set; } = [];

    /// <summary>The QR codes not scanned yet, one per role. Replaced, never edited in place.</summary>
    public List<ScreenPairing> Pairings { get; set; } = [];

    /// <summary>What players may do without the GM (room-spec §6.3).</summary>
    public string Autonomy { get; set; } = RoomAutonomy.ValidateAll;

    /// <summary>The pictures left on show on the phones and the table screens. Replaced, never edited in place.</summary>
    public List<DisplayedPicture> Display { get; set; } = [];

    /// <summary>The players' requests, pending first in the GM's queue, then the last answered ones.</summary>
    public List<PlayerRequest> Requests { get; set; } = [];

    /// <summary>
    /// A room of a crawl company's office (crawl-spec C8), not of a game: <see cref="GameId"/> is then
    /// <see cref="OfficeKey"/> of the company, and the phones only vote for a contract of the board.
    /// </summary>
    public string? CompanyId { get; set; }

    /// <summary>An office room: the contract each seat votes for (seat id → scenario id).</summary>
    public Dictionary<string, string> Votes { get; set; } = [];

    public bool IsOpen => Status == RoomStatus.Open;

    /// <summary>The key of a company's office room: never a game id (those are 32 hex digits).</summary>
    public static string OfficeKey(string companyId) => "office" + companyId;
}

/// <summary>A picture the GM leaves on show ("assets/…"), turned by <see cref="Rotation"/> degrees to be read.</summary>
public sealed record DisplayedPicture(string Image, string? Caption = null, int Rotation = 0);

public static class RoomStatus
{
    public const string Open = "open";
    public const string Closed = "closed";
}

/// <summary>One phone in the room. Its token stays on the phone; only its hash is kept here.</summary>
public sealed class Seat
{
    public required string Id { get; set; }

    public required string DisplayName { get; set; }

    public string Color { get; set; } = "teal";

    public required string TokenHash { get; set; }

    /// <summary>The adventurers the GM gave this seat: an adventurer is held by at most one seat.</summary>
    public List<string> Adventurers { get; set; } = [];

    /// <summary>The kinds of request the GM takes from this seat without being asked (play-spec M14).</summary>
    public List<string> Trusted { get; set; } = [];

    /// <summary>The adventurer the phone shows now (display only, sent back by the phone).</summary>
    public string? Followed { get; set; }

    public DateTimeOffset LastSeen { get; set; }
}

/// <summary>The room as the GM sees it: seats with their connection, the addresses phones can reach.</summary>
public sealed record RoomView(
    string GameId,
    string Code,
    string Status,
    IReadOnlyList<SeatView> Seats,
    IReadOnlyList<string> LanAddresses,
    ScreensView Screens,
    string Autonomy,
    IReadOnlyList<PlayerRequest> Requests,
    IReadOnlyList<DisplayedPicture> Display);

public sealed record SeatView(string Id, string DisplayName, string Color, IReadOnlyList<string> Adventurers, string? Followed, DateTimeOffset LastSeen, bool Connected, IReadOnlyList<string> Trusted);

/// <summary>What a phone sees of a room before joining it; the game tells it whether it already has a seat here (the code changes at each opening).</summary>
/// <param name="Kind">"game", or "office" for a crawl company's office (vote for a contract).</param>
public sealed record RoomSummary(string Code, string GameId, string Scenario, LocalizedText? ScenarioTitle, IReadOnlyList<string> Seats, string Kind = "game");

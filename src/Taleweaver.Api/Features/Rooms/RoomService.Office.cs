namespace Taleweaver.Api.Features.Rooms;

/// <summary>The room of a crawl company's office (crawl-spec C8): the same seats and codes, a vote instead of a game.</summary>
public sealed partial class RoomService
{
    public Task<Room?> GetOfficeAsync(string companyId) => GetAsync(Room.OfficeKey(companyId));

    public async Task<Room> OpenOfficeAsync(string companyId, CancellationToken cancellationToken)
    {
        var key = Room.OfficeKey(companyId);
        await Locked(rooms =>
        {
            if (rooms.GetValueOrDefault(key) is null)
            {
                rooms[key] = new Room { GameId = key, Code = "", Status = RoomStatus.Closed, CompanyId = companyId };
            }

            return true;
        });
        return await OpenAsync(key, cancellationToken);
    }

    /// <summary>A seat's vote (null: none). The contract is checked by the caller against the board.</summary>
    public async Task<Room> VoteAsync(Room room, Seat seat, string? scenario, CancellationToken cancellationToken)
    {
        await Locked(_ =>
        {
            if (scenario is null)
            {
                room.Votes.Remove(seat.Id);
            }
            else
            {
                room.Votes[seat.Id] = scenario;
            }

            return true;
        });
        await SaveAndNotify(room, cancellationToken);
        return room;
    }

    /// <summary>A new board (drawn again, a contract launched or concluded): the votes start again.</summary>
    public async Task ClearVotesAsync(string companyId, CancellationToken cancellationToken)
    {
        var room = await Locked(rooms =>
        {
            if (rooms.GetValueOrDefault(Room.OfficeKey(companyId)) is not { Votes.Count: > 0 } found)
            {
                return null;
            }

            found.Votes = [];
            return found;
        });
        if (room is not null)
        {
            await SaveAndNotify(room, cancellationToken);
        }
    }
}

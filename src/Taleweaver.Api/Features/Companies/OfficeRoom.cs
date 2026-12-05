using Microsoft.AspNetCore.Http.HttpResults;
using Taleweaver.Api.Common;
using Taleweaver.Api.Features.Rooms;

namespace Taleweaver.Api.Features.Companies;

/// <summary>How many seats chose a contract of the board.</summary>
public sealed record VoteCount(string Scenario, int Votes);

/// <summary>The GM's side of the office room: the code, the seats and their votes, the count.</summary>
public sealed record OfficeRoomView(
    string Code,
    string Status,
    IReadOnlyList<string> LanAddresses,
    IReadOnlyList<OfficeSeatView> Seats,
    IReadOnlyList<VoteCount> Tally);

public sealed record OfficeSeatView(string Id, string DisplayName, string Color, bool Connected, string? Vote);

/// <summary>
/// What a phone sees at the office (crawl-spec C8), a white list: the company's name and Rank, the cards of the board
/// (a <see cref="ContractCard"/> tells nothing hidden), its own vote and the count. Never the party, the chronicle,
/// the seed nor anything of a scenario's content.
/// </summary>
public sealed record OfficePhoneView(
    string Code,
    string Seat,
    string Company,
    int Rank,
    bool InContract,
    IReadOnlyList<ContractCard> Board,
    string? MyVote,
    IReadOnlyList<VoteCount> Tally);

public sealed record OfficeJoinResponse(string SeatId, string SeatToken, OfficePhoneView View);

public sealed record VoteRequest(string? Scenario);

/// <summary>The room of a company's office: the same rooms, codes and seats as a game's, for the vote only.</summary>
public static class OfficeRoom
{
    public static class Errors
    {
        public static readonly Error NotAnOffice = Error.NotFound("Rooms.NotAnOffice", "This room is not a company's office.");

        public static Error NotOnBoard(string scenario) => Error.Validation("Rooms.NotOnBoard", $"'{scenario}' is not on the board of contracts.");

        public static readonly Error InContract = Error.Conflict("Rooms.InContract", "A contract is in progress: no vote now.");
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var gm = app.MapGroup("/api/companies/{id}/room").WithTags("Companies");
        gm.MapPost("", async Task<Results<Ok<OfficeRoomView>, ProblemHttpResult>> (string id, CompanyService companies, RoomService rooms, CancellationToken ct) =>
            {
                var company = await companies.GetAsync(id, ct);
                return company.IsSuccess
                    ? TypedResults.Ok(GmView(await rooms.OpenOfficeAsync(id, ct), company.Value, rooms))
                    : company.Error!.ToProblem();
            })
            .WithName("OpenOfficeRoom");
        gm.MapGet("", async Task<Results<Ok<OfficeRoomView>, ProblemHttpResult>> (string id, CompanyService companies, RoomService rooms, CancellationToken ct) =>
            {
                var company = await companies.GetAsync(id, ct);
                if (!company.IsSuccess)
                {
                    return company.Error!.ToProblem();
                }

                return await rooms.GetOfficeAsync(id) is { } room ? TypedResults.Ok(GmView(room, company.Value, rooms)) : RoomService.Errors.NoRoom(id).ToProblem();
            })
            .WithName("GetOfficeRoom");
        gm.MapDelete("", async Task<Results<Ok<OfficeRoomView>, ProblemHttpResult>> (string id, CompanyService companies, RoomService rooms, CancellationToken ct) =>
            {
                var company = await companies.GetAsync(id, ct);
                if (!company.IsSuccess)
                {
                    return company.Error!.ToProblem();
                }

                var closed = await rooms.CloseAsync(Room.OfficeKey(id), ct);
                return closed.IsSuccess ? TypedResults.Ok(GmView(closed.Value, company.Value, rooms)) : RoomService.Errors.NoRoom(id).ToProblem();
            })
            .WithName("CloseOfficeRoom");

        var phone = app.MapGroup("/api/rooms/{code}/office").WithTags("Rooms");
        phone.MapPost("/seats", async Task<Results<Ok<OfficeJoinResponse>, ProblemHttpResult>> (
                string code, RoomEndpoints.JoinRequest request, CompanyService companies, RoomService rooms, CancellationToken ct) =>
            {
                if (await rooms.FindAsync(code) is { IsSuccess: true, Value.CompanyId: null })
                {
                    return Errors.NotAnOffice.ToProblem();
                }

                var joined = await rooms.JoinAsync(code, request.DisplayName, request.Color, ct);
                if (!joined.IsSuccess)
                {
                    return joined.Error!.ToProblem();
                }

                var (room, seat, token) = joined.Value;
                var view = await PhoneViewAsync(room, seat, companies, ct);
                return view.IsSuccess ? TypedResults.Ok(new OfficeJoinResponse(seat.Id, token, view.Value)) : view.Error!.ToProblem();
            })
            .WithName("JoinOfficeRoom");
        phone.MapGet("", async Task<Results<Ok<OfficePhoneView>, ProblemHttpResult>> (
                string code, HttpContext http, CompanyService companies, RoomService rooms, CancellationToken ct) =>
            {
                var seat = await rooms.AuthenticateAsync(code, RoomEndpoints.SeatToken(http));
                if (!seat.IsSuccess)
                {
                    return seat.Error!.ToProblem();
                }

                var view = await PhoneViewAsync(seat.Value.Room, seat.Value.Seat, companies, ct);
                return view.IsSuccess ? TypedResults.Ok(view.Value) : view.Error!.ToProblem();
            })
            .WithName("GetOfficeView");
        phone.MapPut("/vote", async Task<Results<Ok<OfficePhoneView>, ProblemHttpResult>> (
                string code, VoteRequest request, HttpContext http, CompanyService companies, RoomService rooms, CancellationToken ct) =>
            {
                var seat = await rooms.AuthenticateAsync(code, RoomEndpoints.SeatToken(http));
                if (!seat.IsSuccess)
                {
                    return seat.Error!.ToProblem();
                }

                var (room, mine) = seat.Value;
                if (room.CompanyId is not { } companyId)
                {
                    return Errors.NotAnOffice.ToProblem();
                }

                var company = await companies.GetAsync(companyId, ct);
                if (!company.IsSuccess)
                {
                    return company.Error!.ToProblem();
                }

                // Never an id the phone made up: only a contract of the board as it is now
                if (request.Scenario is { } scenario)
                {
                    if (company.Value.Company.CurrentGame is not null)
                    {
                        return Errors.InContract.ToProblem();
                    }

                    if (company.Value.Board.All(c => c.Scenario != scenario))
                    {
                        return Errors.NotOnBoard(scenario).ToProblem();
                    }
                }

                await rooms.VoteAsync(room, mine, request.Scenario, ct);
                return TypedResults.Ok(PhoneView(room, mine, company.Value));
            })
            .WithName("VoteForContract");
    }

    /// <summary>The votes of the seats still there, for contracts still on the board, most voted first.</summary>
    public static IReadOnlyList<VoteCount> Tally(Room room, CompanyView company) =>
        company.Board
            .Select(c => new VoteCount(c.Scenario, room.Seats.Count(s => room.Votes.GetValueOrDefault(s.Id) == c.Scenario)))
            .OrderByDescending(v => v.Votes)
            .ToList();

    private static OfficeRoomView GmView(Room room, CompanyView company, RoomService rooms) => new(
        room.Code,
        room.Status,
        Network.LanAddresses(),
        room.Seats.Select(s => new OfficeSeatView(s.Id, s.DisplayName, s.Color, rooms.IsConnected(s.Id), VoteOf(room, s, company))).ToList(),
        Tally(room, company));

    private static async Task<Result<OfficePhoneView>> PhoneViewAsync(Room room, Seat seat, CompanyService companies, CancellationToken ct)
    {
        if (room.CompanyId is not { } companyId)
        {
            return Errors.NotAnOffice;
        }

        var company = await companies.GetAsync(companyId, ct);
        return company.IsSuccess ? PhoneView(room, seat, company.Value) : company.Error!;
    }

    internal static OfficePhoneView PhoneView(Room room, Seat seat, CompanyView company) => new(
        room.Code,
        seat.Id,
        company.Company.Name,
        company.BoardRank,
        company.Company.CurrentGame is not null,
        company.Board,
        VoteOf(room, seat, company),
        Tally(room, company));

    private static string? VoteOf(Room room, Seat seat, CompanyView company) =>
        room.Votes.GetValueOrDefault(seat.Id) is { } vote && company.Board.Any(c => c.Scenario == vote) ? vote : null;
}

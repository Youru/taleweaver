using System.Collections.Concurrent;
using Taleweaver.Api.Common;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Features.Games;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Features.Rooms;

/// <summary>
/// "Choose your adventurer" from a phone (roadmap §5.3): the engine checks the rules and nothing starts before the GM
/// sets out, so a choice needs no approval. Choices of one game go one after the other: two phones cannot hold one
/// adventurer.
/// </summary>
public static class AdventurerChoices
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();

    public static readonly Error NotPreparing = Error.Conflict("Games.SetOut", "The party has already set out.");

    /// <param name="sight">What this phone may read; null: it reads everything.</param>
    public static async Task<Result> ApplyAsync(
        Room room, Seat seat, PlayerCommand command, GameRunner runner, RoomService rooms, CatalogProvider catalogs, CardSight? sight, CancellationToken cancellationToken)
    {
        var gate = Gates.GetOrAdd(room.GameId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            var game = await runner.LoadAsync(room.GameId, cancellationToken);
            if (!game.IsSuccess)
            {
                return game.Error!;
            }

            if (game.Value.State.Preparation is not { } preparation)
            {
                return NotPreparing;
            }

            return command.Type switch
            {
                PlayerCommand.ReleaseAdventurer => await ReleaseAsync(room, seat, command.Adventurer, game.Value.State, runner, rooms, cancellationToken),
                PlayerCommand.AdventurerSheet => await WriteSheetAsync(room, seat, command.Sheet, game.Value.State, runner, await catalogs.GetAsync(cancellationToken), sight, cancellationToken),
                _ => await ChooseAsync(room, seat, command, preparation, runner, rooms, catalogs, cancellationToken),
            };
        }
        finally
        {
            gate.Release();
        }
    }

    private static async Task<Result> ChooseAsync(
        Room room, Seat seat, PlayerCommand command, PartyPreparation preparation, GameRunner runner, RoomService rooms, CatalogProvider catalogs, CancellationToken cancellationToken)
    {
        var named = PartyRules.NameIn(preparation, await catalogs.GetAsync(cancellationToken), command.Adventurer);
        if (!named.IsSuccess)
        {
            return named.Error!;
        }

        var name = named.Value;
        // Midway, the GM is offered the adventurers still to unlock: a phone is not told that this one exists
        if (preparation.Midway && preparation.ForPhones().Adventurers.All(a => a.Name != name) && preparation.Adventurers.Any(a => a.Name == name))
        {
            return PlayerCommands.Errors.AskTheGm;
        }

        if (room.Seats.Any(s => s.Id != seat.Id && s.Adventurers.Contains(name)))
        {
            return PlayerCommands.Errors.AdventurerTaken(name);
        }

        // One the party already has, taken as it is: nothing for the history
        var changes = (!preparation.Midway && (command.Kit is not null || command.Items is not null || command.Disciplines is not null)) || preparation.Choices.All(c => c.Adventurer != name);
        var party = preparation.Choices.Select(c => c.Adventurer).ToList();
        if (changes)
        {
            var engine = preparation.Midway
                ? GameCommand.SetAdventurerSheet(new AdventurerSheet { Adventurer = name })
                : GameCommand.ChooseAdventurer(name, command.Kit, command.Items, command.Disciplines);
            var chosen = await runner.ExecuteAsync(room.GameId, engine with { By = seat.DisplayName }, cancellationToken);
            if (!chosen.IsSuccess)
            {
                return chosen.Error!;
            }

            party = chosen.Value.State.Campaign.Party.Select(a => a.Name).ToList();
        }

        if (seat.Adventurers.Contains(name))
        {
            return Result.Success();
        }

        var assigned = await rooms.AssignAsync(room.GameId, seat.Id, [.. seat.Adventurers, name], party, cancellationToken);
        return assigned.IsSuccess ? Result.Success() : assigned.Error!;
    }

    /// <summary>
    /// The player copies their own sheet (midway-start-spec §3.6). A card their phone may not read is the GM's to add:
    /// written here, it would become readable, and guessing an id would be enough to see it.
    /// </summary>
    private static async Task<Result> WriteSheetAsync(
        Room room, Seat seat, AdventurerSheet? sheet, GameState state, GameRunner runner, Catalog catalog, CardSight? sight, CancellationToken cancellationToken)
    {
        if (state.Preparation is not { Midway: true })
        {
            return PlayerCommands.Errors.NotAllowed(PlayerCommand.AdventurerSheet);
        }

        if (sheet is null || !seat.Adventurers.Contains(sheet.Adventurer) || state.Campaign.Party.FirstOrDefault(a => a.Name == sheet.Adventurer) is not { } member)
        {
            return RoomService.Errors.AdventurerNotAccessible(sheet?.Adventurer ?? "");
        }

        var held = member.Equipped.Concat(member.Pack).Select(i => i.Item).Concat(member.Disciplines.Select(d => d.Id)).ToHashSet();
        bool MayWrite<T>(string id, T? card, Func<T, bool> sees) where T : class => held.Contains(id) || (card is not null && (sight is null || sees(card)));
        if ((sheet.Equipped ?? []).Concat(sheet.Pack ?? []).Any(id => !MayWrite(id, catalog.FindItem(id), item => sight!.Sees(item)))
            || (sheet.Disciplines ?? []).Any(id => !MayWrite(id, catalog.FindDiscipline(id), discipline => sight!.Sees(discipline))))
        {
            // The same answer for an unknown id and a secret one
            return PlayerCommands.Errors.AskTheGm;
        }

        var written = await runner.ExecuteAsync(room.GameId, GameCommand.SetAdventurerSheet(sheet) with { By = seat.DisplayName }, cancellationToken);
        return written.IsSuccess ? Result.Success() : written.Error!;
    }

    private static async Task<Result> ReleaseAsync(
        Room room, Seat seat, string? name, GameState state, GameRunner runner, RoomService rooms, CancellationToken cancellationToken)
    {
        if (name is null || !seat.Adventurers.Contains(name))
        {
            return RoomService.Errors.AdventurerNotAccessible(name ?? "");
        }

        // One the story imposes stays in the party, and so does a sheet already copied: only the seat lets go
        var preparation = state.Preparation!;
        if (preparation.Adventurers.Any(a => a.Required && a.Name == name) || (preparation.Midway && HasSheet(state, name)))
        {
            var party = preparation.Choices.Select(c => c.Adventurer).ToList();
            var assigned = await rooms.AssignAsync(room.GameId, seat.Id, seat.Adventurers.Where(a => a != name).ToList(), party, cancellationToken);
            return assigned.IsSuccess ? Result.Success() : assigned.Error!;
        }

        // Out of the party, they leave the seat with it (RoomNotifier)
        var removed = await runner.ExecuteAsync(room.GameId, GameCommand.RemoveAdventurer(name) with { By = seat.DisplayName }, cancellationToken);
        return removed.IsSuccess ? Result.Success() : removed.Error!;
    }

    private static bool HasSheet(GameState state, string name) =>
        state.Campaign.Party.FirstOrDefault(a => a.Name == name) is { } member
        && (member.Xp > 0 || member.Injured || member.Unselectable || member.Disciplines.Count > 0 || member.Equipped.Count > 0 || member.Pack.Count > 0);
}

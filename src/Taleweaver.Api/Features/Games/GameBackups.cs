using Taleweaver.Api.Engine;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Games;

/// <summary>The copies the app keeps of a game (the computer's only: ScreenAccess), and going back to one.</summary>
public static class GameBackups
{
    /// <param name="Actions">How many actions had been played: what tells two copies of an evening apart.</param>
    public sealed record BackupSummary(string Key, DateTimeOffset At, string? CurrentNode, int? Round, int Actions);

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/{id}/backups", async (string id, IGameStore games, CancellationToken ct) =>
            TypedResults.Ok((await games.BackupsAsync(id, ct)).Select(Summary).ToList())).WithName("ListGameBackups");
        group.MapPost("/{id}/backups/{key}/restore", async (string id, string key, GameRunner runner, CancellationToken ct) =>
            (await runner.RestoreAsync(id, key, ct)).ToResponse()).WithName("RestoreGameBackup");
    }

    private static BackupSummary Summary(GameBackup backup) =>
        new(backup.Key, backup.At, backup.Game.State.Campaign.CurrentNode,
            backup.Game.State.Encounter is { Ended: false } fight ? fight.Round : null, backup.Game.Commands.Count);
}

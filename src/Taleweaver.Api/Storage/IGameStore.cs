using Taleweaver.Api.Engine;

namespace Taleweaver.Api.Storage;

/// <summary>Saved games. Works on <see cref="Game"/> only, so that the files can later become a database.</summary>
public interface IGameStore
{
    Task<Game?> GetAsync(string id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Game>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Creates or replaces the game with the same id.</summary>
    Task SaveAsync(Game game, CancellationToken cancellationToken);

    /// <summary>The copies kept of earlier states of the game, the latest first; an unreadable one is left out.</summary>
    Task<IReadOnlyList<GameBackup>> BackupsAsync(string id, CancellationToken cancellationToken);

    /// <summary>One of those copies, by its <see cref="GameBackup.Key"/>.</summary>
    Task<Game?> GetBackupAsync(string id, string key, CancellationToken cancellationToken);

    /// <summary>Keeps a copy of the game as it is now, whatever the age of the last one.</summary>
    Task BackUpAsync(string id, CancellationToken cancellationToken);

    /// <summary>Its copies go with it.</summary>
    /// <returns>False when there was no such game.</returns>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken);
}

/// <summary>A copy of a game, and where it was.</summary>
public sealed record GameBackup(string Key, DateTimeOffset At, Game Game);

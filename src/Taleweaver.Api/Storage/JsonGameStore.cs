using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Taleweaver.Api.Common;
using Taleweaver.Api.Engine;

namespace Taleweaver.Api.Storage;

/// <summary>One file per game, &lt;id&gt;.json, written atomically; its earlier states in backups/&lt;id&gt;/. The file is also the export format.</summary>
public sealed class JsonGameStore(IOptions<ContentOptions> options, TimeProvider time) : IGameStore
{
    /// <summary>A copy is made before a change when the last one is older: the end of the evening before is always kept.</summary>
    private static readonly TimeSpan BackupEvery = TimeSpan.FromHours(1);

    private const int KeptBackups = 10;

    private const string KeyFormat = "yyyyMMddHHmmss";

    private readonly string _folder = string.IsNullOrWhiteSpace(options.Value.SavesPath)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Middara", "saves")
        : options.Value.SavesPath;

    public async Task<Game?> GetAsync(string id, CancellationToken cancellationToken)
    {
        var path = PathOf(id);
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        await using var stream = await AtomicFile.OpenReadAsync(path, cancellationToken);
        return await JsonSerializer.DeserializeAsync<Game>(stream, JsonDefaults.Options, cancellationToken);
    }

    public async Task<IReadOnlyList<Game>> ListAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_folder))
        {
            return [];
        }

        var games = new List<Game>();
        foreach (var path in Directory.EnumerateFiles(_folder, "*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(path);
            try
            {
                if (await GetAsync(id, cancellationToken) is { } game)
                {
                    games.Add(game);
                }
            }
            catch (JsonException)
            {
                // One damaged file must not hide the others: this game is listed as its last copy has it, to be restored
                if ((await BackupsAsync(id, cancellationToken)).FirstOrDefault() is { } last)
                {
                    games.Add(last.Game);
                }
            }
        }

        return games.OrderByDescending(g => g.UpdatedAt).ToList();
    }

    public Task SaveAsync(Game game, CancellationToken cancellationToken)
    {
        var path = PathOf(game.Id) ?? throw new ArgumentException($"Invalid game id '{game.Id}'.");
        if (File.Exists(path) && !(BackupKeys(game.Id).FirstOrDefault() is { } last && time.GetUtcNow() - AtOf(last) < BackupEvery))
        {
            CopyAside(game.Id, path);
        }

        return AtomicFile.WriteJsonAsync(path, game, cancellationToken);
    }

    public async Task<IReadOnlyList<GameBackup>> BackupsAsync(string id, CancellationToken cancellationToken)
    {
        var backups = new List<GameBackup>();
        foreach (var key in PathOf(id) is null ? [] : BackupKeys(id))
        {
            if (await GetBackupAsync(id, key, cancellationToken) is { } game)
            {
                backups.Add(new GameBackup(key, game.UpdatedAt, game));
            }
        }

        return backups;
    }

    public async Task<Game?> GetBackupAsync(string id, string key, CancellationToken cancellationToken)
    {
        // The key comes from the address: only one of the files found is ever opened
        if (PathOf(id) is null || !BackupKeys(id).Contains(key))
        {
            return null;
        }

        try
        {
            await using var stream = await AtomicFile.OpenReadAsync(Path.Combine(BackupFolder(id), $"{key}.json"), cancellationToken);
            return await JsonSerializer.DeserializeAsync<Game>(stream, JsonDefaults.Options, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public Task BackUpAsync(string id, CancellationToken cancellationToken)
    {
        if (PathOf(id) is { } path && File.Exists(path))
        {
            CopyAside(id, path);
        }

        return Task.CompletedTask;
    }

    private void CopyAside(string id, string path)
    {
        try
        {
            Directory.CreateDirectory(BackupFolder(id));
            var at = time.GetUtcNow().UtcDateTime;
            string copy;
            while (File.Exists(copy = Path.Combine(BackupFolder(id), $"{at.ToString(KeyFormat, CultureInfo.InvariantCulture)}.json")))
            {
                at = at.AddSeconds(1);
            }

            File.Copy(path, copy);
            foreach (var old in BackupKeys(id).Skip(KeptBackups))
            {
                File.Delete(Path.Combine(BackupFolder(id), $"{old}.json"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A full disk or a locked file: the game itself matters more than its copy
        }
    }

    private string BackupFolder(string id) => Path.Combine(_folder, "backups", id);

    /// <summary>The latest first.</summary>
    private List<string> BackupKeys(string id) => Directory.Exists(BackupFolder(id))
        ? Directory.EnumerateFiles(BackupFolder(id), "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!)
            .Where(k => AtOf(k) is not null).OrderDescending(StringComparer.Ordinal).ToList()
        : [];

    private static DateTimeOffset? AtOf(string key) =>
        DateTimeOffset.TryParseExact(key, KeyFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;

    public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        var path = PathOf(id);
        if (path is null || !File.Exists(path))
        {
            return Task.FromResult(false);
        }

        File.Delete(path);
        if (Directory.Exists(BackupFolder(id)))
        {
            Directory.Delete(BackupFolder(id), recursive: true);
        }

        return Task.FromResult(true);
    }

    /// <summary>Ids are generated by the app (32 hex digits); anything else never reaches the disk.</summary>
    private string? PathOf(string id) =>
        id.Length is > 0 and <= 64 && id.All(char.IsAsciiLetterOrDigit) ? Path.Combine(_folder, $"{id}.json") : null;
}

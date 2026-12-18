using System.Text.Json;
using Microsoft.Extensions.Options;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;

namespace Taleweaver.Api.Storage;

/// <summary>
/// Reads packs/&lt;pack&gt;/pack.json and its catalogue files, and scenarios/**/*.json, in every content folder
/// (<see cref="ContentRoots"/>). The workshop writes only in the main one.
/// Packs are read once and kept in memory; scenarios are read on each call, since the editor changes them.
/// </summary>
public sealed class JsonContentStore(IOptions<ContentOptions> options, IHostEnvironment environment, ILogger<JsonContentStore>? logger = null)
    : IContentStore
{
    private readonly ContentRoots _roots = new(options, environment);
    private readonly string _root = new ContentRoots(options, environment).Main;
    private readonly ContentOptions _options = options.Value;
    private readonly SemaphoreSlim _packsLock = new(1, 1);
    private readonly SemaphoreSlim _scenariosLock = new(1, 1);
    private IReadOnlyList<Pack>? _packs;

    private string ScenariosPath => Path.Combine(_root, _options.ScenariosDirectory);

    private string HomebrewPath => Path.GetFullPath(Path.Combine(_root, _options.HomebrewDirectory));

    private bool IsHomebrew(string path) =>
        Path.GetFullPath(path).StartsWith(HomebrewPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>An official scenario of this content (not an installed pack's), when its correction is allowed.</summary>
    private bool IsCorrectable(string path) =>
        _options.EditOfficialScenarios && !IsHomebrew(path)
        && Path.GetFullPath(path).StartsWith(Path.GetFullPath(ScenariosPath) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyList<Pack>> GetPacksAsync(CancellationToken cancellationToken)
    {
        if (_packs is not null)
        {
            return _packs;
        }

        await _packsLock.WaitAsync(cancellationToken);
        try
        {
            if (_packs is null)
            {
                var packs = new List<Pack>();
                foreach (var folder in _roots.All.Select(r => Path.Combine(r, _options.PacksDirectory)).Where(Directory.Exists))
                {
                    foreach (var manifestPath in Directory.EnumerateFiles(folder, "pack.json", SearchOption.AllDirectories).Order())
                    {
                        var pack = await LoadPackAsync(manifestPath, cancellationToken);
                        // The same pack in two folders (an installed copy of the repository's): the first one counts
                        if (packs.All(p => p.Manifest.Id != pack.Manifest.Id))
                        {
                            packs.Add(pack);
                        }
                    }
                }

                _packs = packs;
            }

            return _packs;
        }
        finally
        {
            _packsLock.Release();
        }
    }

    public void Invalidate() => _packs = null;

    public async Task<IReadOnlyList<ScenarioSummary>> ListScenariosAsync(CancellationToken cancellationToken)
    {
        var index = await IndexScenariosAsync(cancellationToken);
        return index.Values
            .Select(entry => new ScenarioSummary(entry.Scenario.Id, entry.Scenario.Title, entry.Scenario.Kind, entry.Scenario.Packs, IsHomebrew(entry.Path), entry.Scenario.Status, IsCorrectable(entry.Path), entry.Scenario.Rank, entry.Scenario.QuickStart))
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<Scenario?> GetScenarioAsync(string id, CancellationToken cancellationToken)
    {
        var index = await IndexScenariosAsync(cancellationToken);
        return index.TryGetValue(id, out var entry) ? entry.Scenario : null;
    }

    public async Task SaveScenarioAsync(Scenario scenario, CancellationToken cancellationToken)
    {
        await _scenariosLock.WaitAsync(cancellationToken);
        try
        {
            var index = await IndexScenariosAsync(cancellationToken);
            var path = index.TryGetValue(scenario.Id, out var existing) ? existing.Path : NewScenarioPath(scenario);
            // With chapters, a campaign folder (CampaignFolder); without, one file. Switching between the two
            // moves the scenario: <name>.json ↔ <name>/.
            var isFolder = path.EndsWith(Path.DirectorySeparatorChar);
            var asFolder = scenario.Chapters is { Count: > 0 };
            var target = (isFolder, asFolder) switch
            {
                (false, true) => Path.ChangeExtension(path, null) + Path.DirectorySeparatorChar,
                (true, false) => path.TrimEnd(Path.DirectorySeparatorChar) + ".json",
                _ => path,
            };
            if (asFolder)
            {
                await CampaignFolder.WriteAsync(target, scenario, cancellationToken);
            }
            else
            {
                await AtomicFile.WriteJsonKeepingLayoutAsync(target, scenario, cancellationToken);
            }

            if (target != path)
            {
                DeletePath(path);
            }
        }
        finally
        {
            _scenariosLock.Release();
        }
    }

    public async Task<bool> DeleteScenarioAsync(string id, CancellationToken cancellationToken)
    {
        await _scenariosLock.WaitAsync(cancellationToken);
        try
        {
            var index = await IndexScenariosAsync(cancellationToken);
            if (!index.TryGetValue(id, out var entry) || !IsHomebrew(entry.Path))
            {
                return false;
            }

            DeletePath(entry.Path);
            return true;
        }
        finally
        {
            _scenariosLock.Release();
        }
    }

    /// <summary>A scenario file, or a campaign folder (its path ends with a separator).</summary>
    private static void DeletePath(string path)
    {
        if (path.EndsWith(Path.DirectorySeparatorChar))
        {
            Directory.Delete(path, recursive: true);
        }
        else
        {
            System.IO.File.Delete(path);
        }
    }

    /// <summary>
    /// "um1:scenario/blight-of-rhamsted" → scenarios/um1/blight-of-rhamsted.json;
    /// "homebrew:scenario/my-bounty" → the workshop folder (scenarios/homebrew/my-bounty.json).
    /// </summary>
    private string NewScenarioPath(Scenario scenario)
    {
        var id = ContentId.Parse(scenario.Id);
        if (id.Pack == Scenario.HomebrewPack)
        {
            return Path.Combine(HomebrewPath, $"{id.Name}.json");
        }

        var folder = id.Pack ?? scenario.Packs.FirstOrDefault() ?? Scenario.HomebrewPack;
        return Path.Combine(ScenariosPath, folder, $"{id.Name}.json");
    }

    private async Task<Pack> LoadPackAsync(string manifestPath, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(manifestPath)!;
        var manifest = await ReadAsync<PackManifest>(manifestPath, cancellationToken);

        async Task<T?> File<T>(string kind)
            where T : class =>
            manifest.Files.TryGetValue(kind, out var file)
                ? await ReadAsync<T>(Path.Combine(directory, file), cancellationToken)
                : null;

        var combatants = await File<CombatantsFile>("combatants");
        var items = await File<ItemsFile>("items");
        var tiles = await File<TilesFile>("tiles");
        var tokens = await File<TokensFile>("tokens");
        var initiative = await File<InitiativeFile>("initiative");
        var dice = await File<DiceFile>("dice");
        var disciplines = await File<DisciplinesFile>("disciplines");
        var adventurers = await File<AdventurersFile>("adventurers");
        return new Pack
        {
            Manifest = manifest,
            Combatants = combatants?.Combatants ?? [],
            Items = [.. items?.Items ?? [], .. items?.Companions?.Select(c => c.AsItem()) ?? []],
            ItemUpgrades = items?.ItemUpgrades ?? [],
            Tiles = tiles?.Tiles ?? [],
            Tokens = tokens?.Tokens ?? [],
            TokenImageVariants = tokens?.ImageVariants ?? new Dictionary<string, IReadOnlyList<string>>(),
            TokenNumberedImages = tokens?.NumberedImages ?? new Dictionary<string, IReadOnlyList<string>>(),
            InitiativeCards = initiative?.InitiativeCards ?? [],
            Dice = dice?.Dice ?? [],
            Disciplines = disciplines?.Disciplines ?? [],
            Adventurers = adventurers?.Adventurers ?? [],
            Rules = await File<PackRules>("rules"),
        };
    }

    /// <summary>The scenarios read last, kept while no scenario file changed (every game command reads them).</summary>
    private (string Signature, Dictionary<string, (Scenario Scenario, string Path)> Index)? _scenarios;

    private async Task<Dictionary<string, (Scenario Scenario, string Path)>> IndexScenariosAsync(CancellationToken cancellationToken)
    {
        // Listing the files is cheap; reading them all is not (a few hundred ms)
        var signature = string.Join('|', _roots.All.Select(r => Path.Combine(r, _options.ScenariosDirectory)).Append(HomebrewPath)
            .Where(Directory.Exists)
            .SelectMany(folder => new DirectoryInfo(folder).EnumerateFiles("*.json", SearchOption.AllDirectories))
            .Select(file => $"{file.FullName}:{file.Length}:{file.LastWriteTimeUtc.Ticks}"));
        if (_scenarios is { } kept && kept.Signature == signature)
        {
            return kept.Index;
        }

        var read = await ReadScenariosAsync(cancellationToken);
        _scenarios = (signature, read);
        return read;
    }

    private async Task<Dictionary<string, (Scenario Scenario, string Path)>> ReadScenariosAsync(CancellationToken cancellationToken)
    {
        var index = new Dictionary<string, (Scenario, string)>(StringComparer.Ordinal);
        // The workshop folder may live outside the scenarios folder (e.g. a temporary one for tests): then the
        // default one (scenarios/homebrew) is not read as official scenarios.
        var scenarioFolders = _roots.All.Select(r => Path.Combine(r, _options.ScenariosDirectory)).Append(HomebrewPath).ToList();
        var defaultHomebrews = _roots.All
            .Select(r => Path.GetFullPath(Path.Combine(r, _options.ScenariosDirectory, Scenario.HomebrewPack)) + Path.DirectorySeparatorChar)
            .ToList();
        bool InADefaultHomebrew(string path) => defaultHomebrews.Any(h => path.StartsWith(h, StringComparison.OrdinalIgnoreCase));

        // A folder with a campaign.json is one scenario (CampaignFolder): its files are not scenarios of their own
        var campaigns = scenarioFolders
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories))
            .Where(CampaignFolder.IsCampaign)
            .Select(folder => Path.GetFullPath(folder) + Path.DirectorySeparatorChar)
            .Where(folder => IsHomebrew(folder) || !InADefaultHomebrew(folder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var files = scenarioFolders
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
            .Select(Path.GetFullPath)
            .Where(path => IsHomebrew(path) || !InADefaultHomebrew(path))
            .Where(path => !campaigns.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
            .Concat(campaigns)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order();
        foreach (var path in files)
        {
            Scenario scenario;
            try
            {
                scenario = path.EndsWith(Path.DirectorySeparatorChar)
                    ? await CampaignFolder.ReadAsync(path, cancellationToken)
                    : await ReadAsync<Scenario>(path, cancellationToken);
            }
            catch (InvalidDataException e)
            {
                // One unreadable file (hand-written, half-saved) must not hide every other scenario.
                logger?.LogWarning("Scenario file skipped: {Problem}", e.Message);
                continue;
            }

            if (!index.TryAdd(scenario.Id, (scenario, path)))
            {
                var kept = index[scenario.Id].Item2;
                // The same scenario in two roots (an installed pack over the content built into the app): as for the
                // packs, the first root counts. Twice in one root is a mistake of its author.
                if (RootRank(kept) == RootRank(path))
                {
                    throw new InvalidOperationException($"Scenario id '{scenario.Id}' is used by two files: {kept} and {path}.");
                }

                if (RootRank(path) < RootRank(kept))
                {
                    index[scenario.Id] = (scenario, path);
                }
            }
        }

        return index;
    }

    /// <summary>The position of the content root holding <paramref name="path"/> (the longest root that holds it).</summary>
    private int RootRank(string path)
    {
        var roots = _roots.All;
        var best = -1;
        for (var i = 0; i < roots.Count; i++)
        {
            var root = roots[i].TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && (best < 0 || roots[i].Length > roots[best].Length))
            {
                best = i;
            }
        }

        return best;
    }

    private static async Task<T> ReadAsync<T>(string path, CancellationToken cancellationToken)
    {
        await using var stream = await AtomicFile.OpenReadAsync(path, cancellationToken);
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonDefaults.Options, cancellationToken)
                   ?? throw new InvalidDataException($"{path} is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{path}: {e.Message}", e);
        }
    }

    // Layout of the catalogue files (one top-level list per file).
    private sealed record CombatantsFile(IReadOnlyList<Combatant> Combatants);

    private sealed record ItemsFile(IReadOnlyList<Item>? Items, IReadOnlyList<ItemUpgrade>? ItemUpgrades, IReadOnlyList<CompanionCard>? Companions);

    /// <summary>
    /// A Companion is a Story card (rulebook p. 71): that keeps it out of the Stores, of the random draws and of the
    /// phones until it is held.
    /// </summary>
    private sealed record CompanionCard(string Id, LocalizedText Name, IReadOnlyList<string>? Tags, LocalizedText? Text, string? Image, string? ImageBack)
    {
        public Item AsItem() => new()
        {
            Id = Id, Name = Name, Type = Item.CompanionType, Story = true, Tags = Tags ?? [], Text = Text, Image = Image, ImageBack = ImageBack,
        };
    }

    private sealed record DisciplinesFile(IReadOnlyList<Discipline> Disciplines);

    private sealed record AdventurersFile(IReadOnlyList<Adventurer> Adventurers);

    private sealed record TilesFile(IReadOnlyList<Tile> Tiles);

    private sealed record TokensFile(
        IReadOnlyList<TokenType> Tokens,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? ImageVariants,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? NumberedImages = null);

    private sealed record InitiativeFile(IReadOnlyList<InitiativeCard> InitiativeCards);

    private sealed record DiceFile(IReadOnlyList<Die> Dice);
}

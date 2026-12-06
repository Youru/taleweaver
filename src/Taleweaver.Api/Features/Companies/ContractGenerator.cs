using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Taleweaver.Api.Common;
using Taleweaver.Api.Content;
using Taleweaver.Api.Engine;
using Taleweaver.Api.Storage;

namespace Taleweaver.Api.Features.Companies;

/// <summary>
/// A module of the generated crawl (crawl-spec C5): one encounter that stands alone, its entry text and its fallback
/// scene, with what the draw needs (roles, setting, Loot Levels, families, keys). Read from <c>crawl-modules/</c>.
/// </summary>
public sealed record CrawlModule
{
    public required string Id { get; init; }

    public LocalizedText? Name { get; init; }

    /// <summary>entry, setback, climax: the cases of the template it may fill.</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];

    /// <summary>The setting ("forest", "cave"…), or "any".</summary>
    public string Setting { get; init; } = ContractGenerator.AnySetting;

    /// <summary>The Loot Levels its families have cards for.</summary>
    public IReadOnlyList<string> LootLevels { get; init; } = [];

    public IReadOnlyList<string> Families { get; init; } = [];

    /// <summary>Keys it gives (won) and keys it needs (given by an earlier module).</summary>
    public IReadOnlyList<string> Gives { get; init; } = [];

    public IReadOnlyList<string> Needs { get; init; } = [];

    public IReadOnlyList<string> Packs { get; init; } = [];

    /// <summary>Read before the encounter (may say {patron} and {target}).</summary>
    public LocalizedText? Intro { get; init; }

    /// <summary>Read after a win marked "fallback": the party got through, not the way it meant.</summary>
    public LocalizedText? Fallback { get; init; }

    /// <summary>The encounter node, without id, loot level nor "next": the generator gives them.</summary>
    public required JsonObject Encounter { get; init; }
}

/// <summary>What the modules share: the thread (patrons, targets), the texts of the template, the budget of each Rank.</summary>
public sealed record CrawlLibrary
{
    public IReadOnlyList<Dictionary<string, string>> Patrons { get; init; } = [];

    public IReadOnlyList<Dictionary<string, string>> Targets { get; init; } = [];

    public IReadOnlyList<Dictionary<string, string>> Titles { get; init; } = [];

    public IReadOnlyList<Dictionary<string, string>> Hooks { get; init; } = [];

    public IReadOnlyList<Dictionary<string, string>> Breathers { get; init; } = [];

    public IReadOnlyList<Dictionary<string, string>> Conclusions { get; init; } = [];

    /// <summary>By Rank: the party's budget for a first contract and the conclusion's bonus.</summary>
    public Dictionary<string, RankBudget> Ranks { get; init; } = [];

    public IReadOnlyList<string> Packs { get; init; } = [];
}

public sealed record RankBudget(int StartingGold, int StartingXp, int Bonus, int PartySize = 4);

/// <summary>
/// The generated crawl (crawl-spec C5): a template (hook, entry, breather, setback, climax, conclusion), modules drawn
/// under constraints (Loot Level rising, one setting, no family twice, a key before its lock), a thread, and a seed:
/// the same seed gives the same contract. What it makes is an ordinary <c>kind: crawl</c> scenario.
/// </summary>
public sealed class ContractGenerator(Func<IReadOnlyList<string>> roots, ILogger<ContractGenerator>? logger = null)
{
    public ContractGenerator(ContentRoots roots, ILogger<ContractGenerator>? logger = null)
        : this(() => roots.All, logger)
    {
    }

    public const string AnySetting = "any";

    /// <summary>The ids of the generated contracts: "generated:scenario/crawl-&lt;rank&gt;-&lt;seed&gt;" (a scenario id like any other).</summary>
    public const string IdPrefix = "generated:scenario/crawl-";

    public const string Directory = "crawl-modules";

    public const string LibraryFile = "library.json";

    private static readonly string[] Levels = ["mundane", "common", "uncommon", "rare", "legendary"];

    /// <summary>The template by length: the cases between the hook and the conclusion.</summary>
    private static readonly string[][] Shapes =
    [
        ["entry", "breather", "climax"],
        ["entry", "breather", "setback", "climax"],
        ["entry", "breather", "setback", "breather", "climax"],
    ];

    private (string Signature, CrawlLibrary Library, IReadOnlyList<CrawlModule> Modules)? _read;

    public static string IdOf(int rank, int seed) => $"{IdPrefix}{rank.ToString(CultureInfo.InvariantCulture)}-{seed.ToString(CultureInfo.InvariantCulture)}";

    public static bool TryParse(string id, out int rank, out int seed)
    {
        rank = seed = 0;
        if (!id.StartsWith(IdPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = id[IdPrefix.Length..].Split('-');
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out rank)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out seed)
            && rank is >= 1 and <= 7;
    }

    /// <summary>The modules and the library of every content root (read again when a file changes).</summary>
    public async Task<(CrawlLibrary Library, IReadOnlyList<CrawlModule> Modules)> ReadAsync(CancellationToken cancellationToken)
    {
        var files = roots().Select(r => Path.Combine(r, Directory)).Where(System.IO.Directory.Exists)
            .SelectMany(d => System.IO.Directory.EnumerateFiles(d, "*.json")).Order(StringComparer.Ordinal).ToList();
        var signature = string.Join('|', files.Select(f => $"{f}:{File.GetLastWriteTimeUtc(f).Ticks}"));
        if (_read is { } read && read.Signature == signature)
        {
            return (read.Library, read.Modules);
        }

        var library = new CrawlLibrary();
        var modules = new List<CrawlModule>();
        foreach (var file in files)
        {
            try
            {
                await using var stream = File.OpenRead(file);
                if (Path.GetFileName(file) == LibraryFile)
                {
                    var more = await JsonSerializer.DeserializeAsync<CrawlLibrary>(stream, JsonDefaults.Options, cancellationToken) ?? new CrawlLibrary();
                    library = Merge(library, more);
                }
                else if (await JsonSerializer.DeserializeAsync<CrawlModule>(stream, JsonDefaults.Options, cancellationToken) is { } module)
                {
                    modules.Add(module);
                }
            }
            catch (JsonException e)
            {
                logger?.LogWarning("Crawl module skipped: {File}: {Problem}", file, e.Message);
            }
        }

        _read = (signature, library, modules);
        return (library, modules);
    }

    private static CrawlLibrary Merge(CrawlLibrary a, CrawlLibrary b) => new()
    {
        Patrons = [.. a.Patrons, .. b.Patrons],
        Targets = [.. a.Targets, .. b.Targets],
        Titles = [.. a.Titles, .. b.Titles],
        Hooks = [.. a.Hooks, .. b.Hooks],
        Breathers = [.. a.Breathers, .. b.Breathers],
        Conclusions = [.. a.Conclusions, .. b.Conclusions],
        Ranks = a.Ranks.Concat(b.Ranks).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Last().Value),
        Packs = [.. a.Packs.Union(b.Packs)],
    };

    public async Task<Scenario?> GenerateAsync(int rank, int seed, CancellationToken cancellationToken)
    {
        var (library, modules) = await ReadAsync(cancellationToken);
        return Generate(library, modules, rank, seed);
    }

    /// <summary>The contract of a seed, or null when the modules cannot make one at this Rank.</summary>
    public static Scenario? Generate(CrawlLibrary library, IReadOnlyList<CrawlModule> modules, int rank, int seed)
    {
        if (library.Patrons.Count == 0 || library.Targets.Count == 0 || !library.Ranks.TryGetValue(rank.ToString(CultureInfo.InvariantCulture), out var budget))
        {
            return null;
        }

        var random = new Random(seed);
        var level = Array.IndexOf(Levels, CompanyContract.LootLevelOfRank(rank));
        var longest = random.Next(Shapes.Length);
        var settings = modules.Select(m => m.Setting).Where(s => s != AnySetting).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(s => (Setting: s, Key: random.Next())).OrderBy(x => x.Key).Select(x => x.Setting).Append(AnySetting).ToList();
        var order = modules.Select(m => (Module: m, Key: random.Next())).OrderBy(x => x.Key).Select(x => x.Module).ToList();
        var patron = library.Patrons[random.Next(library.Patrons.Count)];
        var target = library.Targets[random.Next(library.Targets.Count)];
        var pick = (IReadOnlyList<Dictionary<string, string>> texts) => texts.Count == 0 ? null : texts[random.Next(texts.Count)];
        var (title, hook, breather, conclusion) = (pick(library.Titles), pick(library.Hooks), pick(library.Breathers), pick(library.Conclusions));

        // The longest shape the modules allow, then shorter ones
        for (var length = longest; length >= 0; length--)
        {
            var roles = Shapes[length].Where(r => r != "breather").ToList();
            // Loot Level rising: the entry one below the Rank's if modules allow it, else all at the Rank's
            var rising = roles.Select((_, i) => Levels[i == 0 && roles.Count > 2 ? Math.Max(0, level - 1) : level]).ToList();
            var flat = roles.Select(_ => Levels[level]).ToList();
            foreach (var (levels, setting) in new[] { rising, flat }.Distinct(new LevelsComparer()).SelectMany(l => settings.Select(s => (l, s))))
            {
                var chosen = new List<CrawlModule>();
                if (Choose(order, roles, levels, setting, chosen))
                {
                    var json = Build(rank, seed, budget, Shapes[length], chosen, levels, title, hook, breather, conclusion, library);
                    Thread(json, patron, target);
                    // A title that begins with the target ("a stolen ledger") takes a capital
                    foreach (var (key, value) in json["title"]!.AsObject().ToList())
                    {
                        var said = value!.GetValue<string>();
                        json["title"]![key] = said.Length == 0 ? said : char.ToUpper(said[0], CultureInfo.InvariantCulture) + said[1..];
                    }

                    return json.Deserialize<Scenario>(JsonDefaults.Options);
                }
            }
        }

        return null;
    }

    /// <summary>Backtracking over the modules in the seed's order: role, setting, Loot Level, no family twice, keys first.</summary>
    private static bool Choose(List<CrawlModule> order, List<string> roles, List<string> levels, string setting, List<CrawlModule> chosen)
    {
        var index = chosen.Count;
        if (index == roles.Count)
        {
            return true;
        }

        var families = chosen.SelectMany(m => m.Families).ToHashSet(StringComparer.Ordinal);
        var keys = chosen.SelectMany(m => m.Gives).ToHashSet(StringComparer.Ordinal);
        foreach (var module in order)
        {
            if (chosen.Contains(module) || !module.Roles.Contains(roles[index])
                || (module.Setting != AnySetting && module.Setting != setting && setting != AnySetting)
                || (setting == AnySetting && module.Setting != AnySetting)
                || !module.LootLevels.Contains(levels[index])
                || module.Families.Any(families.Contains)
                || !module.Needs.All(keys.Contains))
            {
                continue;
            }

            chosen.Add(module);
            if (Choose(order, roles, levels, setting, chosen))
            {
                return true;
            }

            chosen.RemoveAt(chosen.Count - 1);
        }

        return false;
    }

    private static JsonObject Text(Dictionary<string, string>? text, string en, string fr) =>
        text is null ? new JsonObject { ["en"] = en, ["fr"] = fr } : new JsonObject(text.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value)));

    private static JsonNode? Copy(LocalizedText? text) => text is null ? null : new JsonObject(text.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value)));

    private static JsonObject Build(int rank, int seed, RankBudget budget, string[] shape, List<CrawlModule> modules, List<string> levels,
        Dictionary<string, string>? title, Dictionary<string, string>? hook, Dictionary<string, string>? breather, Dictionary<string, string>? conclusion,
        CrawlLibrary library)
    {
        var tiers = new JsonArray(Levels.Take(Array.IndexOf(Levels, CompanyContract.LootLevelOfRank(rank)) + 1).Select(l => (JsonNode?)l).ToArray());
        var nodes = new JsonArray();
        var ids = new List<string>();
        var encounter = 0;
        for (var i = 0; i < shape.Length; i++)
        {
            ids.Add(shape[i] == "breather" ? $"breather-{i}" : $"encounter-{++encounter}");
        }

        nodes.Add(new JsonObject
        {
            ["id"] = "hook",
            ["type"] = "scene",
            ["name"] = Text(null, "The contract", "Le contrat"),
            ["narrative"] = Text(hook, "{patron} posts a contract at the Vanguard's office: {target}.", "{patron} dépose un contrat au bureau du Vanguard : {target}."),
            ["next"] = Intro(0),
        });

        string Intro(int index) => shape[index] == "breather" ? ids[index] : $"{ids[index]}-intro";
        string After(int index) => index + 1 < shape.Length ? Intro(index + 1) : "conclusion";

        var m = 0;
        for (var i = 0; i < shape.Length; i++)
        {
            if (shape[i] == "breather")
            {
                nodes.Add(new JsonObject
                {
                    ["id"] = ids[i],
                    ["type"] = "storyRound",
                    ["name"] = Text(null, "A breather", "Une halte"),
                    ["narrative"] = Text(breather, "The party catches its breath before pushing on.", "Le groupe reprend son souffle avant de repartir."),
                    ["ventureForth"] = new JsonArray(new JsonObject { ["node"] = After(i), ["label"] = Text(null, "Push on", "Repartir") }),
                });
                continue;
            }

            var module = modules[m];
            var level = levels[m++];
            nodes.Add(new JsonObject
            {
                ["id"] = $"{ids[i]}-intro",
                ["type"] = "scene",
                ["name"] = Copy(module.Name),
                ["narrative"] = Copy(module.Intro),
                ["next"] = ids[i],
            });
            var node = (JsonObject)module.Encounter.DeepClone();
            node["id"] = ids[i];
            node["type"] = "encounter";
            node["lootLevel"] = level;
            node["name"] ??= Copy(module.Name);
            var hasFallback = false;
            foreach (var end in node["endConditions"]?.AsArray().OfType<JsonObject>() ?? [])
            {
                var kind = end["kind"]?.GetValue<string>();
                if (kind == "lose")
                {
                    end["next"] = CompanySettler.Defeat;
                }
                else if (end["fallback"]?.GetValue<bool>() == true)
                {
                    end.Remove("fallback");
                    end["next"] = $"{ids[i]}-fallback";
                    hasFallback = true;
                }
                else
                {
                    end["next"] = After(i);
                }
            }

            nodes.Add(node);
            if (hasFallback)
            {
                nodes.Add(new JsonObject
                {
                    ["id"] = $"{ids[i]}-fallback",
                    ["type"] = "scene",
                    ["name"] = Copy(module.Name),
                    ["narrative"] = Copy(module.Fallback) ?? Text(null, "The party gets through, not the way it meant to.", "Le groupe passe, mais pas comme il l'entendait."),
                    ["next"] = After(i),
                });
            }
        }

        nodes.Add(new JsonObject
        {
            ["id"] = "conclusion",
            ["type"] = "scene",
            ["name"] = Text(null, "Conclusion", "Conclusion"),
            ["narrative"] = Text(conclusion, "{patron} pays the Vanguard's due: {target}, done.", "{patron} paie ce qu'il doit au Vanguard : {target}, c'est fait."),
            ["mechanics"] = new JsonArray(new JsonObject { ["do"] = "gainGold", ["amount"] = budget.Bonus }),
            ["next"] = CompanySettler.Victory,
        });

        return new JsonObject
        {
            ["schemaVersion"] = 1,
            ["id"] = IdOf(rank, seed),
            ["title"] = Text(title, "{target}", "{target}"),
            ["kind"] = "crawl",
            ["rank"] = rank,
            ["packs"] = new JsonArray(library.Packs.Union(modules.SelectMany(x => x.Packs)).Distinct().Select(p => (JsonNode?)p).ToArray()),
            ["party"] = new JsonObject
            {
                ["size"] = budget.PartySize,
                ["minSize"] = 1,
                ["startingGold"] = budget.StartingGold,
                ["startingXp"] = budget.StartingXp,
                ["start"] = new JsonObject { ["items"] = new JsonObject { ["tiers"] = tiers.DeepClone() } },
            },
            ["store"] = new JsonObject
            {
                ["items"] = new JsonArray(new JsonObject { ["tiers"] = tiers }),
                ["upgrades"] = true,
                ["unique"] = new JsonObject { ["tier"] = CompanyContract.LootLevelOfRank(rank), ["count"] = 1 },
            },
            ["start"] = "hook",
            ["nodes"] = nodes,
        };
    }

    /// <summary>The thread: {patron} and {target} in every text, in each text's own language.</summary>
    private static void Thread(JsonNode? node, Dictionary<string, string> patron, Dictionary<string, string> target, string language = "en")
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj.ToList())
                {
                    if (value is JsonValue v && v.TryGetValue<string>(out var text) && text.Contains('{'))
                    {
                        var lang = key is "en" or "fr" ? key : language;
                        obj[key] = text.Replace("{patron}", Say(patron, lang), StringComparison.Ordinal).Replace("{target}", Say(target, lang), StringComparison.Ordinal);
                    }
                    else
                    {
                        Thread(value, patron, target, language);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Thread(item, patron, target, language);
                }

                break;
        }
    }

    private static string Say(Dictionary<string, string> text, string language) =>
        text.TryGetValue(language, out var said) ? said : text.GetValueOrDefault("en") ?? text.Values.FirstOrDefault() ?? "";
}

internal sealed class LevelsComparer : IEqualityComparer<List<string>>
{
    public bool Equals(List<string>? x, List<string>? y) => x is not null && y is not null && x.SequenceEqual(y);

    public int GetHashCode(List<string> obj) => string.Join(',', obj).GetHashCode(StringComparison.Ordinal);
}

/// <summary>The content store, with the generated contracts readable by their id (the rest goes to the files).</summary>
public sealed class GeneratingContentStore(JsonContentStore files, ContractGenerator generator) : IContentStore
{
    public Task<IReadOnlyList<Pack>> GetPacksAsync(CancellationToken cancellationToken) => files.GetPacksAsync(cancellationToken);

    public Task<IReadOnlyList<ScenarioSummary>> ListScenariosAsync(CancellationToken cancellationToken) => files.ListScenariosAsync(cancellationToken);

    public Task<Scenario?> GetScenarioAsync(string id, CancellationToken cancellationToken) =>
        ContractGenerator.TryParse(id, out var rank, out var seed) ? generator.GenerateAsync(rank, seed, cancellationToken) : files.GetScenarioAsync(id, cancellationToken);

    public Task SaveScenarioAsync(Scenario scenario, CancellationToken cancellationToken) => files.SaveScenarioAsync(scenario, cancellationToken);

    public Task<bool> DeleteScenarioAsync(string id, CancellationToken cancellationToken) => files.DeleteScenarioAsync(id, cancellationToken);

    public void Invalidate() => files.Invalidate();
}

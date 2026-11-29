using System.Text.Json.Nodes;

namespace Taleweaver.UnitTests.Content;

/// <summary>
/// Saving a scenario of the packs, as the editing of official scenarios does, rewrites its files: read then saved
/// unchanged, each one must come back byte for byte the same: no field lost to the model, nothing added, its layout kept.
/// </summary>
public class OfficialRoundTripTests
{
    [ContentFact]
    public async Task SaveScenarioAsync_EveryOfficialScenarioUnchanged_RewritesTheSameJson()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = Directory.CreateTempSubdirectory("taleweaver-roundtrip-").FullName;
        try
        {
            var source = Path.Combine(RepositoryContent.Root, "scenarios");
            CopyDirectory(source, Path.Combine(root, "scenarios"));
            var store = RepositoryContent.CreateStore(root);

            foreach (var summary in (await store.ListScenariosAsync(cancellationToken)).Where(s => !s.Editable))
            {
                var scenario = await store.GetScenarioAsync(summary.Id, cancellationToken);
                await store.SaveScenarioAsync(scenario!, cancellationToken);
            }

            var differences = new List<string>();
            foreach (var original in Directory.EnumerateFiles(source, "*.json", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, original);
                if (relative.StartsWith("homebrew", StringComparison.Ordinal))
                {
                    continue;
                }

                var copy = Path.Combine(root, "scenarios", relative);
                if (!File.Exists(copy))
                {
                    differences.Add($"{relative}: removed");
                    continue;
                }

                var beforeText = await File.ReadAllTextAsync(original, cancellationToken);
                var afterText = await File.ReadAllTextAsync(copy, cancellationToken);
                var found = Diff(JsonNode.Parse(beforeText), JsonNode.Parse(afterText), "$").Take(5).Select(d => $"{relative}: {d}").ToList();
                differences.AddRange(found);
                if (found.Count == 0 && beforeText != afterText)
                {
                    differences.Add($"{relative}: layout, from line {FirstDifferentLine(beforeText, afterText)}");
                }
            }

            differences.Should().BeEmpty(string.Join(Environment.NewLine, differences));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static IEnumerable<string> Diff(JsonNode? before, JsonNode? after, string path)
    {
        switch (before, after)
        {
            case (JsonObject a, JsonObject b):
                foreach (var key in a.Select(p => p.Key).Union(b.Select(p => p.Key)))
                {
                    if (!a.ContainsKey(key))
                    {
                        yield return $"{path}.{key} added";
                    }
                    else if (!b.ContainsKey(key))
                    {
                        // An empty list or a null is not written: it means the same as no field
                        if (a[key] is null or JsonArray { Count: 0 } or JsonObject { Count: 0 })
                        {
                            continue;
                        }

                        yield return $"{path}.{key} lost";
                    }
                    else
                    {
                        foreach (var d in Diff(a[key], b[key], $"{path}.{key}"))
                        {
                            yield return d;
                        }
                    }
                }

                break;
            case (JsonArray a, JsonArray b) when a.Count == b.Count:
                for (var i = 0; i < a.Count; i++)
                {
                    foreach (var d in Diff(a[i], b[i], $"{path}[{i}]"))
                    {
                        yield return d;
                    }
                }

                break;
            default:
                if (!JsonNode.DeepEquals(before, after))
                {
                    yield return $"{path}: {Short(before)} → {Short(after)}";
                }

                break;
        }
    }

    private static string FirstDifferentLine(string before, string after)
    {
        var a = before.Split('\n');
        var b = after.Split('\n');
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length ? a[i] : "<end>";
            var y = i < b.Length ? b[i] : "<end>";
            if (x != y)
            {
                var at = 0;
                while (at < Math.Min(x.Length, y.Length) && x[at] == y[at])
                {
                    at++;
                }

                var from = Math.Max(0, at - 15);
                return $"{i + 1}: …{x[from..Math.Min(x.Length, at + 25)]}… → …{y[from..Math.Min(y.Length, at + 25)]}…";
            }
        }

        return "?";
    }

    private static string Short(JsonNode? node)
    {
        var text = node?.ToJsonString() ?? "null";
        return text.Length > 60 ? text[..60] + "…" : text;
    }

    private static void CopyDirectory(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}

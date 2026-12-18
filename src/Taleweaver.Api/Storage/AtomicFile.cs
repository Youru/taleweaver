using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Taleweaver.Api.Common;

namespace Taleweaver.Api.Storage;

/// <summary>Writes a file through a temporary file and a rename, so that a crash never leaves it half written.</summary>
internal static partial class AtomicFile
{
    private const int Attempts = 20;

    /// <summary>One writer at a time per file: two renames onto the same file refuse each other on Windows.</summary>
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Writers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Opens a file that another request may be replacing: it never stands in the way of the rename, and waits its turn
    /// when Windows refuses the opening during it.
    /// </summary>
    public static async Task<FileStream> OpenReadAsync(string path, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
            }
            catch (Exception e) when (attempt < Attempts && IsBusy(e))
            {
                await Task.Delay(attempt * 10, cancellationToken);
            }
        }
    }

    /// <summary>On Windows, a file open elsewhere (a list of the games, an antivirus, a backup) refuses to be replaced: tried again for about two seconds.</summary>
    private static async Task ReplaceAsync(string temporary, string path, CancellationToken cancellationToken)
    {
        var writer = Writers.GetOrAdd(Path.GetFullPath(path), _ => new SemaphoreSlim(1, 1));
        await writer.WaitAsync(cancellationToken);
        try
        {
            await MoveAsync(temporary, path, cancellationToken);
        }
        finally
        {
            writer.Release();
        }
    }

    private static async Task MoveAsync(string temporary, string path, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, path, overwrite: true);
                return;
            }
            catch (Exception e) when (attempt < Attempts && IsBusy(e))
            {
                await Task.Delay(attempt * 10, cancellationToken);
            }
        }
    }

    private static bool IsBusy(Exception e) =>
        e is UnauthorizedAccessException or IOException and not (FileNotFoundException or DirectoryNotFoundException or PathTooLongException);

    public static async Task WriteJsonAsync<T>(string path, T value, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(temporary))
            {
                await JsonSerializer.SerializeAsync(stream, value, JsonDefaults.FileOptions, cancellationToken);
            }

            await ReplaceAsync(temporary, path, cancellationToken);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// Writes a content file (a scenario) over an existing one in its own layout: the order of its fields, its
    /// indentation, its line ends, and the empty fields it wrote out (an empty list, a null, a false) that the
    /// model leaves out. Saved unchanged, a hand-written file stays byte for byte the same, so that a diff shows
    /// only what was edited. A new file is written as <see cref="WriteJsonAsync{T}"/> does.
    /// </summary>
    public static async Task WriteJsonKeepingLayoutAsync<T>(string path, T value, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            await WriteJsonAsync(path, value, cancellationToken);
            return;
        }

        string text;
        await using (var stream = await OpenReadAsync(path, cancellationToken))
        using (var reader = new StreamReader(stream))
        {
            text = await reader.ReadToEndAsync(cancellationToken);
        }
        JsonNode? original;
        try
        {
            original = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException)
        {
            await WriteJsonAsync(path, value, cancellationToken);
            return;
        }

        var fresh = Arrange(JsonSerializer.SerializeToNode(value, JsonDefaults.FileOptions), original);
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var options = new JsonSerializerOptions(JsonDefaults.FileOptions)
        {
            IndentSize = IndentOf(text),
            NewLine = newLine,
        };
        var output = Unescape(fresh?.ToJsonString(options) ?? "null", text);
        if (text.EndsWith('\n'))
        {
            output += newLine;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, output, new UTF8Encoding(text.StartsWith('﻿')), cancellationToken);
            await ReplaceAsync(temporary, path, cancellationToken);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>The fresh tree in the order of the original's fields, with the original's empty fields put back.</summary>
    private static JsonNode? Arrange(JsonNode? fresh, JsonNode? original)
    {
        switch (fresh, original)
        {
            case (JsonObject f, JsonObject o):
            {
                var result = new JsonObject();
                foreach (var (key, value) in o)
                {
                    if (f.TryGetPropertyValue(key, out var newValue))
                    {
                        result[key] = Arrange(newValue?.DeepClone(), value);
                    }
                    else if (IsEmpty(value))
                    {
                        result[key] = value?.DeepClone();
                    }
                }

                foreach (var (key, value) in f)
                {
                    if (!o.ContainsKey(key))
                    {
                        result[key] = value?.DeepClone();
                    }
                }

                return result;
            }

            case (JsonArray f, JsonArray o):
            {
                var result = new JsonArray();
                for (var i = 0; i < f.Count; i++)
                {
                    result.Add(i < o.Count ? Arrange(f[i]?.DeepClone(), o[i]) : f[i]?.DeepClone());
                }

                return result;
            }

            default:
                return fresh;
        }
    }

    /// <summary>
    /// The characters the encoder escapes though a file may hold them as they are (a no-break space before « : »),
    /// written back as they are, unless the original file wrote that very escape.
    /// </summary>
    private static string Unescape(string json, string original) =>
        Escape().Replace(json, m =>
        {
            if (m.Groups[1].Length % 2 == 1 || original.Contains(m.Groups[2].Value, StringComparison.OrdinalIgnoreCase))
            {
                return m.Value;
            }

            // A run of escapes, so that the two halves of an emoji come back together
            var chars = m.Groups[2].Value.Split(@"\u", StringSplitOptions.RemoveEmptyEntries)
                .Select(hex => (char)Convert.ToInt32(hex, 16))
                .ToArray();
            var text = new string(chars);
            var whole = !text.Any(c => char.IsControl(c) || c is '"' or '\\') && !HasLoneSurrogate(chars);
            return whole ? m.Groups[1].Value + text : m.Value;
        });

    private static bool HasLoneSurrogate(char[] chars)
    {
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsHighSurrogate(chars[i]) && i + 1 < chars.Length && char.IsLowSurrogate(chars[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(chars[i]))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"(\\*)((?:\\u[0-9A-Fa-f]{4})+)")]
    private static partial Regex Escape();

    private static bool IsEmpty(JsonNode? node) =>
        node is null or JsonArray { Count: 0 } or JsonObject { Count: 0 }
        || (node is JsonValue v && v.GetValueKind() == JsonValueKind.False);

    /// <summary>The indentation of the file: the spaces before its first indented line (2 when none).</summary>
    private static int IndentOf(string text)
    {
        foreach (var line in text.Split('\n').Skip(1))
        {
            var spaces = line.Length - line.TrimStart(' ').Length;
            if (spaces > 0)
            {
                return spaces;
            }
        }

        return 2;
    }
}

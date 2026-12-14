// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;

namespace Reika.Settings.Files;

/// <summary>
/// The user's <c>~/.config/locale.conf</c> (<c>locale.conf(5)</c>), which
/// <c>reika-session</c> reads at login: when it is there, it decides every
/// locale variable. A change keeps the file's other lines; a file left
/// without a value is removed, since an empty one would unset the language.
/// </summary>
sealed class LocaleFile(string path)
{
    /// <summary>What the Formats setting writes: how programs show dates, numbers, money, and sizes.</summary>
    public static readonly string[] FormatNames = ["LC_TIME", "LC_NUMERIC", "LC_MONETARY", "LC_MEASUREMENT", "LC_PAPER"];

    const string Header = "# The language of Reika's session, read at each login (locale.conf(5)).\n# Written by Reika's settings; other lines are kept.\n";

    public string Path { get; } = path;

    /// <summary>The file's values, as the session reads them.</summary>
    public IReadOnlyDictionary<string, string> Read()
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        foreach (var line in Lines())
        {
            if (Parse(line) is { } pair && pair.Value.Length > 0)
                values[pair.Name] = pair.Value;
        }
        return values;
    }

    /// <summary>Sets each value, or removes it for null.</summary>
    public void Set(IReadOnlyDictionary<string, string?> changes)
    {
        var exists = File.Exists(Path);
        List<string> lines = exists ? [.. Lines()] : [.. Header.TrimEnd('\n').Split('\n')];
        HashSet<string> done = new(StringComparer.Ordinal);
        for (var i = 0; i < lines.Count; i++)
        {
            if (Parse(lines[i]) is not { } pair || !changes.TryGetValue(pair.Name, out var value))
                continue;
            if (value is null || !done.Add(pair.Name))
            {
                lines.RemoveAt(i--);
                continue;
            }
            lines[i] = $"{pair.Name}={value}";
        }
        foreach (var (name, value) in changes)
        {
            if (value is not null && !done.Contains(name))
                lines.Add($"{name}={value}");
        }
        if (!lines.Any(l => Parse(l) is { Value.Length: > 0 }))
        {
            if (exists)
                File.Delete(Path);
            return;
        }
        ConfigFiles.WriteAtomic(Path, string.Join('\n', lines) + "\n");
    }

    IEnumerable<string> Lines()
    {
        string text;
        try
        {
            text = File.ReadAllText(Path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        var lines = text.Split('\n');
        return lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    /// <summary>A <c>NAME=value</c> line, as the session reads it (<c>export</c> and quotes allowed).</summary>
    static (string Name, string Value)? Parse(string line)
    {
        var text = line.Trim();
        if (text.Length == 0 || text.StartsWith('#'))
            return null;
        if (text.StartsWith("export ", StringComparison.Ordinal))
            text = text[7..].TrimStart();
        var at = text.IndexOf('=');
        if (at <= 0)
            return null;
        var value = text[(at + 1)..].Trim();
        foreach (var quote in new[] { '"', '\'' })
        {
            if (value.Length >= 2 && value[0] == quote && value[^1] == quote)
                value = value[1..^1];
        }
        return (text[..at], value);
    }
}

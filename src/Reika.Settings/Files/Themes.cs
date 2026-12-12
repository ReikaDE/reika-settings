// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Desktop;

namespace Reika.Settings.Files;

/// <summary>An installed theme: its folder name (the setting's value) and the name it gives itself.</summary>
sealed record InstalledTheme(string Id, string Name);

/// <summary>The icon and cursor themes installed where programs look for them.</summary>
static class Themes
{
    /// <summary>Folders of themes: <c>~/.icons</c>, then <c>icons</c> in each data folder.</summary>
    static IEnumerable<string> Roots(XdgEnvironment xdg)
        => xdg.AllDataDirs.Select(d => Path.Combine(d, "icons")).Prepend(Path.Combine(xdg.Home, ".icons"));

    /// <summary>Icon themes: a folder with an <c>index.theme</c> that lists directories and is not hidden.</summary>
    public static IReadOnlyList<InstalledTheme> Icons(XdgEnvironment xdg) => Find(xdg, dir =>
    {
        var index = Read(Path.Combine(dir, "index.theme"));
        return index is not null && index.ContainsKey("Directories") && !index.GetValueOrDefault("Hidden", "").Equals("true", StringComparison.OrdinalIgnoreCase)
            ? index.GetValueOrDefault("Name")
            : null;
    });

    /// <summary>Cursor themes: a folder with a <c>cursors</c> folder.</summary>
    public static IReadOnlyList<InstalledTheme> Cursors(XdgEnvironment xdg) => Find(xdg, dir =>
        Directory.Exists(Path.Combine(dir, "cursors"))
            ? Read(Path.Combine(dir, "index.theme"))?.GetValueOrDefault("Name") ?? Path.GetFileName(dir)
            : null);

    static List<InstalledTheme> Find(XdgEnvironment xdg, Func<string, string?> nameOf)
    {
        var found = new Dictionary<string, InstalledTheme>(StringComparer.Ordinal);
        foreach (var root in Roots(xdg))
        {
            if (!Directory.Exists(root))
                continue;
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var id = Path.GetFileName(dir);
                if (found.ContainsKey(id) || id is "default" || id.StartsWith('.'))
                    continue;
                try
                {
                    if (nameOf(dir) is { Length: > 0 } name)
                        found[id] = new InstalledTheme(id, name);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        return [.. found.Values.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The <c>[Icon Theme]</c> group's keys (unlocalized), or null when there is no such file.</summary>
    static Dictionary<string, string>? Read(string path)
    {
        if (!File.Exists(path))
            return null;
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        var inGroup = false;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
            {
                inGroup = line == "[Icon Theme]";
                continue;
            }
            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (inGroup && eq > 0)
                keys.TryAdd(line[..eq].Trim(), line[(eq + 1)..].Trim());
        }
        return keys;
    }
}

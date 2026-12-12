// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Desktop;

namespace Reika.Settings.Files;

/// <summary>Pictures to offer as wallpapers: <c>backgrounds</c> in the data folders, and <c>~/Pictures/Wallpapers</c>.</summary>
static class Pictures
{
    /// <summary>At most this many tiles, so a large folder does not stall the page.</summary>
    public const int Most = 24;

    static readonly string[] Kinds = [".png", ".jpg", ".jpeg", ".webp"];

    public static IReadOnlyList<string> Find(XdgEnvironment xdg)
    {
        var roots = xdg.AllDataDirs.Select(d => Path.Combine(d, "backgrounds"))
            .Append(Path.Combine(xdg.Home, "Pictures", "Wallpapers"));
        var found = new List<string>();
        foreach (var root in roots.Distinct(StringComparer.Ordinal))
        {
            if (!Directory.Exists(root))
                continue;
            try
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
                found.AddRange(Directory.EnumerateFiles(root, "*", options)
                    .Where(f => Kinds.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .Order(StringComparer.Ordinal));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
            if (found.Count >= Most)
                break;
        }
        return [.. found.Take(Most)];
    }
}

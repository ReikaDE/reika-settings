// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;
using Tomlyn.Model;

namespace Reika.Settings.Files;

/// <summary>
/// Changes to some keys of a file that are shown at once but kept only on
/// Apply (M6 decision 8). Before the first change, the user's file is
/// copied into the app's state folder; putting the original back sets
/// those keys as the copy has them, or removes them, and leaves every other
/// key as it is now (the launcher's favorites, for one, may have changed
/// meanwhile). The copy outlives a crash, so the next start puts it back.
/// </summary>
sealed class Preview(SettingsSource source, string folder, IReadOnlyList<(string Table, string Key)> keys)
{
    /// <summary>The copy of the user's file, as it was before the preview.</summary>
    public string CopyPath { get; } = Path.Combine(folder, source.Component + "-" + source.FileName);

    /// <summary>Whether changes are shown that are not kept.</summary>
    public bool Active => File.Exists(CopyPath);

    /// <summary>Copies the user's file before the first change; an empty copy stands for no file.</summary>
    /// <exception cref="IOException">The copy cannot be written.</exception>
    public void Begin()
    {
        if (Active)
            return;
        var user = source.UserPath is { } path && File.Exists(path) ? File.ReadAllText(path) : "";
        Directory.CreateDirectory(folder);
        ConfigFiles.WriteAtomic(CopyPath, user);
    }

    /// <summary>Keeps the changes: the copy goes.</summary>
    public void Keep() => File.Delete(CopyPath);

    /// <summary>Puts the original keys back, then the copy goes. False when there was nothing to put back.</summary>
    /// <exception cref="ConfigException">The user's file has a mistake now.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public bool Restore()
    {
        if (!Active)
            return false;
        TomlTable original;
        try
        {
            original = File.ReadAllText(CopyPath).Length == 0 ? [] : ConfigLoader.ReadFile(CopyPath);
        }
        catch (ConfigException e)
        {
            // A copy that cannot be read cannot be put back: it goes, and the file stays as it is.
            Log.Write($"preview: {CopyPath} cannot be read, left as is: {e.Message}");
            File.Delete(CopyPath);
            return false;
        }
        source.Edit(keys.Select(k => (k.Table, k.Key, Value(original, k.Table, k.Key))));
        File.Delete(CopyPath);
        return true;
    }

    /// <summary>A key's value in the copy as TOML text, or null for none.</summary>
    static string? Value(TomlTable root, string table, string key)
    {
        if (!root.TryGetValue(table, out var t) || t is not TomlTable values || !values.TryGetValue(key, out var value))
            return null;
        return value switch
        {
            string s => ConfigEditor.String(s),
            bool b => ConfigEditor.Bool(b),
            long l => ConfigEditor.Integer(l),
            double d => ConfigEditor.Float(d),
            TomlArray a => ConfigEditor.Array(a.OfType<string>()),
            _ => null,
        };
    }
}

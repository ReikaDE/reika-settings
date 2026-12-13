// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;
using Reika.Settings.Files;

namespace Reika.Settings.Tests;

/// <summary>A test's own settings folders: a system layer and a user layer for the compositor and the shell.</summary>
sealed class Folder : IDisposable
{
    readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("reika-settings-test-");

    public string Root => _root.FullName;

    public string System(string component, string file) => Path.Combine(Root, "system", component, file);

    public string User(string component, string file) => Path.Combine(Root, "user", component, file);

    public ConfigLayers Layers(string component, string file) => new([System(component, file), User(component, file)]);

    public SettingsSource Comp() => Components.Comp(Layers("comp", "config.toml"));

    public SettingsSource Shell() => Components.Shell(Layers("shell", "shell.toml"));

    public SettingsSource Session() => Components.Session(Layers("session", "session.toml"));

    public void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : "";

    public void Dispose() => _root.Delete(recursive: true);
}

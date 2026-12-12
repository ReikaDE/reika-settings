// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;

namespace Reika.Settings.Tests;

public sealed class SettingsSourceTests : IDisposable
{
    readonly Folder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void ValuesComeFromTheUserTheSystemOrTheDefaults()
    {
        _folder.Write(_folder.System("comp", "config.toml"), "version = 1\n[cursor]\nsize = 32\n");
        _folder.Write(_folder.User("comp", "config.toml"), "version = 1\n[appearance]\ntheme = \"smog\"\n");
        using var comp = _folder.Comp();
        Assert.Equal("smog", comp.Get("appearance.theme", "night"));
        Assert.Equal(32L, comp.Get("cursor.size", 0L));
        Assert.True(comp.Get("windows.animations", false));
        Assert.True(comp.IsSet("appearance.theme"));
        Assert.False(comp.IsSet("cursor.size"));
        Assert.True(comp.Writable);
    }

    [Fact]
    public void AChangeGoesIntoTheUsersFileOnly()
    {
        var system = _folder.System("comp", "config.toml");
        _folder.Write(system, "version = 1\n[cursor]\nsize = 32\n");
        using var comp = _folder.Comp();
        comp.Set("cursor", "size", ConfigEditor.Integer(48));
        Assert.Equal(48L, comp.Get("cursor.size", 0L));
        Assert.Equal("version = 1\n\n[cursor]\nsize = 48\n", _folder.Read(_folder.User("comp", "config.toml")));
        Assert.Equal("version = 1\n[cursor]\nsize = 32\n", _folder.Read(system));
        comp.Remove(("cursor", "size"));
        Assert.Equal(32L, comp.Get("cursor.size", 0L));
    }

    [Fact]
    public void AFileWithAMistakeIsReadOnly()
    {
        var user = _folder.User("comp", "config.toml");
        _folder.Write(user, "version = 1\n[appearance]\ntheme = \n");
        using var comp = _folder.Comp();
        Assert.False(comp.Writable);
        Assert.Equal(3, comp.Mistake!.Line);
        // The built-in values show meanwhile, and nothing is written.
        Assert.Equal("night", comp.Get("appearance.theme", ""));
        Assert.Throws<ConfigException>(() => comp.Set("appearance", "theme", ConfigEditor.String("smog")));
        Assert.Equal("version = 1\n[appearance]\ntheme = \n", _folder.Read(user));
        // A wrong type is a mistake too: the compositor refuses it as well.
        _folder.Write(user, "version = 1\n[cursor]\nsize = \"big\"\n");
        comp.Reload();
        Assert.False(comp.Writable);
        _folder.Write(user, "version = 1\n");
        comp.Reload();
        Assert.True(comp.Writable);
    }

    [Fact]
    public async Task AChangeByHandIsSeen()
    {
        var user = _folder.User("shell", "shell.toml");
        _folder.Write(user, "version = 1\n");
        using var shell = _folder.Shell();
        var changed = new TaskCompletionSource();
        shell.Changed += (_, _) => changed.TrySetResult();
        shell.Watch();
        _folder.Write(user, "version = 1\n[icons]\ntheme = \"Papirus\"\n");
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal("Papirus", shell.Get("icons.theme", ""));
    }
}

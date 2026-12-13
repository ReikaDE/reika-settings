// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Desktop;
using Reika.Services.Audio;
using Reika.Services.Power;
using Reika.Settings.Files;

namespace Reika.Settings;

/// <summary>What every page shares: the components' files, where to look for things, and the window's status line.</summary>
sealed class SettingsContext(SettingsSource comp, SettingsSource shell, XdgEnvironment xdg) : IDisposable
{
    /// <summary>The compositor's settings.</summary>
    public SettingsSource Comp { get; } = comp;

    /// <summary>The shell's settings.</summary>
    public SettingsSource Shell { get; } = shell;

    /// <summary>The session's settings: when idle, sleep, and the lid.</summary>
    public SettingsSource Session { get; init; } = Components.Session();

    /// <summary>The XDG folders: icons, cursors, pictures.</summary>
    public XdgEnvironment Xdg { get; } = xdg;

    /// <summary>xkb's layouts and switch keys, read when a page first needs them.</summary>
    public Lazy<XkbCatalog> Xkb { get; init; } = new(() => XkbCatalog.Load());

    /// <summary>The keyboard the compositor uses when its file sets no layout.</summary>
    public Func<KeyboardSetting> KeyboardFallback { get; init; } =
        () => KeyboardSetting.Fallback(Environment.GetEnvironmentVariable, ReadOrNull);

    static string? ReadOrNull(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The compositor's displays, connected when the Displays page first opens; null without Wayland.</summary>
    public Func<IDisplayService?> Displays { get; init; } = DisplayConnection.Connect;

    /// <summary>The audio server, for the Sound page; events come on the UI thread's context.</summary>
    public Func<AudioMixer> Audio { get; init; } = () => new AudioMixer(SynchronizationContext.Current, "Reika Settings");

    /// <summary>UPower, power-profiles-daemon, and logind, for the Power page.</summary>
    public Func<PowerService> Power { get; init; } = () => new PowerService(context: SynchronizationContext.Current);

    /// <summary>sysfs, where the Power page reads what sleep this computer has.</summary>
    public string Sys { get; init; } = "/sys";

    /// <summary>The app's state folder: <c>$XDG_STATE_HOME/reika/settings</c>, where a preview keeps the original.</summary>
    public string StateFolder { get; init; } = Path.Combine(
        Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } state ? state
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state"),
        "reika", "settings");

    /// <summary>Opens another page by its ID; the window sets it.</summary>
    public Action<string>? OpenPage { get; set; }

    /// <summary>Shows a dialog over the window, or closes it (null); the window sets it.</summary>
    public Action<Avalonia.Controls.Control?>? ShowDialog { get; set; }

    /// <summary>A change could not be saved (the reason), or null when the last one was.</summary>
    public event EventHandler<string?>? Problem;

    public void Report(string? problem) => Problem?.Invoke(this, problem);

    public IEnumerable<SettingsSource> All => [Comp, Shell, Session];

    public void Dispose()
    {
        Comp.Dispose();
        Shell.Dispose();
        Session.Dispose();
    }
}

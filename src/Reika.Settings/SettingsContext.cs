// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Reika.Desktop;
using Reika.Services.Accounts;
using Reika.Services.Audio;
using Reika.Services.Bluetooth;
using Reika.Services.Fingerprints;
using Reika.Services.Network;
using Reika.Services.Power;
using Reika.Services.Time;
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

    /// <summary>The language xkb's names are shown in: the app's.</summary>
    public Func<string> XkbLanguage { get; init; } = () => Reika.Localization.Localization.Language;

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

    /// <summary>systemd's timedated, for the Date &amp; time page.</summary>
    public Func<TimeService> Time { get; init; } = () => new TimeService(context: SynchronizationContext.Current);

    /// <summary>accountsservice, for the Users page.</summary>
    public Func<AccountService> Accounts { get; init; } = () => new AccountService(context: SynchronizationContext.Current);

    /// <summary>fprintd, for your fingerprints on the Users page.</summary>
    public Func<FingerprintService> Fingerprints { get; init; } = () => new FingerprintService(context: SynchronizationContext.Current);

    /// <summary>Changes your own password: from the present one to the next.</summary>
    public Func<ReadOnlyMemory<byte>, ReadOnlyMemory<byte>, Task<PasswordOutcome>> ChangePassword { get; init; } = PasswordChange.RunAsync;

    /// <summary>KWallet on the session bus; none unless it is given one.</summary>
    public WalletPassword? Wallet { get; init; }

    /// <summary>Asks for a picture's file, from the control's window.</summary>
    public Func<Control, Task<string?>> ChoosePicture { get; init; } = PictureFile.ChooseAsync;

    /// <summary>Where new users' folders are made.</summary>
    public string HomesFolder { get; init; } = "/home";

    /// <summary>For a file that is needed for a moment: only this user can read what is in it.</summary>
    public string RuntimeFolder { get; init; } = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime ? runtime : Path.GetTempPath();

    /// <summary>How long a change of a network may take: NetworkManager may ask for an administrator's password first.</summary>
    public static readonly TimeSpan NetworkPatience = TimeSpan.FromMinutes(2);

    /// <summary>NetworkManager, for the Network page.</summary>
    public Func<NetworkService> Network { get; init; } = () => new NetworkService(context: SynchronizationContext.Current, callTimeout: NetworkPatience);

    /// <summary>
    /// The kernel's radio switch, for the Bluetooth page: with it, off lasts
    /// over a restart. None unless it is given one, so that no test can turn
    /// off the computer's radios.
    /// </summary>
    public Func<RadioSwitch?> Radios { get; init; } = () => null;

    /// <summary>BlueZ, for the Bluetooth page.</summary>
    public Func<RadioSwitch?, BluetoothService> Bluetooth { get; init; } = radios => new BluetoothService(context: SynchronizationContext.Current, radios: radios);

    /// <summary>The time zone database, whose table has each zone's country.</summary>
    public string ZoneInfo { get; init; } = "/usr/share/zoneinfo";

    /// <summary>sysfs, where the Power page reads what sleep this computer has.</summary>
    public string Sys { get; init; } = "/sys";

    /// <summary>
    /// <c>$XDG_CONFIG_HOME</c>, else <c>~/.config</c>: where the user's
    /// <c>locale.conf</c> and fontconfig rules are, which the Region &amp;
    /// language page writes.
    /// </summary>
    public string ConfigHome { get; init; } =
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } config && Path.IsPathRooted(config) ? config
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

    /// <summary>The installed locales, as <c>locale -a</c> names them (<c>ja_JP.utf8</c>).</summary>
    public Func<IReadOnlyList<string>> Locales { get; init; } = InstalledLocales;

    /// <summary>The app's own environment, which the session gave it: the language now in effect.</summary>
    public Func<string, string?> Variable { get; init; } = Environment.GetEnvironmentVariable;

    /// <summary>Logs out, through the session, which asks programs to close first.</summary>
    public Action LogOut { get; init; } = () => Run("reika-session", "logout");

    static IReadOnlyList<string> InstalledLocales()
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("locale", "-a")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            });
            if (process is null)
                return [];
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.Write($"locales: locale -a: {e.Message}");
            return [];
        }
    }

    static void Run(string program, params string[] args)
    {
        try
        {
            using var _ = System.Diagnostics.Process.Start(program, args);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write($"{program}: {e.Message}");
        }
    }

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

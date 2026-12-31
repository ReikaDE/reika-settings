// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Reika.Desktop;
using Reika.Settings.Files;
using Reika.Settings.Pages;
using Reika.UI;
using Reika.UI.Theme;
using Tmds.DBus.Protocol;
using L = Reika.Localization.Localization;

// A Wayland desktop's settings: Linux only.
[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace Reika.Settings;

/// <summary>
/// Reika's settings app. <c>--page ID</c> opens a page (<c>appearance</c>);
/// when the app runs already, it opens the page there and ends.
/// <c>--theme ID</c> and <c>--language TAG</c> override the settings, and
/// <c>--session-bus ADDRESS</c> names the bus for the one window (the
/// environment's by default; <c>none</c> for no bus). <c>--audio-server
/// ADDRESS</c> (<c>unix:/path/native</c>) and <c>--power-bus ADDRESS</c>
/// stand in for the session's audio server and the system bus, for tests;
/// <c>none</c> for neither.
/// </summary>
public static class Program
{
    /// <summary>Starts the app.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        var page = Option(args, "--page") ?? "";
        var bus = Option(args, "--session-bus") ?? DBusAddress.Session;
        if (bus is "none")
            bus = null;
        if (bus is not null && Instance.AskRunning(bus, page))
        {
            Log.Write($"opened {(page.Length == 0 ? "the window" : page)} in the running app");
            return 0;
        }
        Appearance.Problem += (_, p) => Log.Write($"theme: {p}");
        L.Problem += (_, p) => Log.Write($"localization: {p.Description}");
        if (Option(args, "--language") is { } language)
            L.SetLanguage(language);
        if (Option(args, "--theme") is { } theme)
            Appearance.Override(theme);
        Bus = bus;
        FirstPage = page;
        AudioServer = Option(args, "--audio-server") is { } audio ? audio == "none" ? Nowhere : audio : null;
        PowerBus = Option(args, "--power-bus") is { } power ? power == "none" ? "unix:path=" + Nowhere[5..] : power : null;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    internal static string? Bus { get; private set; }

    internal static string FirstPage { get; private set; } = "";

    /// <summary>A socket that is never there: <c>none</c>'s audio server.</summary>
    const string Nowhere = "unix:/nonexistent/reika-settings";

    internal static string? AudioServer { get; private set; }

    internal static string? PowerBus { get; private set; }

    /// <summary>Also used by Avalonia's designer.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseReika("org.reika.Settings").LogToTrace();

    internal static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }

    /// <summary>Every page, in the sidebar's order within its group.</summary>
    internal static IReadOnlyList<SettingsPage> Pages(SettingsContext context) => [
        new AppearancePage(context), new PanelPage(context), new WindowsPage(context), new DisplaysPage(context), new SoundPage(context), new InputPage(context), new PowerPage(context), new NetworkPage(context), new BluetoothPage(context), new RegionPage(context), new UsersPage(context), new DateTimePage(context),
    ];
}

sealed class App : Application
{
    SettingsContext? _context;
    Instance? _instance;

    public override void Initialize()
    {
        Styles.Add(new ReikaTheme());
        Styles.Add(new SettingsStyles());
        Appearance.Follow();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _context = new SettingsContext(Components.Comp(), Components.Shell(), XdgEnvironment.FromProcess())
            {
                Audio = () => new Reika.Services.Audio.AudioMixer(SynchronizationContext.Current, "Reika Settings", Program.AudioServer),
                Power = () => new Reika.Services.Power.PowerService(Program.PowerBus, SynchronizationContext.Current),
                Network = () => new Reika.Services.Network.NetworkService(Program.PowerBus, SynchronizationContext.Current, SettingsContext.NetworkPatience),
                // With another bus, never the computer's radios.
                Radios = () => Program.PowerBus is null ? new Reika.Services.Network.RadioSwitch(SynchronizationContext.Current) : null,
                Bluetooth = radios => new Reika.Services.Bluetooth.BluetoothService(Program.PowerBus, SynchronizationContext.Current, radios),
                Time = () => new Reika.Services.Time.TimeService(Program.PowerBus, SynchronizationContext.Current),
                Accounts = () => new Reika.Services.Accounts.AccountService(Program.PowerBus, SynchronizationContext.Current),
                Fingerprints = () => new Reika.Services.Fingerprints.FingerprintService(Program.PowerBus, SynchronizationContext.Current),
                Wallet = Program.Bus is { } sessionBus ? new WalletPassword(sessionBus) : null,
            };
            var window = new SettingsWindow(_context, Program.Pages(_context), Program.FirstPage);
            desktop.MainWindow = window;
            desktop.Exit += (_, _) =>
            {
                _instance?.Dispose();
                _context?.Dispose();
            };
            if (Program.Bus is { } bus)
                _ = StartInstanceAsync(bus, window);
        }
        base.OnFrameworkInitializationCompleted();
    }

    async Task StartInstanceAsync(string bus, SettingsWindow window)
    {
        _instance = await Instance.StartAsync(bus, page =>
        {
            Log.Write($"open {(page.Length == 0 ? "the window" : page)}");
            window.Open(page);
            window.Activate();
        });
    }
}

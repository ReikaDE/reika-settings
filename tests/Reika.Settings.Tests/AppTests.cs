// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Reika.Desktop;
using Reika.Services.Accounts;
using Reika.Services.Tests;
using Reika.Settings.Files;
using Reika.Settings.Pages;
using Reika.UI.Controls;
using Reika.UI.Theme;

namespace Reika.Settings.Tests;

/// <summary>Avalonia without a display, with Reika's theme and the app's styles.</summary>
public sealed class HeadlessApp : Application
{
    public override void Initialize()
    {
        // The tests read English text, whatever the machine's language.
        Reika.Localization.Localization.SetLanguage("en-US");
        Styles.Add(new ReikaTheme(ThemeData.BuiltIn));
        Styles.Add(new SettingsStyles());
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<HeadlessApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
}

/// <summary>The window and the Appearance page, writing into a test's own folders.</summary>
public sealed class AppTests : IDisposable
{
    static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)));

    readonly Folder _folder = new();

    public void Dispose() => _folder.Dispose();

    static Task Run(Action action) => Session.Value.Dispatch(action, TestContext.Current.CancellationToken);

    /// <summary>A socket that is never there: no audio server, no system bus.</summary>
    const string Nowhere = "/nonexistent/reika-settings-tests";

    SettingsContext Context(KeyboardSetting? system = null, IDisplayService? displays = null, string? audio = null, string? power = null, string? time = null, string? network = null, string? bluetooth = null, string? accounts = null, string xkbLanguage = "en-US")
    {
        var xdg = new XdgEnvironment { DataHome = Path.Combine(_folder.Root, "data"), DataDirs = [], Home = _folder.Root };
        return new SettingsContext(_folder.Comp(), _folder.Shell(), xdg)
        {
            Session = _folder.Session(),
            // Never the session's audio server or the system bus.
            Audio = () => new Reika.Services.Audio.AudioMixer(SynchronizationContext.Current, "Reika Settings tests", audio ?? "unix:" + Nowhere),
            Power = () => new Reika.Services.Power.PowerService(power ?? "unix:path=" + Nowhere, SynchronizationContext.Current),
            Time = () => new Reika.Services.Time.TimeService(time ?? "unix:path=" + Nowhere, SynchronizationContext.Current),
            Accounts = () => new Reika.Services.Accounts.AccountService(accounts ?? "unix:path=" + Nowhere, SynchronizationContext.Current, uid: You),
            Fingerprints = () => new Reika.Services.Fingerprints.FingerprintService(accounts ?? "unix:path=" + Nowhere, SynchronizationContext.Current),
            // Never the user's password, wallet, or files.
            ChangePassword = (present, next) => _passwd(System.Text.Encoding.UTF8.GetString(present.Span), System.Text.Encoding.UTF8.GetString(next.Span)),
            Wallet = _wallet is null ? null : new WalletPassword(_wallet),
            ChoosePicture = _ => Task.FromResult(_chosen),
            RuntimeFolder = _folder.Root,
            HomesFolder = Path.Combine(_folder.Root, "home"),
            Network = () => new Reika.Services.Network.NetworkService(network ?? "unix:path=" + Nowhere, SynchronizationContext.Current),
            Bluetooth = radios => new Reika.Services.Bluetooth.BluetoothService(bluetooth ?? "unix:path=" + Nowhere, SynchronizationContext.Current, radios),
            Sys = Path.Combine(_folder.Root, "sys"),
            Xkb = new(KeyboardTests.SampleCatalog()),
            XkbLanguage = () => xkbLanguage,
            KeyboardFallback = () => system ?? new KeyboardSetting("us", "", "", ""),
            // Never the session's compositor: a page test that needs displays gives its own.
            Displays = () => displays,
            StateFolder = Path.Combine(_folder.Root, "state", "reika", "settings"),
            // Never the user's locale.conf or fontconfig, nor this machine's locales and session.
            ConfigHome = Path.Combine(_folder.Root, "config"),
            Locales = () => ["C", "C.utf8", "POSIX", "en_US.utf8", "ja_JP.utf8", "de_DE.iso88591"],
            Variable = name => _variables.GetValueOrDefault(name),
            LogOut = () => _loggedOut++,
        };
    }

    Func<string, string, Task<PasswordOutcome>> _passwd = (_, _) => throw new InvalidOperationException("no password is changed");
    string? _wallet;
    string? _chosen;
    readonly Dictionary<string, string> _variables = new() { ["LANG"] = "en_US.UTF-8" };
    int _loggedOut;

    static string Text(Control control) =>
        string.Join(" ", control.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));

    static void Click(Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    static T Named<T>(Control root, string name) where T : Control
        => root.GetLogicalDescendants().OfType<T>().First(c => c.Name == name);

    string CompFile => _folder.Read(_folder.User("comp", "config.toml"));

    string ShellFile => _folder.Read(_folder.User("shell", "shell.toml"));

    string SessionFile => _folder.Read(_folder.User("session", "session.toml"));

    /// <summary>Runs the UI thread's jobs until the condition holds, for events from other threads.</summary>
    static void Until(Func<bool> condition, string what)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(10), $"{what} did not happen in 10 s.");
            Settle();
            Thread.Sleep(20);
        }
    }

    [Fact]
    public Task TheAppearancePageWritesAndResets() => Run(() =>
    {
        using var context = Context();
        var page = new AppearancePage(context);
        var view = page.View;

        Named<Segmented>(view, "Theme").SelectedIndex = 1;
        Assert.Contains("[appearance]\ntheme = \"smog\"", CompFile, StringComparison.Ordinal);
        Named<ToggleSwitch>(view, "ReduceMotion").IsChecked = true;
        Assert.Contains("[windows]\nanimations = false", CompFile, StringComparison.Ordinal);
        Named<Segmented>(view, "CursorSize").SelectedIndex = 2;
        Assert.Contains("[cursor]\nsize = 48", CompFile, StringComparison.Ordinal);

        // The skyline tile, then back.
        var tiles = Named<WrapPanel>(view, "Wallpapers").Children.OfType<Button>().ToList();
        Assert.Contains("current", tiles[0].Classes);

        page.Defaults();
        Assert.Equal("version = 1\n\n[appearance]\n\n[windows]\n\n[cursor]\n", CompFile);
        Assert.Equal(0, Named<Segmented>(view, "Theme").SelectedIndex);
        Assert.False(Named<ToggleSwitch>(view, "ReduceMotion").IsChecked);
    });

    [Fact]
    public Task AFileWithAMistakeLeavesItsSettingsReadOnly() => Run(() =>
    {
        var broken = "version = 1\n[appearance]\ntheme = \n";
        _folder.Write(_folder.User("comp", "config.toml"), broken);
        using var context = Context();
        var window = new SettingsWindow(context, Program.Pages(context), "appearance");
        window.Show();
        try
        {
            var page = window.Current.View;
            Assert.False(Named<Segmented>(page, "Theme").IsEnabled);
            Assert.True(Named<ComboBox>(page, "IconTheme").IsEnabled, "The shell's file is fine.");
            var bar = Named<ChamferBorder>(window, "Mistake-comp");
            var text = bar.GetLogicalDescendants().OfType<TextBlock>().Single().Text!;
            Assert.Contains("config.toml, line 3 has a mistake", text, StringComparison.Ordinal);
            Assert.False(Named<Button>(window, "Defaults").IsEnabled);
            Assert.Equal(broken, CompFile);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task SearchFindsSettingsAndOpensThem() => Run(() =>
    {
        using var context = Context();
        var window = new SettingsWindow(context, Program.Pages(context), null);
        window.Show();
        try
        {
            var search = Named<TextBox>(window, "Search");
            search.Text = "cursor";
            var results = window.GetLogicalDescendants().OfType<Button>().Where(b => b.Classes.Contains("result")).ToList();
            Assert.Equal(2, results.Count);
            Assert.Contains("first", results[0].Classes);

            // A page that was not opened yet.
            search.Text = "speed";
            Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("result"));

            search.Text = "zzzz";
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("result"));

            search.Text = "motion";
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.Equal("", search.Text);
            Assert.Equal("appearance", window.Current.Id);
            Assert.Equal("Settings — Appearance", window.Title);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task OpeningAPageByItsId() => Run(() =>
    {
        using var context = Context();
        var window = new SettingsWindow(context, Program.Pages(context), "nonexistent");
        window.Show();
        try
        {
            Assert.Equal("appearance", window.Current.Id);
            window.Open("");
            Assert.Equal("appearance", window.Current.Id);
            Assert.Contains("current", Named<Button>(window, "Page-appearance").Classes);
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>
    /// In Japanese, layouts have xkb's Japanese names where it has them, and
    /// the picker finds them by those, by the English ones, or by xkb's.
    /// </summary>
    [Fact]
    public Task LayoutNamesAreInThePagesLanguage() => Run(() =>
    {
        using var context = Context(new KeyboardSetting("jp", "", "jp106", ""), xkbLanguage: "ja-JP");
        var view = new InputPage(context).View;
        Assert.Equal("JA 日本語", Text(Named<Border>(view, "Layout-jp")));

        Click(Named<Button>(view, "AddLayout"));
        var search = Named<TextBox>(view, "LayoutSearch");
        var list = Named<StackPanel>(view, "LayoutList");
        Assert.Equal(["EN 英語 (US)", "EN English (US, intl., with dead keys)", "JA 日本語 (かな)"], list.Children.Cast<Control>().Select(Text));
        search.Text = "かな";
        Assert.Equal(["JA 日本語 (かな)"], list.Children.Cast<Control>().Select(Text));
        search.Text = "Kana";
        Assert.Equal(["JA 日本語 (かな)"], list.Children.Cast<Control>().Select(Text));
        search.Text = "english";
        Assert.Equal(2, list.Children.Count);
        search.Text = "us(intl)";
        Assert.Single(list.Children);
    });

    /// <summary>A Japanese keyboard from the system: the first change keeps its model, and a second layout gets a switch key.</summary>
    [Fact]
    public Task LayoutsAreAddedAndRemoved() => Run(() =>
    {
        using var context = Context(new KeyboardSetting("jp", "", "jp106", ""));
        var page = new InputPage(context);
        var view = page.View;
        Assert.Single(Named<WrapPanel>(view, "Layouts").Children.OfType<Border>());
        Assert.Equal("JA Japanese", Text(Named<Border>(view, "Layout-jp")));
        Assert.False(Named<Grid>(view, "SwitchField").IsVisible);

        // The picker: what was typed, then Enter for the first match.
        Click(Named<Button>(view, "AddLayout"));
        Assert.True(Named<StackPanel>(view, "LayoutPicker").IsVisible);
        var search = Named<TextBox>(view, "LayoutSearch");
        Assert.Equal(3, Named<StackPanel>(view, "LayoutList").Children.Count);
        search.Text = "intl";
        Assert.Single(Named<StackPanel>(view, "LayoutList").Children);
        search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.False(Named<StackPanel>(view, "LayoutPicker").IsVisible);
        Assert.Equal("""
            version = 1

            [keyboard]
            layout = "jp,us"
            variant = ",intl"
            model = "jp106"
            options = "grp:win_space_toggle"

            """, CompFile);
        var switchKey = Named<ComboBox>(view, "SwitchKey");
        Assert.True(Named<Grid>(view, "SwitchField").IsVisible);
        Assert.Equal(InputPage.FirstSwitchKey, (string?)((ComboBoxItem)switchKey.SelectedItem!).Tag);

        // Another key, then none: other options would stay.
        switchKey.SelectedIndex = 2;
        Assert.Contains("options = \"grp:alt_shift_toggle\"", CompFile, StringComparison.Ordinal);
        switchKey.SelectedIndex = 0;
        Assert.Contains("options = \"\"", CompFile, StringComparison.Ordinal);

        // Removing the first layout; the last one cannot be removed.
        var remove = Named<Border>(view, "Layout-jp").GetLogicalDescendants().OfType<Button>().Single();
        Click(remove);
        Assert.Contains("layout = \"us\"\nvariant = \"intl\"", CompFile, StringComparison.Ordinal);
        Assert.Empty(Named<Border>(view, "Layout-us(intl)").GetLogicalDescendants().OfType<Button>());

        page.Defaults();
        Assert.Equal("version = 1\n\n[keyboard]\n", CompFile);
        Assert.NotNull(Named<Border>(view, "Layout-jp"));
    });

    [Fact]
    public Task SlidersWriteWhenTheyRest() => Run(() =>
    {
        using var context = Context();
        var page = new InputPage(context);
        var view = page.View;
        Assert.Equal(600, Named<Slider>(view, "RepeatDelay").Value);
        Named<Slider>(view, "RepeatDelay").Value = 400;
        Named<Slider>(view, "MouseSpeed").Value = 0.3;
        Named<Slider>(view, "TouchpadSpeed").Value = -0.5;
        Assert.False(File.Exists(_folder.User("comp", "config.toml")), "Nothing is written while a slider moves.");

        // A file change meanwhile leaves the moved slider alone.
        context.Comp.Set("keyboard", "repeat-rate", "40");
        page.Refresh();
        Assert.Equal(400, Named<Slider>(view, "RepeatDelay").Value);
        Assert.Equal(40, Named<Slider>(view, "RepeatRate").Value);

        page.Flush();
        Assert.Contains("repeat-delay = 400", CompFile, StringComparison.Ordinal);
        Assert.Contains("[mouse]\nspeed = 0.3", CompFile, StringComparison.Ordinal);
        Assert.Contains("[touchpad]\nspeed = -0.5", CompFile, StringComparison.Ordinal);
        Assert.Equal("+0.3", Text((Control)Named<Slider>(view, "MouseSpeed").Parent!).Trim());
    });

    [Fact]
    public Task MouseAndTouchpadSettingsAreWritten() => Run(() =>
    {
        using var context = Context();
        var page = new InputPage(context);
        var view = page.View;
        Named<Segmented>(view, "PrimaryButton").SelectedIndex = 1;
        Named<Segmented>(view, "MouseAcceleration").SelectedIndex = 1;
        Named<ToggleSwitch>(view, "MouseNatural").IsChecked = true;
        Named<ToggleSwitch>(view, "Tap").IsChecked = false;
        Named<Segmented>(view, "TouchpadScroll").SelectedIndex = 1;
        Named<ComboBox>(view, "TouchpadClick").SelectedIndex = 2;
        Named<ToggleSwitch>(view, "WhileTyping").IsChecked = false;
        Named<Segmented>(view, "DesktopSwipe").SelectedIndex = 0;
        Assert.Equal("""
            version = 1

            [mouse]
            left-handed = true
            acceleration = "flat"
            natural-scroll = true

            [touchpad]
            tap = false
            scroll = "edge"
            click = "fingers"
            disable-while-typing = false

            [gestures]
            desktop-swipe = 3

            """, CompFile);
        page.Defaults();
        Assert.False(Named<ToggleSwitch>(view, "MouseNatural").IsChecked);
        Assert.Equal(1, Named<Segmented>(view, "DesktopSwipe").SelectedIndex);
    });
    static void Settle() => Avalonia.Threading.Dispatcher.UIThread.RunJobs();

    /// <summary>A dialog's answer, by name.</summary>
    static Button Action(Control dialog, string name) =>
        ((Panel)((DialogCard)dialog).Actions!).Children.OfType<Button>().First(b => b.Name == name);

    [Fact]
    public Task TheDisplaysPageAppliesATrialAndKeepsIt() => Run(() =>
    {
        var displays = new StandInDisplays(DisplayLayoutTests.TwoMonitors());
        using var context = Context(displays: displays);
        Control? dialog = null;
        context.ShowDialog = d => dialog = d;
        var page = new DisplaysPage(context);
        var view = page.View;
        var footer = page.Footer!;
        Assert.Equal("DP-1 · Ono 27Q · 27″", Named<TextBlock>(view, "DisplayHeading").Text);
        Assert.True(Named<TextBlock>(view, "IsPrimary").IsVisible);
        Assert.False(Named<ToggleSwitch>(view, "DisplayEnabled").IsEnabled);
        Assert.False(Named<Button>(footer, "Apply").IsEnabled);

        // 150 %: the other screen follows the edge, and Apply asks for both.
        Named<Segmented>(view, "DisplayScale").SelectedIndex = 2;
        Assert.Equal(1.5, page.Draft[0].Scale);
        Assert.Equal(1707, page.Draft[1].X);
        Assert.True(Named<Button>(footer, "Apply").IsEnabled);
        Assert.Equal("Not applied yet.", Named<TextBlock>(footer, "DisplaysNote").Text);
        Click(Named<Button>(footer, "Apply"));
        Assert.Single(displays.Asked);
        Assert.Equal(page.Draft, displays.Asked[0]);
        Assert.False(Named<Button>(footer, "Apply").IsEnabled);

        displays.Answer(ApplyOutcome.Trial);
        Settle();
        Assert.NotNull(dialog);
        Assert.Contains("15 s", Text(dialog), StringComparison.Ordinal);
        displays.Use(displays.Asked[0]);
        Click(Action(dialog, "Keep"));
        Assert.Equal(["keep"], displays.Answers);
        displays.End(TrialOutcome.Kept);
        Settle();
        Assert.Null(dialog);
        Assert.Equal(1.5, page.Draft[0].Scale);
        Assert.False(Named<Button>(footer, "Apply").IsEnabled);
        Assert.Equal("Changes to the displays take effect when you apply them.", Named<TextBlock>(footer, "DisplaysNote").Text);
    });

    [Fact]
    public Task ATrialLeftAloneShowsTheLayoutFromBefore() => Run(() =>
    {
        var displays = new StandInDisplays(DisplayLayoutTests.TwoMonitors());
        using var context = Context(displays: displays);
        Control? dialog = null;
        context.ShowDialog = d => dialog = d;
        var page = new DisplaysPage(context);
        var view = page.View;
        var footer = page.Footer!;

        // The second screen: primary, 10 bits.
        var arrangement = Named<DisplayArrangement>(view, "Arrangement");
        arrangement.Selected = "HDMI-A-1";
        Assert.Equal("HDMI-A-1 · Hosaka 24F · 24″", Named<TextBlock>(view, "DisplayHeading").Text);
        Assert.False(((Control)Named<Segmented>(view, "DisplayVrr").Parent!.Parent!).IsVisible, "no adaptive sync");
        Click(Named<Button>(view, "MakePrimary"));
        Named<Segmented>(view, "DisplayBitDepth").SelectedIndex = 1;
        Assert.Equal((false, true, 10), (page.Draft[0].Primary, page.Draft[1].Primary, page.Draft[1].BitDepth));
        // The primary screen can now be turned off.
        arrangement.Selected = "DP-1";
        Assert.True(Named<ToggleSwitch>(view, "DisplayEnabled").IsEnabled);

        Click(Named<Button>(footer, "Apply"));
        displays.Answer(ApplyOutcome.Trial);
        Settle();
        Assert.NotNull(dialog);
        displays.End(TrialOutcome.Expired);
        Settle();
        Assert.Null(dialog);
        Assert.True(DisplayLayout.Same(DisplayLayoutTests.TwoMonitors(), page.Draft));
        Assert.Equal("The display settings from before are back.", Named<TextBlock>(footer, "DisplaysNote").Text);

        // A refused layout keeps the draft, and says so.
        Named<Segmented>(view, "DisplayScale").SelectedIndex = 0;
        Click(Named<Button>(footer, "Apply"));
        displays.Answer(ApplyOutcome.Failed);
        Settle();
        Assert.Null(dialog);
        Assert.Equal(1, page.Draft[0].Scale);
        Assert.Equal("These settings did not work, so nothing changed.", Named<TextBlock>(footer, "DisplaysNote").Text);
        Click(Named<Button>(footer, "Reset"));
        Assert.Equal(1.25, page.Draft[0].Scale);
    });

    [Fact]
    public Task SettingsTheFileFixesAreReadOnly() => Run(() =>
    {
        var monitors = DisplayLayoutTests.TwoMonitors()
            .Select(d => d with { Fixed = DisplaySetting.Scale | DisplaySetting.Primary | DisplaySetting.BitDepth }).ToList();
        var displays = new StandInDisplays(monitors);
        using var context = Context(displays: displays);
        var view = new DisplaysPage(context).View;
        Assert.False(Named<Segmented>(view, "DisplayScale").IsEnabled);
        Assert.False(Named<Segmented>(view, "DisplayBitDepth").IsEnabled);
        Assert.True(Named<Segmented>(view, "DisplayVrr").IsEnabled);
        Assert.True(Named<ComboBox>(view, "DisplayResolution").IsEnabled);
        Assert.True(Named<TextBlock>(view, "DisplayFixed").IsVisible);
        Named<DisplayArrangement>(view, "Arrangement").Selected = "HDMI-A-1";
        Assert.False(Named<Button>(view, "MakePrimary").IsEnabled);
    });

    [Fact]
    public Task NightLightIsWrittenRightAway() => Run(() =>
    {
        using var context = Context(displays: new StandInDisplays(DisplayLayoutTests.TwoMonitors()));
        var page = new DisplaysPage(context);
        var view = page.View;
        var on = Named<ToggleSwitch>(view, "NightLight");
        var schedule = Named<Segmented>(view, "NightLightSchedule");
        var slider = Named<Slider>(view, "NightLightTemperature");
        var from = Named<ComboBox>(view, "NightLightFrom");
        var times = (Control)from.Parent!.Parent!.Parent!;
        Assert.Equal((false, 0, 4000), (on.IsChecked, schedule.SelectedIndex, slider.Value));
        Assert.False(schedule.IsEnabled || slider.IsEnabled, "nothing to choose while it is off");
        Assert.False(times.IsVisible);

        on.IsChecked = true;
        Assert.True(schedule.IsEnabled && slider.IsEnabled);
        slider.Value = 3000;
        Assert.DoesNotContain("temperature", CompFile, StringComparison.Ordinal);
        page.Flush();
        schedule.SelectedIndex = 1;
        Assert.True(times.IsVisible);
        Assert.Equal("20:00", ((ComboBoxItem)from.SelectedItem!).Content);
        from.SelectedIndex = 43;
        Assert.Equal("""
            version = 1

            [night-light]
            enabled = true
            temperature = 3000
            schedule = "times"
            from = "21:30"

            """, CompFile);
        Assert.False(Named<Button>(page.Footer!, "Apply").IsEnabled, "not part of the layout");

        // A time by hand is listed, and the times follow the clock's setting.
        context.Comp.Set("night-light", "to", "\"6:45\"");
        context.Shell.Set("clock", "24-hour", "false");
        page.Refresh();
        var to = Named<ComboBox>(view, "NightLightTo");
        Assert.Equal(49, to.ItemCount);
        Assert.Equal("6:45 AM", ((ComboBoxItem)to.SelectedItem!).Content);
        Assert.Contains("to = \"6:45\"", CompFile, StringComparison.Ordinal);
    });

    [Fact]
    public Task WithoutTheCompositorsPermissionThePageSaysSo() => Run(() =>
    {
        using var context = Context();
        var view = new DisplaysPage(context).View;
        var status = Named<TextBlock>(view, "DisplaysStatus");
        Assert.True(status.IsVisible);
        Assert.Contains("does not let Settings arrange displays", status.Text, StringComparison.Ordinal);
    });

    string PreviewCopy => Path.Combine(_folder.Root, "state", "reika", "settings", "shell-shell.toml");

    [Fact]
    public Task TheWindowBehaviorPageWritesAndResets() => Run(() =>
    {
        using var context = Context();
        var page = new WindowsPage(context);
        var view = page.View;

        // The switcher: its layout is the shell's, which windows it has the compositor's.
        var layout = Named<Segmented>(view, "SwitcherLayout");
        var minimized = Named<ToggleSwitch>(view, "SwitcherMinimized");
        Assert.Equal(0, layout.SelectedIndex);
        Assert.True(minimized.IsChecked);
        layout.SelectedIndex = 2;
        Assert.Contains("[switcher]\nlayout = \"list\"", ShellFile, StringComparison.Ordinal);
        minimized.IsChecked = false;
        Assert.Contains("[switcher]\nminimized = false", CompFile, StringComparison.Ordinal);

        // Title buttons go to the shell, the rest to the compositor.
        var buttons = Named<ComboBox>(view, "TitleButtons");
        Assert.Equal("minimize,maximize,close", ((ComboBoxItem)buttons.SelectedItem!).Tag);
        buttons.SelectedIndex = 3;
        Assert.Contains("[titlebar]\nbuttons = \"close\"", ShellFile, StringComparison.Ordinal);

        var gaps = Named<ToggleSwitch>(view, "Gaps");
        Assert.Equal("Leave 8 px between snapped windows", gaps.Content);
        gaps.IsChecked = false;
        Assert.Contains("[windows]\ngaps = 0", CompFile, StringComparison.Ordinal);
        Named<ToggleSwitch>(view, "Tearing").IsChecked = false;
        Assert.Contains("tearing = false", CompFile, StringComparison.Ordinal);

        // Names, then fewer desktops: names past the count go, as empty ones at the end.
        var count = Named<Segmented>(view, "DesktopCount");
        Assert.Equal(3, count.SelectedIndex);
        Assert.Equal(4, Named<StackPanel>(view, "DesktopNames").Children.Count);
        Named<TextBox>(view, "DesktopName1").Text = "Ops";
        var third = Named<TextBox>(view, "DesktopName3");
        third.Text = " Media ";
        third.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Assert.Contains("[desktops]\ncount = 4\nnames = [\"Ops\", \"\", \"Media\"]", CompFile, StringComparison.Ordinal);
        count.SelectedIndex = 1;
        Assert.Contains("count = 2\nnames = [\"Ops\"]", CompFile, StringComparison.Ordinal);
        Assert.Equal(2, Named<StackPanel>(view, "DesktopNames").Children.Count);
        Assert.Equal("Ops", Named<TextBox>(view, "DesktopName1").Text);

        // A file with more names than desktops: the compositor counts the names.
        _folder.Write(_folder.User("comp", "config.toml"), "version = 1\n[desktops]\ncount = 1\nnames = [\"A\", \"B\", \"C\"]\n");
        context.Comp.Reload();
        page.Refresh();
        Assert.Equal(2, count.SelectedIndex);
        Assert.Equal("C", Named<TextBox>(view, "DesktopName3").Text);

        page.Defaults();
        Assert.DoesNotContain("[desktops]\ncount", CompFile, StringComparison.Ordinal);
        Assert.DoesNotContain("names = [", CompFile, StringComparison.Ordinal);
        Assert.DoesNotContain("buttons", ShellFile, StringComparison.Ordinal);
        Assert.DoesNotContain("layout =", ShellFile, StringComparison.Ordinal);
        Assert.DoesNotContain("minimized", CompFile, StringComparison.Ordinal);
        Assert.Equal(0, layout.SelectedIndex);
        Assert.True(minimized.IsChecked);
        Assert.Equal(0, buttons.SelectedIndex);
    });

    [Fact]
    public Task ThePanelIsPreviewedThenResetOrApplied() => Run(() =>
    {
        _folder.Write(_folder.User("shell", "shell.toml"), "version = 1\n# Mine.\n[panel]\nthickness = 48\n[launcher]\nfavorites = [\"a.desktop\"]\n");
        using var context = Context();
        var page = new PanelPage(context);
        var view = page.View;
        var footer = page.Footer;
        Assert.False(page.Previewing);
        Assert.False(Named<Button>(footer, "Reset").IsEnabled);
        Assert.Equal("Changes preview at once and take effect on Apply.", Named<TextBlock>(footer, "PanelNote").Text);
        Assert.Equal(1, Named<Segmented>(view, "PanelEdge").SelectedIndex);

        // Shown at once: written for the shell, the original kept.
        Named<Segmented>(view, "PanelEdge").SelectedIndex = 0;
        Named<ToggleSwitch>(view, "AutoHide").IsChecked = true;
        Assert.Contains("edge = \"top\"", ShellFile, StringComparison.Ordinal);
        Assert.Contains("auto-hide = true", ShellFile, StringComparison.Ordinal);
        Assert.True(page.Previewing);
        Assert.True(File.Exists(PreviewCopy));
        Assert.Equal("Previewing changes. Apply to keep them.", Named<TextBlock>(footer, "PanelNote").Text);
        Assert.True(Named<Button>(footer, "Apply").IsEnabled);

        // Meanwhile the launcher saves its favorites: Reset keeps them.
        context.Shell.Set("launcher", "favorites", Reika.Config.ConfigEditor.Array(["b.desktop"]));
        Click(Named<Button>(footer, "Reset"));
        Assert.False(page.Previewing);
        Assert.False(File.Exists(PreviewCopy));
        Assert.Equal("version = 1\n# Mine.\n[panel]\nthickness = 48\n[launcher]\nfavorites = [\"b.desktop\"]\n", ShellFile);
        Assert.Equal(1, Named<Segmented>(view, "PanelEdge").SelectedIndex);

        // Applied: kept.
        Named<Segmented>(view, "Grouping").SelectedIndex = 0;
        Assert.Equal("Windows of the same app share one button. Click it to pick a window.", HintOf(view, "Grouping"));
        Click(Named<Button>(footer, "Apply"));
        Assert.False(page.Previewing);
        Assert.False(File.Exists(PreviewCopy));
        Assert.Contains("grouping = \"always\"", ShellFile, StringComparison.Ordinal);
    });

    static string HintOf(Control view, string name) =>
        ((StackPanel)Named<Control>(view, name).Parent!).Children.OfType<TextBlock>().Last().Text!;

    [Fact]
    public Task LeavingAPreviewAsksAndClosingPutsItBack() => Run(() =>
    {
        using var context = Context();
        var window = new SettingsWindow(context, Program.Pages(context), "panel");
        window.Show();
        try
        {
            var page = (PanelPage)window.Current;
            var mark = Named<Border>(window, "Previewing-panel");
            Assert.False(mark.IsVisible);
            Named<Segmented>(page.View, "PanelEdge").SelectedIndex = 2;
            Assert.True(mark.IsVisible);
            Assert.Equal("Previewing changes. Apply to keep them.", Named<TextBlock>(window, "PanelNote").Text);

            // Keep editing: still here.
            Click(Named<Button>(window, "Page-appearance"));
            var dialog = Named<Panel>(window, "Dialog");
            Assert.True(dialog.IsVisible);
            Click(Action(Named<DialogCard>(dialog, "LeaveDialog"), "KeepEditing"));
            Assert.False(dialog.IsVisible);
            Assert.Equal("panel", window.Current.Id);

            // Discard: put back, then the other page.
            Click(Named<Button>(window, "Page-appearance"));
            Click(Action(Named<DialogCard>(dialog, "LeaveDialog"), "Discard"));
            Assert.Equal("appearance", window.Current.Id);
            Assert.DoesNotContain("edge", ShellFile, StringComparison.Ordinal);
            Assert.False(mark.IsVisible);

            // Apply: kept, then the other page.
            window.Open("panel");
            Named<Segmented>(page.View, "PanelEdge").SelectedIndex = 3;
            window.Open("windows");
            Click(Action(Named<DialogCard>(dialog, "LeaveDialog"), "ApplyAndLeave"));
            Assert.Equal("windows", window.Current.Id);
            Assert.Contains("edge = \"right\"", ShellFile, StringComparison.Ordinal);
            Assert.False(File.Exists(PreviewCopy));

            // Closing the window puts a preview back.
            window.Open("panel");
            Named<Segmented>(page.View, "PanelEdge").SelectedIndex = 0;
            Click(Named<Button>(window, "OpenDisplays"));
            Click(Action(Named<DialogCard>(dialog, "LeaveDialog"), "KeepEditing"));
        }
        finally
        {
            window.Close();
        }
        Assert.Contains("edge = \"right\"", ShellFile, StringComparison.Ordinal);
        Assert.False(File.Exists(PreviewCopy));
    });

    [Fact]
    public async Task TheSoundPageSetsTheAudioServer()
    {
        Assert.SkipWhen(!PrivateAudio.Available, "No PipeWire, WirePlumber, or pactl.");
        Assert.SkipWhen(!CoreLimit.AllowsOne(), CoreLimit.Reason);
        await using var audio = await PrivateAudio.StartAsync();
        await audio.AddDevicesAsync();
        audio.Pactl("load-module", "module-null-sink", "sink_name=other_out", "sink_properties=device.description=Headphones");
        audio.Pactl("load-module", "module-null-sink", "sink_name=other_in", "media.class=Audio/Source/Virtual",
            "sink_properties=device.description=Headset");
        string Default(string what) => audio.Pactl("info").Split('\n').First(l => l.StartsWith(what, StringComparison.Ordinal))[what.Length..].Trim();
        await Run(() =>
        {
            using var context = Context(audio: audio.Server);
            var page = new SoundPage(context);
            var view = page.View;
            Until(() => Named<StackPanel>(view, "Outputs").Children.OfType<Button>().Count() == 2, "both outputs");
            Assert.False(Named<TextBlock>(view, "NoAudio").IsVisible);
            Assert.Contains("Speakers", Text(Named<StackPanel>(view, "Outputs")), StringComparison.Ordinal);

            // The output: chosen in the list, as the volume applet does.
            Click(Named<Button>(view, "Output-other_out"));
            Until(() => Default("Default Sink:") == "other_out", "the new default output");
            Until(() => Named<Button>(view, "Output-other_out").Classes.Contains("chosen"), "the list follows");

            // Its volume and balance, once the slider rests.
            Named<Slider>(view, "Volume").Value = 40;
            page.Flush();
            Until(() => audio.Pactl("get-sink-volume", "other_out").Contains("40%", StringComparison.Ordinal), "40 %");
            Named<Slider>(view, "Balance").Value = -100;
            page.Flush();
            Until(() => Text((Control)Named<Slider>(view, "Balance").Parent!).Contains("L 100", StringComparison.Ordinal)
                && audio.Pactl("get-sink-volume", "other_out").Contains("0%", StringComparison.Ordinal), "left only");

            // The microphone and its volume.
            var microphone = Named<ComboBox>(view, "Microphone");
            Assert.Equal(2, microphone.ItemCount);
            microphone.SelectedItem = microphone.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "other_in"));
            Until(() => Default("Default Source:") == "other_in", "the new default input");
            // The page shows the new microphone's level once it has heard of the change.
            audio.Pactl("set-source-volume", "other_in", "80%");
            Until(() => Named<Slider>(view, "InputVolume").Value == 80, "the new microphone's level");
            Named<Slider>(view, "InputVolume").Value = 55;
            page.Flush();
            Until(() => audio.Pactl("get-source-volume", "other_in").Contains("55%", StringComparison.Ordinal), "55 %");

            // Nothing is heard while the page is not on screen.
            Assert.DoesNotContain("Level meter", audio.Pactl("list", "source-outputs"), StringComparison.Ordinal);
            page.Closing();
        });
    }

    [Fact]
    public async Task TheMicrophoneIsHeardOnlyWhileTheSoundPageIsShown()
    {
        Assert.SkipWhen(!PrivateAudio.Available, "No PipeWire, WirePlumber, or pactl.");
        Assert.SkipWhen(!CoreLimit.AllowsOne(), CoreLimit.Reason);
        await using var audio = await PrivateAudio.StartAsync();
        await audio.AddDevicesAsync();
        bool Heard() => audio.Pactl("list", "source-outputs").Contains("Level meter", StringComparison.Ordinal);
        await Run(() =>
        {
            using var context = Context(audio: audio.Server);
            var window = new SettingsWindow(context, Program.Pages(context), "sound");
            window.Show();
            Until(Heard, "the meter");
            Click(Named<Button>(window, "Page-appearance"));
            Until(() => !Heard(), "the meter stopped");
            Click(Named<Button>(window, "Page-sound"));
            Until(Heard, "the meter again");
            window.Close();
            Until(() => !Heard(), "the meter stopped with the window");
        });
    }

    [Fact]
    public Task WithoutAnAudioServerTheSoundPageSaysSo() => Run(() =>
    {
        using var context = Context();
        var page = new SoundPage(context);
        var view = page.View;
        Settle();
        Assert.True(Named<TextBlock>(view, "NoAudio").IsVisible);
        Assert.Equal("Changes apply right away.", ((TextBlock)page.Footer).Text);
        page.Closing();
    });

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.0005, 0)]
    [InlineData(0.01, 7)]
    [InlineData(0.1, 13)]
    [InlineData(1, 20)]
    public void TheMeterIsInDecibels(double peak, int lit) => Assert.Equal(lit, SoundPage.Lit(peak));

    [Fact]
    public async Task TheNetworkPageChangesSavedNetworks()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        var network = await NetworkStandIn.StartAsync(standIns, bus.Address);
        bool? Automatic(string name) => network.Manager.SavedSettings().Single(s => s["connection"]["id"].GetString() == name)["connection"]
            .TryGetValue("autoconnect", out var on) ? on.GetBool() : null;
        await Run(() =>
        {
            using var context = Context(network: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "network");
            window.Show();
            var view = window.Current.View;
            var list = Named<ListBox>(view, "Networks");
            var name = Named<TextBlock>(view, "NetworkName");
            var automatic = Named<ToggleSwitch>(view, "ConnectAutomatically");
            var problem = Named<TextBlock>(view, "NetworkProblem");
            var forget = Named<Button>(view, "Forget");
            void Choose(string wanted)
            {
                for (var i = 0; i < list.ItemCount && name.Text != wanted; i++)
                    list.SelectedIndex = i;
                Assert.Equal(wanted, name.Text);
            }
            // Every row is on the screen, one below the other, and not only counted.
            void Shown(params string[] wanted)
            {
                Settle();
                var rows = list.GetVisualDescendants().OfType<ListBoxItem>().Where(r => r.IsEffectivelyVisible && r.Bounds.Height > 0)
                    .OrderBy(r => r.Bounds.Y).ToList();
                Assert.Equal(wanted, rows.Select(r => r.GetVisualDescendants().OfType<TextBlock>().First(t => t.FontWeight == FontWeight.SemiBold).Text));
                Assert.Equal(rows.Count, rows.Select(r => r.Bounds.Y).Distinct().Count());
            }
            string? Value(string detail) => Named<StackPanel>(view, detail) is { IsVisible: true } shown
                ? shown.Children.OfType<SelectableTextBlock>().Single().Text : null;

            // The connected one first, with its addresses.
            Until(() => list.ItemCount == 3, "the networks");
            Shown("Chiba-Net", "Jarre de Thé", "Neon Free");
            Assert.Equal("Chiba-Net", name.Text);
            Assert.Equal("Connected", Named<TextBlock>(view, "NetworkStatus").Text);
            Assert.Equal("10.0.0.7/24\n2001:db8::7/64", Value("Addresses"));
            Assert.Equal("10.0.0.1", Value("Gateways"));
            Assert.Equal("10.0.0.1\n10.0.0.2", Value("NameServers"));
            Assert.Equal("wlan0", Value("Adapter"));
            Assert.Equal("02:00:00:00:00:02", Value("HardwareAddress"));
            Assert.True(automatic.IsChecked);

            // Another one has none of these.
            Choose("Neon Free");
            Assert.Equal("Not connected", Named<TextBlock>(view, "NetworkStatus").Text);
            Assert.Equal("Open: no password", Named<TextBlock>(view, "NetworkSecurity").Text);
            Assert.Null(Value("Addresses"));
            automatic.IsChecked = false;
            Until(() => Automatic("Neon Free") == false, "not by itself");
            Settle();
            Assert.False(automatic.IsChecked);
            Assert.Null(Automatic("Chiba-Net"));

            // Refused: what is in effect, and that it did not work.
            network.Refuse = true;
            Until(() =>
            {
                if (problem.IsVisible)
                    return true;
                // Ignored while the change before it is not heard back yet.
                automatic.IsChecked = true;
                return false;
            }, "the refusal");
            Assert.False(automatic.IsChecked);
            Assert.Equal("The change did not work.", problem.Text);
            network.Refuse = false;
            Choose("Chiba-Net");
            Assert.False(problem.IsVisible);

            // Forgetting asks first, and Cancel keeps it.
            var layer = Named<Panel>(window, "Dialog");
            Choose("Neon Free");
            Click(forget);
            Click(Action(Named<DialogCard>(layer, "ForgetDialog"), "KeepNetwork"));
            Assert.False(layer.IsVisible);
            Assert.DoesNotContain("Delete", network.Manager.Calls());
            Click(forget);
            Click(Action(Named<DialogCard>(layer, "ForgetDialog"), "ForgetNetwork"));
            Until(() => list.ItemCount == 2, "it is gone");
            Shown("Chiba-Net", "Jarre de Thé");
            Assert.Equal("Chiba-Net", name.Text);
            Assert.DoesNotContain(network.Manager.SavedSettings(), s => s["connection"]["id"].GetString() == "Neon Free");

            // A cable, plugged in now: the chosen one stays, and a cable's
            // connection is not forgotten here.
            network.Manager.PlugIn();
            Until(() => list.ItemCount == 3, "the cable");
            Shown("Wired connection 1", "Chiba-Net", "Jarre de Thé");
            Assert.Equal("Chiba-Net", name.Text);
            Choose("Wired connection 1");
            Until(() => Value("Adapter") == "enp1s0", "the cable's adapter");
            Assert.False(forget.IsVisible);
            Assert.True(automatic.IsVisible);
            window.Close();
        });
    }

    [Fact]
    public async Task WithoutSavedNetworksTheNetworkPageSaysSo()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        await NetworkStandIn.StartAsync(standIns, bus.Address, networks: false);
        await Run(() =>
        {
            using var context = Context(network: bus.Address);
            var page = new NetworkPage(context);
            var note = Named<TextBlock>(page.View, "NetworkNote");
            Until(() => note.IsVisible, "the note");
            Assert.StartsWith("No saved networks yet.", note.Text, StringComparison.Ordinal);
            page.Closing();
        });
    }

    [Fact]
    public Task WithoutNetworkManagerTheNetworkPageSaysSo() => Run(() =>
    {
        using var context = Context();
        var page = new NetworkPage(context);
        var note = Named<TextBlock>(page.View, "NetworkNote");
        Until(() => note.IsVisible, "the note");
        Assert.StartsWith("NetworkManager is not running", note.Text, StringComparison.Ordinal);
        Assert.False(page.HasFooter);
        page.Closing();
    });

    [Fact]
    public async Task TheBluetoothPageManagesDevices()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        var bluez = await BluetoothStandIn.StartAsync(standIns);
        await Run(() =>
        {
            using var context = Context(bluetooth: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "bluetooth");
            window.Show();
            var page = window.Current;
            var view = page.View;
            var power = Named<ToggleSwitch>(view, "BluetoothOn");
            var visible = Named<ToggleSwitch>(view, "Visible");
            var known = Named<StackPanel>(view, "Devices");
            var nearby = Named<StackPanel>(view, "Nearby");
            var add = Named<Button>(view, "AddDevice");
            var layer = Named<Panel>(window, "Dialog");
            string[] Names(Panel list) => [.. list.Children.Select(r => Named<TextBlock>(r, "DeviceName").Text!)];
            BluetoothDeviceRow Row(string name) => known.Children.Concat(nearby.Children).OfType<BluetoothDeviceRow>()
                .Single(r => Named<TextBlock>(r, "DeviceName").Text == name);
            string? State(string name) => Named<TextBlock>(Row(name), "DeviceState").Text;
            bool Has(string device, string button) => Row(device).GetLogicalDescendants().OfType<Button>().Any(b => b.Name == button);
            void Press(string device, string button) => Click(Named<Button>(Row(device), button));

            // The devices with what they are doing, and nothing nearby yet.
            Until(() => known.Children.Count == 4, "the devices");
            Assert.Equal(["Hosaka mouse", "Ono-Sendai deck", "Molly's phone", "Sense/Net buds"], Names(known));
            Assert.True(power.IsChecked);
            Assert.Equal("Visible as reika-01", visible.Content);
            Assert.Equal("Connected", State("Hosaka mouse"));
            Assert.Equal("Not connected", State("Molly's phone"));
            Assert.Equal("12% · low", Named<TextBlock>(Row("Ono-Sendai deck"), "Battery").Text);
            Assert.DoesNotContain("StartDiscovery", bluez.Calls());
            Assert.Empty(nearby.Children);

            // Connecting, and a phone that is not there.
            Press("Sense/Net buds", "Connect");
            Until(() => State("Sense/Net buds") == "Connected", "connected");
            bluez.ConnectError = ("Failed", "br-connection-page-timeout");
            Press("Molly's phone", "Connect");
            Until(() => Has("Molly's phone", "TryAgain"), "the trouble");
            Press("Molly's phone", "Cancel");
            Settle();
            Assert.Equal("Not connected", State("Molly's phone"));
            bluez.ConnectError = null;

            // Disconnecting headphones is done at once; a mouse asks first.
            Press("Sense/Net buds", "Disconnect");
            Until(() => State("Sense/Net buds") == "Not connected", "disconnected");
            Press("Hosaka mouse", "Disconnect");
            Click(Action(Named<DialogCard>(layer, "DisconnectDialog"), "Keep"));
            Assert.False(layer.IsVisible);
            Settle();
            Assert.Equal("Connected", State("Hosaka mouse"));

            // Forgetting asks, too.
            Press("Sense/Net buds", "Forget");
            Assert.DoesNotContain("RemoveDevice", bluez.Calls());
            Click(Action(Named<DialogCard>(layer, "ForgetDialog"), "Confirm"));
            Until(() => known.Children.Count == 3, "it is gone");

            // Adding one: found, refused, then paired.
            Click(add);
            Until(() => nearby.Children.Count == 3, "what is nearby");
            Assert.False(add.IsVisible);
            Assert.True(Named<TextBlock>(view, "Searching").IsVisible);
            Press("Case's phone", "Pair");
            Until(() => Has("Case's phone", "Accept"), "the code");
            Assert.Equal("000 042", Named<TextBlock>(Row("Case's phone"), "Code").Text);
            Press("Case's phone", "Cancel");
            Until(() => Has("Case's phone", "Pair"), "the refusal");
            Press("Case's phone", "Pair");
            Until(() => Has("Case's phone", "Accept"), "the code again");
            Press("Case's phone", "Accept");
            Until(() => Names(known).Contains("Case's phone"), "paired");
            Until(() => State("Case's phone") == "Connected", "connected, too");

            // Off asks because of the mouse and the keyboard.
            power.IsChecked = false;
            Settle();
            Assert.True(power.IsChecked);
            var question = Named<DialogCard>(layer, "TurnOffDialog");
            Assert.Contains("Hosaka mouse", Text(question), StringComparison.Ordinal);
            Assert.DoesNotContain(bluez.Calls(), c => c.StartsWith("Powered=", StringComparison.Ordinal));
            Click(Action(question, "Confirm"));
            Until(() => power is { IsChecked: false, IsEnabled: true }, "off");
            Assert.StartsWith("Powered=false", bluez.Calls().Last(c => c.StartsWith("Powered=", StringComparison.Ordinal)), StringComparison.OrdinalIgnoreCase);
            Assert.Empty(known.Children);
            Assert.Equal("Bluetooth is off. Turn it on to see your devices.", Named<TextBlock>(view, "NoDevices").Text);
            Assert.False(visible.IsEnabled);
            Assert.False(add.IsVisible);
            // On does not ask.
            power.IsChecked = true;
            Until(() => power is { IsChecked: true, IsEnabled: true } && known.Children.Count == 4, "on");
            window.Close();
        });
    }

    [Fact]
    public async Task TheBluetoothPageIsVisibleAndAskedOnlyWhileItIsShown()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        var bluez = await BluetoothStandIn.StartAsync(standIns, devices: false);
        var phone = bluez.AddNearby("Case's phone", "phone", PairWith.Compare);
        await Run(() =>
        {
            using var context = Context(bluetooth: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "bluetooth");
            window.Show();
            var view = window.Current.View;
            var visible = Named<ToggleSwitch>(view, "Visible");
            var nearby = Named<StackPanel>(view, "Nearby");
            string[] Visible() => [.. bluez.Calls().Where(c => c.StartsWith("Discoverable=", StringComparison.Ordinal)).Select(c => c.Split(' ')[0].ToLowerInvariant())];
            Until(() => visible.IsEnabled && bluez.Calls().Contains("RequestDefaultAgent"), "ready");
            Assert.Equal("No paired devices yet.", Named<TextBlock>(view, "NoDevices").Text);

            visible.IsChecked = true;
            Until(() => Visible().Length == 1, "visible");
            Click(Named<Button>(view, "AddDevice"));
            Until(() => nearby.Children.Count == 1, "the phone");

            // It asks, and the user goes to another page: that is a no.
            var asking = bluez.AskAsync(phone, PairWith.Compare, 482913);
            Until(() => nearby.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text == "482 913"), "its question");
            window.Open("network");
            Until(() => asking.IsCompleted, "the answer");
            Assert.Equal("org.bluez.Error.Rejected", asking.Result);
            Until(() => Visible().Length == 2 && bluez.Calls().Contains("StopDiscovery"), "all of it ended");
            Assert.Equal(["discoverable=true", "discoverable=false"], Visible());
            // Now nobody sees the question.
            var refused = bluez.AskAsync(phone, PairWith.Compare);
            Until(() => refused.IsCompleted, "the refusal");
            Assert.Equal("org.bluez.Error.Rejected", refused.Result);

            // Back on the page, and closing the window ends it as well.
            window.Open("bluetooth");
            Until(() => visible is { IsEnabled: true, IsChecked: false }, "not visible");
            visible.IsChecked = true;
            Until(() => Visible().Length == 3, "visible again");
            window.Close();
            Until(() => Visible().Length == 4, "not visible anymore");
        });
    }

    [Fact]
    public Task WithoutBlueZTheBluetoothPageSaysSo() => Run(() =>
    {
        using var context = Context();
        var page = new BluetoothPage(context);
        var note = Named<TextBlock>(page.View, "BluetoothNote");
        Until(() => note.IsVisible, "the note");
        Assert.StartsWith("Bluetooth is not available", note.Text, StringComparison.Ordinal);
        Assert.False(page.HasFooter);
        page.Closing();
    });

    static async Task<AccountStandIn> Accounts(Tmds.DBus.Protocol.DBusConnection connection, int type = 1)
    {
        var accounts = new AccountStandIn(connection);
        accounts.Users.Add(new StandInUser { Uid = You, Login = "operator", Name = "Case Operator", Type = type });
        connection.AddMethodHandler(accounts);
        await connection.RequestNameAsync(AccountStandIn.Name);
        return accounts;
    }

    /// <summary>The user of these tests, whoever runs them: CI does as root, which is never shown.</summary>
    const uint You = 1000;

    [Fact]
    public async Task TheUsersPageChangesYourPictureAndName()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        var accounts = await Accounts(standIns);
        accounts.Icons = Directory.CreateDirectory(Path.Combine(_folder.Root, "icons")).FullName;
        await Run(() =>
        {
            using var context = Context(accounts: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "users");
            window.Show();
            var view = window.Current.View;
            var name = Named<TextBox>(view, "Name");
            var save = Named<Button>(view, "SaveName");
            var problem = Named<TextBlock>(view, "UserProblem");
            var avatar = Named<Avatar>(view, "Avatar");
            Until(() => name.Text == "Case Operator", "the name");
            Assert.Equal("operator", Named<TextBlock>(view, "Login").Text);
            Assert.Equal("Administrator", Named<TextBlock>(view, "AccountType").Text);
            Assert.False(avatar.HasPicture);
            Assert.False(Named<Button>(view, "RemovePicture").IsVisible);
            Assert.False(save.IsEnabled);

            // Not a name, the same one, and another.
            foreach (var (typed, can) in new[] { ("", false), ("   ", false), ("Case: Operator", false), (" Case Operator ", false), ("Molly", true) })
            {
                name.Text = typed;
                Settle();
                Assert.Equal(can, save.IsEnabled);
            }
            Click(save);
            Until(() => Named<TextBlock>(view, "FullName").Text == "Molly", "the new name");
            Assert.Equal("Molly", accounts.Users[0].Name);
            Until(() => name.IsEnabled && !save.IsEnabled, "ready again");

            // A name changed elsewhere, while nothing is typed.
            accounts.Users[0].Name = "Case";
            accounts.Changed(accounts.Users[0]);
            Until(() => name.Text == "Case", "the other program's name");

            // Refused: the old one stays, and what was typed.
            accounts.Refuse = ("", "org.freedesktop.Accounts.Error.PermissionDenied");
            name.Text = "Wintermute";
            Settle();
            Click(save);
            Until(() => problem.IsVisible, "the refusal");
            Assert.Equal("Not changed: this account may not change it.", problem.Text);
            Assert.Equal("Case", accounts.Users[0].Name);
            Assert.Equal("Wintermute", name.Text);
            accounts.Refuse = null;

            // Canceled, a file that is no picture, and a picture.
            var calls = accounts.Calls.Count;
            Click(Named<Button>(view, "ChangePicture"));
            Settle();
            Assert.Equal(calls, accounts.Calls.Count);
            _chosen = Path.Combine(_folder.Root, "chosen");
            File.WriteAllText(_chosen, "nothing to see");
            Click(Named<Button>(view, "ChangePicture"));
            Until(() => problem.Text?.StartsWith("This file cannot be read", StringComparison.Ordinal) == true, "no picture");
            Assert.Equal(calls, accounts.Calls.Count);
            using (var bitmap = new SkiaSharp.SKBitmap(1200, 800))
            using (var jpeg = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90))
                File.WriteAllBytes(_chosen, jpeg.ToArray());
            Click(Named<Button>(view, "ChangePicture"));
            Until(() => avatar.HasPicture, "the picture");
            Assert.False(problem.IsVisible);
            using (var made = SkiaSharp.SKBitmap.Decode(Path.Combine(accounts.Icons!, "operator")))
                Assert.Equal((PictureFile.Size, PictureFile.Size), (made.Width, made.Height));
            // The file on the way is gone, and the chosen one is not.
            Assert.Empty(Directory.GetFiles(_folder.Root, "reika-picture-*"));
            Assert.True(File.Exists(_chosen));

            Click(Named<Button>(view, "RemovePicture"));
            Until(() => !avatar.HasPicture, "the letter");
            Assert.Equal("", accounts.Users[0].Icon);
            Assert.False(Named<Button>(view, "RemovePicture").IsVisible);
            window.Close();
        });
    }

    [Fact]
    public async Task TheUsersPageChangesYourPassword()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        await Accounts(standIns, type: 0);
        var wallet = new WalletStandIn();
        standIns.AddMethodHandler(wallet);
        await standIns.RequestNameAsync("org.kde.kwalletd6");
        _wallet = bus.Address;
        var asked = new List<(string Present, string Next)>();
        TaskCompletionSource<PasswordOutcome> answer = null!;
        _passwd = (present, next) =>
        {
            asked.Add((present, next));
            answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return answer.Task;
        };
        await Run(() =>
        {
            using var context = Context(accounts: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "users");
            window.Show();
            var view = window.Current.View;
            Until(() => Named<TextBlock>(view, "AccountType").Text == "Standard", "ready");
            var layer = Named<Panel>(window, "Dialog");
            Click(Named<Button>(view, "ChangePassword"));
            Settle();
            var card = Named<DialogCard>(layer, "PasswordDialog");
            var (present, next, again) = (Named<PasswordField>(card, "PresentPassword"), Named<PasswordField>(card, "NewPassword"), Named<PasswordField>(card, "NewPasswordAgain"));
            var problem = Named<TextBlock>(card, "PasswordProblem");
            var set = Action(card, "SetPassword");
            void Type(PasswordField field, string text)
            {
                field.Focus();
                field.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
            }
            Assert.True(present.IsFocused);
            Type(present, "old");
            Type(next, "new one");
            Assert.False(set.IsEnabled);

            // Not the same twice: nothing is asked for.
            Type(again, "new 0ne");
            Click(set);
            Assert.Empty(asked);
            Assert.StartsWith("The new passwords are not the same", problem.Text, StringComparison.Ordinal);
            Assert.Equal((3, 7, 0), (present.Length, next.Length, again.Length));
            Assert.True(again is { Invalid: true, IsFocused: true });

            // The present one is wrong; while it is checked, the dialog stays.
            Type(again, "new one");
            Assert.False(problem.IsVisible);
            Click(set);
            Assert.Equal([("old", "new one")], asked);
            Assert.False(set.IsEnabled);
            card.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(DialogCard.CloseRequestedEvent));
            Assert.True(layer.IsVisible);
            answer.SetResult(new(PasswordResult.WrongPassword, "Authentication token manipulation error"));
            Until(() => problem.IsVisible, "wrong");
            Assert.Equal("The current password is wrong.", problem.Text);
            Assert.Equal((0, 7, 7), (present.Length, next.Length, again.Length));

            // The new one is not taken.
            Type(present, "older");
            Click(set);
            answer.SetResult(new(PasswordResult.Refused, "You must choose a longer password."));
            Until(() => problem.IsVisible, "refused");
            Assert.Equal("The system does not accept the new password: You must choose a longer password.", problem.Text);
            Assert.Equal((5, 0, 0), (present.Length, next.Length, again.Length));

            // Done: nothing typed stays, and the wallet's own dialog is offered.
            Type(next, "much longer");
            Type(again, "much longer");
            Click(set);
            Assert.Equal(("older", "much longer"), asked[^1]);
            answer.SetResult(new(PasswordResult.Done));
            Until(() => card.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Name == "PasswordDone"), "done");
            Assert.Equal((0, 0, 0), (present.Length, next.Length, again.Length));
            Click(Action(card, "WalletPassword"));
            Until(() => wallet.Asked.Count == 1, "the wallet's dialog");
            Assert.Equal("kdewallet 0 org.reika.Settings", wallet.Asked[0]);
            Click(Action(card, "ClosePassword"));
            Assert.False(layer.IsVisible);

            // Closed with something typed.
            Click(Named<Button>(view, "ChangePassword"));
            Settle();
            card = Named<DialogCard>(layer, "PasswordDialog");
            present = Named<PasswordField>(card, "PresentPassword");
            Type(present, "old");
            card.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(DialogCard.CloseRequestedEvent));
            Assert.False(layer.IsVisible);
            Assert.Equal(0, present.Length);
            Assert.Equal(3, asked.Count);
            window.Close();
        });
    }

    /// <summary>The Users page with other users, in a window; their rows' texts.</summary>
    async Task WithUsers(int you, Action<SettingsWindow, AccountStandIn, SessionsStandIn, Func<string[]>> check)
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        var sessions = new SessionsStandIn();
        standIns.AddMethodHandler(sessions);
        await standIns.RequestNameAsync(SessionsStandIn.Name);
        var accounts = await Accounts(standIns, you);
        accounts.Users.Add(new StandInUser { Uid = 1001, Login = "molly", Name = "Molly Millions", Type = 1 - you });
        await Run(() =>
        {
            using var context = Context(accounts: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "users");
            window.Show();
            var list = Named<StackPanel>(window.Current.View, "OtherUsers");
            Until(() => list.Children.Count == 1, "the other user");
            check(window, accounts, sessions, () => [.. list.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Parent is StackPanel).Select(t => t.Text!)]);
            window.Close();
        });
    }

    static void TypeInto(PasswordField field, string text)
    {
        field.Focus();
        field.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
    }

    [Fact]
    public Task TheUsersPageAddsAUser() => WithUsers(1, (window, accounts, _, rows) =>
    {
        var view = window.Current.View;
        var layer = Named<Panel>(window, "Dialog");
        Assert.Equal(["Molly Millions", "Standard"], rows());
        Click(Named<Button>(view, "AddUser"));
        Settle();
        var card = Named<DialogCard>(layer, "AddUserDialog");
        var (name, login) = (Named<TextBox>(card, "NewName"), Named<TextBox>(card, "NewLogin"));
        var (next, again) = (Named<PasswordField>(card, "NewPassword"), Named<PasswordField>(card, "NewPasswordAgain"));
        var problem = Named<TextBlock>(card, "AddUserProblem");
        var add = Action(card, "AddUserNow");
        Assert.True(name.IsFocused);

        // The login name follows the name, until it is typed.
        foreach (var (typed, suggested) in new[] { ("Dixie", "dixie"), ("ディクシー", ""), ("Dixie Flatline", "dixie") })
        {
            name.Text = typed;
            Settle();
            Assert.Equal(suggested, login.Text ?? "");
        }
        login.Text = "molly";
        name.Text = "Dixie McCoy";
        Settle();
        Assert.Equal("molly", login.Text);
        TypeInto(next, "flatline");
        Assert.False(add.IsEnabled);
        TypeInto(again, "flatlime");
        foreach (var (typed, can) in new[] { ("Molly", false), ("1molly", false), ("", false), ("molly", true) })
        {
            login.Text = typed;
            Settle();
            Assert.Equal(can, add.IsEnabled);
        }

        // Taken; a deleted user's folder; and not the same password twice: nothing is asked for.
        Click(add);
        Assert.StartsWith("This name for signing in is taken", problem.Text, StringComparison.Ordinal);
        Directory.CreateDirectory(Path.Combine(_folder.Root, "home", "finn"));
        login.Text = "finn";
        Settle();
        Click(add);
        Assert.StartsWith("The folder ", problem.Text, StringComparison.Ordinal);
        login.Text = "dixie";
        Settle();
        Click(add);
        Assert.StartsWith("The new passwords are not the same", problem.Text, StringComparison.Ordinal);
        Assert.Equal((8, 0), (next.Length, again.Length));
        Assert.Empty(accounts.Calls);

        // Not allowed: what is typed stays.
        TypeInto(again, "flatline");
        accounts.Refuse = ("CreateUser", "org.freedesktop.Accounts.Error.PermissionDenied");
        Click(add);
        Assert.StartsWith("Waiting", problem.Text, StringComparison.Ordinal);
        card.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(DialogCard.CloseRequestedEvent));
        Assert.True(layer.IsVisible);
        Until(() => problem.Text!.StartsWith("Not added", StringComparison.Ordinal), "refused");
        Assert.Equal((8, 8), (next.Length, again.Length));

        accounts.Refuse = null;
        Named<CheckBox>(card, "NewAdministrator").IsChecked = true;
        Click(add);
        Until(() => !layer.IsVisible, "added");
        Assert.Equal(["Dixie McCoy", "Administrator", "Molly Millions", "Standard"], rows());
        Assert.Equal(0, next.Length);
        var dixie = accounts.Users[^1];
        Assert.Equal(("dixie", 1, false), (dixie.Login, dixie.Type, dixie.Locked));
        Assert.StartsWith("$", dixie.Hash, StringComparison.Ordinal);
        Until(() => Named<Button>(view, "AddUser").IsFocused, "the keyboard is back");

        // Added, but without the password: it says so, and the row, too.
        accounts.Refuse = ("SetPassword", "org.freedesktop.Accounts.Error.PermissionDenied");
        Click(Named<Button>(view, "AddUser"));
        Settle();
        card = Named<DialogCard>(layer, "AddUserDialog");
        Named<TextBox>(card, "NewName").Text = "Riviera";
        TypeInto(Named<PasswordField>(card, "NewPassword"), "x");
        TypeInto(Named<PasswordField>(card, "NewPasswordAgain"), "x");
        Settle();
        Click(Action(card, "AddUserNow"));
        Until(() => card.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Name == "AddedNoPassword"), "without a password");
        Click(Action(card, "CloseAddUser"));
        Until(() => rows().Contains("Has no password and cannot sign in"), "the row");
    });

    [Fact]
    public Task TheUsersPageManagesAUser() => WithUsers(1, (window, accounts, sessions, rows) =>
    {
        var view = window.Current.View;
        var layer = Named<Panel>(window, "Dialog");
        var yours = Named<Button>(view, "ChangeYourType");
        // The only administrator is you.
        Assert.False(yours.IsVisible);
        Assert.True(Named<TextBlock>(view, "LastAdministrator").IsVisible);
        Named<Button>(view, "ManageUser").Focus();
        Click(Named<Button>(view, "ManageUser"));
        // At once, before the dialog is laid out.
        Assert.Equal("ManageUserDialog", (window.FocusManager?.GetFocusedElement() as Control)?.Name);
        Settle();
        var card = Named<DialogCard>(layer, "ManageUserDialog");
        Button On(string name) => card.GetLogicalDescendants().OfType<Button>().First(b => b.Name == name);
        string? Problem() => Named<TextBlock>(card, "ManageProblem") is { IsVisible: true } p ? p.Text : null;
        var molly = accounts.Users[1];

        // Tab stays in the dialog, both ways around.
        Until(() => Action(card, "CloseManage").IsFocused, "the dialog has the keyboard");
        foreach (var (key, order) in new[] { (RawInputModifiers.None, new[] { "ChangeType", "GivePassword", "DeleteUser", "CloseManage", "ChangeType" }), (RawInputModifiers.Shift, ["CloseManage", "DeleteUser", "GivePassword"]) })
        {
            foreach (var name in order)
            {
                window.KeyPress(Key.Tab, key, PhysicalKey.Tab, null);
                Settle();
                Assert.Equal(name, (window.FocusManager?.GetFocusedElement() as Control)?.Name);
            }
        }

        // An administrator; then you may be a standard user.
        Click(On("ChangeType"));
        Until(() => card.IsEnabled && On("ChangeType").Content as string == "Make standard", "an administrator");
        Assert.Equal(1, molly.Type);
        Assert.True(yours.IsVisible);
        accounts.Refuse = ("", "org.freedesktop.Accounts.Error.PermissionDenied");
        Click(On("ChangeType"));
        Until(() => Problem()?.StartsWith("Not changed: this needs", StringComparison.Ordinal) == true, "refused");
        accounts.Refuse = null;
        Assert.Equal(1, molly.Type);

        // A new password, typed twice.
        Click(On("GivePassword"));
        Settle();
        var (next, again) = (Named<PasswordField>(card, "NewPassword"), Named<PasswordField>(card, "NewPasswordAgain"));
        Assert.True(next.IsFocused);
        TypeInto(next, "steppin");
        TypeInto(again, "razor");
        Click(Action(card, "SetUserPassword"));
        Assert.StartsWith("The new passwords are not the same", Problem(), StringComparison.Ordinal);
        Assert.Null(molly.Hash);
        TypeInto(again, "steppin");
        Click(Action(card, "SetUserPassword"));
        Until(() => card.IsEnabled && card.GetLogicalDescendants().OfType<Button>().Any(b => b.Name == "GivePassword"), "set");
        Assert.StartsWith("$", molly.Hash, StringComparison.Ordinal);
        Assert.Equal((0, 0), (next.Length, again.Length));

        // Signed in: not deleted.
        sessions.SignedIn.Add(1001);
        Click(On("DeleteUser"));
        Settle();
        Assert.True(Action(card, "Back").IsFocused);
        Click(Action(card, "DeleteNow"));
        Until(() => Problem()?.StartsWith("Not deleted: this user is signed in", StringComparison.Ordinal) == true, "signed in");
        Assert.DoesNotContain(accounts.Calls, c => c.StartsWith("DeleteUser", StringComparison.Ordinal));
        sessions.SignedIn.Clear();

        // With the files: asked twice, and can still be left.
        Click(On("DeleteUser"));
        Settle();
        Named<CheckBox>(card, "DeleteFiles").IsChecked = true;
        Click(Action(card, "DeleteNow"));
        Settle();
        Assert.True(Action(card, "Back").IsFocused);
        Click(Action(card, "Back"));
        Settle();
        Click(On("DeleteUser"));
        Settle();
        Assert.False(Named<CheckBox>(card, "DeleteFiles").IsChecked);
        Named<CheckBox>(card, "DeleteFiles").IsChecked = true;
        Click(Action(card, "DeleteNow"));
        Settle();
        Assert.Equal(2, accounts.Users.Count);
        Click(Action(card, "DeleteWithFiles"));
        Until(() => !layer.IsVisible, "deleted");
        Assert.Equal("DeleteUser with files", accounts.Calls[^1]);
        Assert.Empty(rows());
        // Nobody is added until accountsservice has noticed.
        var add = Named<Button>(view, "AddUser");
        Assert.False(add.IsEnabled);
        Until(() => add.IsEnabled && add.IsFocused, "ready again");
        Assert.False(yours.IsVisible);
        Assert.True(Named<TextBlock>(view, "NoOtherUsers").IsVisible);
    });

    /// <summary>The last administrator is another one: nothing is offered that would leave none.</summary>
    [Fact]
    public Task TheUsersPageKeepsAnAdministrator() => WithUsers(0, (window, accounts, _, rows) =>
    {
        var view = window.Current.View;
        var layer = Named<Panel>(window, "Dialog");
        Assert.Equal(["Molly Millions", "Administrator"], rows());
        Click(Named<Button>(view, "ManageUser"));
        Settle();
        var card = Named<DialogCard>(layer, "ManageUserDialog");
        Button On(string name) => card.GetLogicalDescendants().OfType<Button>().First(b => b.Name == name);
        Assert.Equal((false, true, false), (On("ChangeType").IsEnabled, On("GivePassword").IsEnabled, On("DeleteUser").IsEnabled));

        // You become one, with the administrator's password; the open dialog follows.
        var yours = Named<Button>(view, "ChangeYourType");
        Click(yours);
        Until(() => accounts.Users[0].Type == 1 && On("ChangeType").IsEnabled, "two administrators");
        // Gone meanwhile: the dialog closes.
        var molly = accounts.Users[1];
        accounts.Users.Remove(molly);
        accounts.Changed(molly);
        Until(() => !layer.IsVisible, "gone");

        // A standard user again: only with another administrator, and asked first.
        Assert.False(yours.IsVisible);
        accounts.Users.Add(molly);
        accounts.Changed(molly);
        Until(() => yours.IsVisible, "another administrator");
        Click(yours);
        Settle();
        card = Named<DialogCard>(layer, "StandardDialog");
        Assert.True(Action(card, "Keep").IsFocused);
        Click(Action(card, "Confirm"));
        Until(() => Named<TextBlock>(view, "AccountType").Text == "Standard", "standard");
        Assert.Equal(0, accounts.Users[0].Type);
    });

    /// <summary>The Users page with a reader, in a window; the fingers' rows by their names.</summary>
    async Task WithAReader(Action<FingerprintStandIn> prepare, Action<SettingsWindow, FingerprintStandIn, Func<string[]>> check)
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        await Accounts(standIns);
        var reader = new FingerprintStandIn(standIns) { Statuses = [] };
        prepare(reader);
        standIns.AddMethodHandler(reader);
        await standIns.RequestNameAsync(FingerprintStandIn.Name);
        await Run(() =>
        {
            using var context = Context(accounts: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "users");
            window.Show();
            var view = window.Current.View;
            Until(() => Named<StackPanel>(view, "Fingerprints").IsVisible, "the reader");
            check(window, reader, () => [.. Named<StackPanel>(view, "Fingers").GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Parent is DockPanel).Select(t => t.Text!)]);
            window.Close();
        });
    }

    [Fact]
    public Task TheUsersPageAddsAndDeletesAFinger() => WithAReader(_ => { }, (window, reader, fingers) =>
    {
        var view = window.Current.View;
        var layer = Named<Panel>(window, "Dialog");
        var add = Named<Button>(view, "AddFinger");
        Assert.True(Named<TextBlock>(view, "NoFingers").IsVisible);
        Click(add);
        Settle();
        var card = Named<DialogCard>(layer, "FingerDialog");
        var which = Named<ComboBox>(card, "Finger");
        Assert.Equal((10, "Right index finger"), (which.ItemCount, (which.SelectedItem as ComboBoxItem)?.Content));
        Click(Action(card, "StartFinger"));
        var step = Named<TextBlock>(card, "FingerStep");
        Assert.StartsWith("Waiting for the reader.", step.Text, StringComparison.Ordinal);
        Assert.False(add.IsEnabled);

        // Each touch is said and counted.
        var (count, bar) = (Named<TextBlock>(card, "FingerCount"), Named<Grid>(card, "FingerBar"));
        Until(() => step.Text!.StartsWith("Touch the reader", StringComparison.Ordinal), "ready");
        Assert.Equal(("0 of 3", 3), (count.Text, bar.Children.Count));
        foreach (var (status, said, counted) in new[]
        {
            ("enroll-stage-passed", "Good. Lift the finger", "1 of 3"),
            ("enroll-retry-scan", "That could not be read", "1 of 3"),
            ("enroll-swipe-too-short", "That was too short. Leave", "1 of 3"),
            ("enroll-finger-not-centered", "The finger was not in the middle", "1 of 3"),
            ("enroll-remove-and-retry", "Lift the finger", "1 of 3"),
            ("enroll-stage-passed", "Good. Lift the finger", "2 of 3"),
        })
        {
            reader.Say(status);
            Until(() => step.Text!.StartsWith(said, StringComparison.Ordinal) && count.Text == counted, status);
        }
        reader.Say("enroll-completed");
        Until(() => card.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Name == "FingerDone"), "done");
        Assert.Equal(["Right index finger"], fingers());

        // Another: the finger that is known is not offered; canceled, nothing stays.
        Click(Action(card, "AnotherFinger"));
        Settle();
        Assert.Equal((9, "Left index finger"), (which.ItemCount, (which.SelectedItem as ComboBoxItem)?.Content));
        Click(Action(card, "StartFinger"));
        Until(() => step.Text!.StartsWith("Touch the reader", StringComparison.Ordinal), "ready again");
        card.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(DialogCard.CloseRequestedEvent));
        Assert.False(layer.IsVisible);
        Until(() => add.IsEnabled, "the reader is free");
        Assert.True(reader.Stopped);
        Assert.False(reader.Claimed);
        Assert.Equal(["Right index finger"], fingers());
        Until(() => add.IsFocused, "the keyboard is on the button");

        // Kept, refused, and deleted.
        Click(Named<Button>(view, "DeleteFinger"));
        Settle();
        card = Named<DialogCard>(layer, "DeleteFingerDialog");
        Assert.Contains("Right index finger", Text(card), StringComparison.Ordinal);
        Click(Action(card, "Keep"));
        Assert.False(layer.IsVisible);
        reader.Refuse = ("DeleteEnrolledFinger", "net.reactivated.Fprint.Error.PermissionDenied");
        void Delete()
        {
            Click(Named<Button>(view, "DeleteFinger"));
            Settle();
            Click(Action(Named<DialogCard>(layer, "DeleteFingerDialog"), "Confirm"));
        }
        Delete();
        var problem = Named<TextBlock>(view, "FingerProblem");
        Until(() => problem.IsVisible, "the refusal");
        Assert.Equal("Not deleted: this needs your password.", problem.Text);
        Assert.Equal(["Right index finger"], fingers());
        reader.Refuse = null;
        Until(() => add.IsEnabled, "ready again");
        Delete();
        Until(() => fingers().Length == 0, "deleted");
        Until(() => add.IsEnabled, "ready at last");
        Assert.False(problem.IsVisible);
    });

    [Theory]
    [InlineData("net.reactivated.Fprint.Error.PermissionDenied", "", "Not added: this needs your password.")]
    [InlineData("net.reactivated.Fprint.Error.AlreadyInUse", "", "Another program is using the reader.")]
    [InlineData("", "enroll-duplicate", "The reader knows this finger already")]
    [InlineData("", "enroll-data-full", "The reader has no room")]
    [InlineData("", "enroll-failed", "The finger was not added.")]
    public Task AFingerThatIsNotAddedCanBeTriedAgain(string refuse, string status, string said) => WithAReader(reader =>
    {
        reader.Knows("right-index-finger");
        reader.Knows("left-thumb");
        if (refuse.Length > 0)
            reader.Refuse = ("EnrollStart", refuse);
        else
            reader.Statuses = [status];
    }, (window, reader, fingers) =>
    {
        Assert.Equal(["Left thumb", "Right index finger"], fingers());
        Click(Named<Button>(window.Current.View, "AddFinger"));
        Settle();
        var card = Named<DialogCard>(Named<Panel>(window, "Dialog"), "FingerDialog");
        var which = Named<ComboBox>(card, "Finger");
        Assert.Equal("Left index finger", (which.SelectedItem as ComboBoxItem)?.Content);
        which.SelectedItem = which.Items.OfType<ComboBoxItem>().First(i => i.Content is "Right little finger");
        Click(Action(card, "StartFinger"));
        Until(() => card.GetLogicalDescendants().OfType<TextBlock>().Any(t => t is { Name: "AddFingerProblem", IsVisible: true }), "what went wrong");
        Assert.StartsWith(said, Named<TextBlock>(card, "AddFingerProblem").Text, StringComparison.Ordinal);
        // The same finger, for another try, which works.
        Assert.Equal("Right little finger", (which.SelectedItem as ComboBoxItem)?.Content);
        (reader.Refuse, reader.Statuses) = (null, ["enroll-stage-passed", "enroll-completed"]);
        Click(Action(card, "StartFinger"));
        Until(() => fingers().Length == 3, "added");
        Until(() => card.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Name == "FingerDone"), "done");
        Click(Action(card, "CloseFinger"));
        Assert.False(Named<Panel>(window, "Dialog").IsVisible);
    });

    [Fact]
    public Task AReaderThatGoesAwayEndsAddingAFinger() => WithAReader(reader => reader.Swipe = true, (window, reader, _) =>
    {
        Click(Named<Button>(window.Current.View, "AddFinger"));
        Settle();
        var card = Named<DialogCard>(Named<Panel>(window, "Dialog"), "FingerDialog");
        Assert.Contains("draw this finger over the reader", Text(card), StringComparison.Ordinal);
        Click(Action(card, "StartFinger"));
        Until(() => Text(card).Contains("Draw this finger over the reader.", StringComparison.Ordinal), "ready");
        reader.Refuse = ("GetDefaultDevice", "net.reactivated.Fprint.Error.NoSuchDevice");
        reader.Say("enroll-disconnected");
        Until(() => Text(card).Contains("The reader is no longer there.", StringComparison.Ordinal), "gone");
        Click(Action(card, "CloseFinger"));
        Assert.False(Named<StackPanel>(window.Current.View, "Fingerprints").IsVisible);
    });

    [Fact]
    public Task TheWindowClosesWhileAFingerIsAdded() => WithAReader(_ => { }, (window, reader, _) =>
    {
        Click(Named<Button>(window.Current.View, "AddFinger"));
        Settle();
        var card = Named<DialogCard>(Named<Panel>(window, "Dialog"), "FingerDialog");
        Click(Action(card, "StartFinger"));
        Until(() => reader.Running, "started");
        window.Close();
        Settle();
    });

    /// <summary>KWallet's daemon, as far as its password goes.</summary>
    sealed class WalletStandIn : Tmds.DBus.Protocol.IPathMethodHandler
    {
        public List<string> Asked { get; } = [];
        public string Path => "/modules/kwalletd6";
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(Tmds.DBus.Protocol.MethodContext context)
        {
            var reader = context.Request.GetBodyReader();
            if (context.Request.MemberAsString == "localWallet")
            {
                using var name = context.CreateReplyWriter("s");
                name.WriteString("kdewallet");
                context.Reply(name.CreateMessage());
                return default;
            }
            Assert.Equal("changePassword", context.Request.MemberAsString);
            Asked.Add($"{reader.ReadString()} {reader.ReadInt64()} {reader.ReadString()}");
            using var writer = context.CreateReplyWriter(null);
            context.Reply(writer.CreateMessage());
            return default;
        }
    }

    [Fact]
    public Task WithoutAccountsserviceTheUsersPageSaysSo() => Run(() =>
    {
        using var context = Context();
        var page = new UsersPage(context);
        var note = Named<TextBlock>(page.View, "NoAccounts");
        Until(() => note.IsVisible, "the note");
        Assert.False(Named<Button>(page.View, "ChangePassword").IsEffectivelyVisible);
        Assert.False(Named<StackPanel>(page.View, "Fingerprints").IsVisible);
        page.Closing();
    });

    [Fact]
    public async Task TheDateAndTimePageSetsTheComputersClock()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        var time = await ClockStandIn.StartAsync(standIns);
        await Run(() =>
        {
            using var context = Context(time: bus.Address);
            var window = new SettingsWindow(context, Program.Pages(context), "datetime");
            window.Show();
            var view = window.Current.View;
            var zone = Named<TextBlock>(view, "Zone");
            var automatic = Named<ToggleSwitch>(view, "NetworkTime");
            var problem = Named<TextBlock>(view, "TimeProblem");
            Until(() => zone.Text?.StartsWith("New York · UTC\u22120", StringComparison.Ordinal) == true, "the zone");
            Assert.True(automatic.IsChecked);
            Assert.Equal("The clock is set from the network.", Named<TextBlock>(view, "Synchronized").Text);

            // Network time, with the administrator's prompt.
            automatic.IsChecked = false;
            Until(() => !time.NetworkTime && automatic.IsEnabled, "network time off");
            Assert.True(time.Interactive);
            Assert.False(automatic.IsChecked);
            Assert.False(problem.IsVisible);

            // The prompt canceled: what is in effect, and why.
            time.Refuse = "org.freedesktop.DBus.Error.InteractiveAuthorizationRequired";
            automatic.IsChecked = true;
            Until(() => automatic.IsEnabled, "the refusal");
            Assert.False(automatic.IsChecked);
            Assert.True(problem.IsVisible);
            Assert.Equal("Not changed: the password was not given.", problem.Text);
            time.Refuse = null;

            // The time zone, searched.
            var layer = Named<Panel>(window, "Dialog");
            Click(Named<Button>(view, "ChangeZone"));
            var list = Named<ListBox>(layer, "Zones");
            Until(() => list.ItemCount > 100, "the zones");
            Assert.Equal("America/New_York", ((ZoneChoice)list.SelectedItem!).Id);
            Named<TextBox>(layer, "ZoneSearch").Text = "nowhere at all";
            Until(() => Named<TextBlock>(layer, "NoZones").IsVisible, "nothing found");
            Assert.False(Action(Named<DialogCard>(layer, "ZoneDialog"), "SetZone").IsEnabled);
            Named<TextBox>(layer, "ZoneSearch").Text = "japan";
            Until(() => (list.SelectedItem as ZoneChoice)?.Id == "Asia/Tokyo", "Tokyo");
            Click(Action(Named<DialogCard>(layer, "ZoneDialog"), "SetZone"));
            Assert.False(layer.IsVisible);
            Until(() => zone.Text == "Tokyo · UTC+09:00", "the new zone");
            Assert.Equal("Asia/Tokyo", time.Zone);
            Assert.False(problem.IsVisible);

            // Canceled: nothing is asked for.
            Click(Named<Button>(view, "ChangeZone"));
            Click(Action(Named<DialogCard>(layer, "ZoneDialog"), "CancelZone"));
            Assert.False(layer.IsVisible);
            Assert.Equal("Asia/Tokyo", time.Zone);

            // Changed by another program.
            time.Zone = "Asia/Kathmandu";
            time.Changed();
            Until(() => zone.Text == "Kathmandu · UTC+05:45", "the other program's zone");
            window.Close();
        });
    }

    [Fact]
    public Task WithoutTimedatedTheDateAndTimePageSaysSo() => Run(() =>
    {
        using var context = Context();
        var page = new DateTimePage(context);
        var view = page.View;
        var note = Named<TextBlock>(view, "NoTimeService");
        Until(() => note.IsVisible, "the note");
        Assert.False(Named<ToggleSwitch>(view, "NetworkTime").IsEffectivelyVisible);
        Assert.NotEmpty(Named<TextBlock>(view, "TimeNow").Text!);
        page.Closing();
    });

    [Fact]
    public async Task ThePowerPageWritesTheSessionsAndTheShellsFiles()
    {
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        Assert.SkipWhen(!CoreLimit.AllowsOne(), CoreLimit.Reason);
        await using var bus = await PrivateBus.StartAsync();
        using var standIns = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await standIns.ConnectAsync();
        // A laptop: a battery with a charge limit, a lid, and the three profiles.
        var upower = new UPowerStandIn(standIns) { LidIsPresent = true };
        upower.Add("DisplayDevice", new DeviceValues { Type = 2, IsPresent = true, Percentage = 70, State = 2 });
        var battery = upower.Add("battery_BAT0", new DeviceValues
        {
            Type = 2,
            IsPresent = true,
            PowerSupply = true,
            Percentage = 70,
            State = 2,
            ChargeThresholdSupported = true,
            ChargeStartThreshold = 75,
            ChargeEndThreshold = 80,
        });
        var profiles = new ProfilesStandIn(standIns);
        standIns.AddMethodHandler(profiles);
        await standIns.RequestNameAsync("org.freedesktop.UPower");
        await standIns.RequestNameAsync("net.hadess.PowerProfiles");
        // Only s2idle: sleep when idle is off unless turned on.
        _folder.Write(Path.Combine(_folder.Root, "sys", "power", "mem_sleep"), "[s2idle]\n");

        await Run(() =>
        {
            using var context = Context(power: bus.Address);
            var page = new PowerPage(context);
            var view = page.View;
            Until(() => Named<ToggleSwitch>(view, "ChargeLimit").IsEffectivelyVisible || Named<Segmented>(view, "Profile").ItemCount == 3, "the power services");
            Until(() => Named<Segmented>(view, "Profile").ItemCount == 3 && Named<ComboBox>(view, "Lid").IsEffectivelyVisible
                && Named<ToggleSwitch>(view, "ChargeLimit").Content as string == "Stop charging at 80%", "the laptop");

            // The profile is the daemon's.
            var profile = Named<Segmented>(view, "Profile");
            Assert.Equal("balanced", (profile.SelectedItem as SegmentedItem)?.Tag);
            profile.SelectedIndex = 2;
            Until(() => profiles.ActiveProfile == "performance", "performance");
            Until(() => Named<TextBlock>(view, "ProfileNote").IsVisible, "the note");
            Assert.Equal("Uses more power and runs warmer.", Named<TextBlock>(view, "ProfileNote").Text);

            // Times, plugged in and on battery, into the session's file.
            Assert.Equal(10L, (Named<ComboBox>(view, "ScreenOffPlugged").SelectedItem as ComboBoxItem)?.Tag);
            Named<ComboBox>(view, "ScreenOffPlugged").SelectedItem = Named<ComboBox>(view, "ScreenOffPlugged").Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, 0L));
            Assert.Contains("[idle.plugged]\noff = 0", SessionFile, StringComparison.Ordinal);
            Named<ComboBox>(view, "ScreenOffBattery").SelectedItem = Named<ComboBox>(view, "ScreenOffBattery").Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, 2L));
            Assert.Contains("[idle.battery]\noff = 2", SessionFile, StringComparison.Ordinal);

            // Sleep when idle: off here, and its times hidden, until turned on.
            var sleeps = Named<ToggleSwitch>(view, "SleepWhenIdle");
            Assert.False(sleeps.IsChecked);
            Assert.False(Named<ComboBox>(view, "SleepPlugged").IsEffectivelyVisible);
            sleeps.IsChecked = true;
            Assert.Contains("[sleep]\nwhen-idle = \"on\"", SessionFile, StringComparison.Ordinal);
            Assert.True(Named<ComboBox>(view, "SleepPlugged").IsEffectivelyVisible);

            // The power key is the shell's; the lid the session's.
            var key = Named<ComboBox>(view, "PowerKey");
            key.SelectedItem = key.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "sleep"));
            Assert.Contains("[power]\nkey = \"sleep\"", ShellFile, StringComparison.Ordinal);
            var lid = Named<ComboBox>(view, "Lid");
            lid.SelectedItem = lid.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "lock"));
            Assert.Contains("[lid]\nclosed = \"lock\"", SessionFile, StringComparison.Ordinal);

            // The charge limit is UPower's.
            Named<ToggleSwitch>(view, "ChargeLimit").IsChecked = true;
            Until(() => battery.Values.ChargeThresholdEnabled, "the limit on");

            // A value the page does not offer is shown as it is.
            _folder.Write(_folder.User("session", "session.toml"), "version = 1\n[idle.plugged]\noff = 7\n");
            context.Session.Reload();
            page.Refresh();
            Assert.Equal(7L, (Named<ComboBox>(view, "ScreenOffPlugged").SelectedItem as ComboBoxItem)?.Tag);
            Assert.Equal("7 minutes", (Named<ComboBox>(view, "ScreenOffPlugged").SelectedItem as ComboBoxItem)?.Content);

            page.Defaults();
            Assert.DoesNotContain("off = 7", SessionFile, StringComparison.Ordinal);
            Assert.DoesNotContain("key =", ShellFile, StringComparison.Ordinal);
            Assert.True(battery.Values.ChargeThresholdEnabled, "Defaults leaves the system's settings");
            page.Closing();
        });
    }

    [Fact]
    public Task ADesktopsPowerPageHasNoBatteryOrLid() => Run(() =>
    {
        using var context = Context();
        var page = new PowerPage(context);
        var view = page.View;
        Settle();
        Assert.False(Named<ComboBox>(view, "Lid").IsEffectivelyVisible);
        Assert.False(Named<ToggleSwitch>(view, "ChargeLimit").IsEffectivelyVisible);
        Assert.False(Named<Segmented>(view, "Profile").IsEffectivelyVisible);
        Assert.False(Named<ComboBox>(view, "ScreenOffBattery").IsEffectivelyVisible);
        // Nothing readable about sleep: on.
        Assert.True(Named<ToggleSwitch>(view, "SleepWhenIdle").IsChecked);
        page.Closing();
    });

    [Theory]
    [InlineData("s2idle [deep]\n", false, false)]
    [InlineData("[s2idle]\n", false, true)]
    [InlineData("[s2idle]\n", true, false)]
    public void SleepIsAutomaticAsTheSessionDecides(string modes, bool lowPower, bool s2idleOnly)
    {
        var sys = Path.Combine(_folder.Root, "sys");
        _folder.Write(Path.Combine(sys, "power", "mem_sleep"), modes);
        Directory.CreateDirectory(Path.Combine(sys, "bus", "acpi", "devices", lowPower ? "PNP0D80:00" : "PNP0C0A:00"));
        Assert.Equal(s2idleOnly, PowerPage.S2idleOnly(sys));
    }

    [Fact]
    public Task TheRegionPageWritesTheLanguageForTheNextLogin() => Run(() =>
    {
        using var context = Context();
        var page = new RegionPage(context);
        var view = page.View;
        var conf = Path.Combine(_folder.Root, "config", "locale.conf");

        // Installed languages only, by their own names; now English, from the session.
        var language = Named<ComboBox>(view, "Language");
        Assert.Equal(["en_US.UTF-8", "ja_JP.UTF-8"], language.Items.OfType<ComboBoxItem>().Select(i => i.Tag));
        Assert.Equal("en_US.UTF-8", (language.SelectedItem as ComboBoxItem)?.Tag);
        Assert.Equal("日本語 (日本) · ja_JP.UTF-8", language.Items.OfType<ComboBoxItem>().Last().Content);
        Assert.False(Named<Grid>(view, "Pending").IsVisible);
        Assert.False(File.Exists(conf));

        // Japanese: in the file, and not until the next login, which the page offers.
        language.SelectedIndex = 1;
        Assert.EndsWith("\nLANG=ja_JP.UTF-8\n", _folder.Read(conf), StringComparison.Ordinal);
        Assert.True(Named<Grid>(view, "Pending").IsVisible);
        Click(Named<Button>(view, "LogOut"));
        Assert.Equal(1, _loggedOut);

        // Formats: English ones in a Japanese session, then the language's again.
        var formats = Named<ComboBox>(view, "Formats");
        Assert.Equal("", (formats.SelectedItem as ComboBoxItem)?.Tag);
        Assert.Equal("Same as the language", formats.Items.OfType<ComboBoxItem>().First().Content);
        formats.SelectedItem = formats.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "en_US.UTF-8"));
        var text = _folder.Read(conf);
        Assert.Contains("LANG=ja_JP.UTF-8\nLC_TIME=en_US.UTF-8\nLC_NUMERIC=en_US.UTF-8\n", text, StringComparison.Ordinal);
        Assert.Contains("LC_PAPER=en_US.UTF-8", text, StringComparison.Ordinal);
        formats.SelectedIndex = 0;
        Assert.DoesNotContain("LC_", _folder.Read(conf), StringComparison.Ordinal);

        // Once logged in again with it, nothing waits.
        _variables["LANG"] = "ja_JP.utf8";
        page.Refresh();
        Assert.False(Named<Grid>(view, "Pending").IsVisible);

        // Defaults: the system's language at the next login.
        page.Defaults();
        Assert.False(File.Exists(conf));
    });

    [Fact]
    public Task FormatsAloneKeepALanguageInTheFile() => Run(() =>
    {
        using var context = Context();
        var page = new RegionPage(context);
        var formats = Named<ComboBox>(page.View, "Formats");
        formats.SelectedItem = formats.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "ja_JP.UTF-8"));
        // Without LANG, the session would unset it.
        Assert.Contains("LANG=en_US.UTF-8\n", _folder.Read(Path.Combine(_folder.Root, "config", "locale.conf")), StringComparison.Ordinal);
    });

    [Fact]
    public Task TheClockAndTheHanFormsAreWritten() => Run(() =>
    {
        using var context = Context();
        var page = new RegionPage(context);
        var view = page.View;

        var clock = Named<ToggleSwitch>(view, "Clock24");
        Assert.True(clock.IsChecked);
        clock.IsChecked = false;
        Assert.Contains("[clock]\n24-hour = false", ShellFile, StringComparison.Ordinal);
        var first = Named<ComboBox>(view, "FirstDay");
        Assert.Equal("As the language has it (Sunday)", first.Items.OfType<ComboBoxItem>().First().Content);
        first.SelectedItem = first.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "monday"));
        Assert.Contains("first-day = \"monday\"", ShellFile, StringComparison.Ordinal);

        var han = Named<ComboBox>(view, "Han");
        Assert.Equal("ja", (han.SelectedItem as ComboBoxItem)?.Tag);
        han.SelectedItem = han.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Tag, "zh-CN"));
        Assert.Contains("[appearance]\nhan = \"zh-CN\"", CompFile, StringComparison.Ordinal);
        var rule = Reika.Settings.Files.HanRule.PathIn(Path.Combine(_folder.Root, "config"));
        Assert.Contains("Noto Sans CJK SC", _folder.Read(rule), StringComparison.Ordinal);

        page.Defaults();
        Assert.DoesNotContain("han =", CompFile, StringComparison.Ordinal);
        Assert.DoesNotContain("first-day", ShellFile, StringComparison.Ordinal);
        Assert.False(File.Exists(rule));
        Assert.True(clock.IsChecked);
        Assert.Equal("ja", (han.SelectedItem as ComboBoxItem)?.Tag);
    });

    [Fact]
    public Task AFileWithAMistakeWritesNoHanRule() => Run(() =>
    {
        _folder.Write(_folder.User("comp", "config.toml"), "version = 1\n[appearance\n");
        using var context = Context();
        var page = new RegionPage(context);
        var han = Named<ComboBox>(page.View, "Han");
        Assert.False(han.IsEnabled);
        Assert.False(File.Exists(Reika.Settings.Files.HanRule.PathIn(Path.Combine(_folder.Root, "config"))));
    });

    [Fact]
    public Task APreviewLeftByACrashIsPutBackAtTheNextStart() => Run(() =>
    {
        // A preview of the left edge, from a file without [panel], then a crash.
        _folder.Write(PreviewCopy, "");
        _folder.Write(_folder.User("shell", "shell.toml"), "version = 1\n[panel]\nedge = \"left\"\n[icons]\ntheme = \"Papirus\"\n");
        using var context = Context();
        var page = new PanelPage(context);
        Assert.False(page.Previewing);
        Assert.False(File.Exists(PreviewCopy));
        Assert.Equal("version = 1\n[panel]\n[icons]\ntheme = \"Papirus\"\n", ShellFile);
    });
}


/// <summary>A stand-in for the compositor's displays: it records what the page asks.</summary>
sealed class StandInDisplays(IReadOnlyList<Display> current) : IDisplayService
{
    public event Action<IReadOnlyList<Display>>? Changed;
    public event Action<ApplyOutcome>? Applied;
    public event Action<TrialOutcome>? TrialEnded;

    public bool Available => true;
    public IReadOnlyList<Display> Current { get; private set; } = current;
    public List<IReadOnlyList<Display>> Asked { get; } = [];
    public List<string> Answers { get; } = [];

    public void Apply(IReadOnlyList<Display> layout, int seconds)
    {
        Assert.Equal(DisplaysPage.TrialSeconds, seconds);
        Asked.Add(layout);
    }

    public void Keep() => Answers.Add("keep");

    public void Revert() => Answers.Add("revert");

    /// <summary>The compositor uses a layout.</summary>
    public void Use(IReadOnlyList<Display> layout)
    {
        Current = layout;
        Changed?.Invoke(layout);
    }

    public void Answer(ApplyOutcome outcome) => Applied?.Invoke(outcome);

    public void End(TrialOutcome outcome) => TrialEnded?.Invoke(outcome);

    public void Dispose()
    {
    }
}

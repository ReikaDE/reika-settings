// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Reika.Desktop;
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

    SettingsContext Context(KeyboardSetting? system = null, IDisplayService? displays = null)
    {
        var xdg = new XdgEnvironment { DataHome = Path.Combine(_folder.Root, "data"), DataDirs = [], Home = _folder.Root };
        return new SettingsContext(_folder.Comp(), _folder.Shell(), xdg)
        {
            Xkb = new(KeyboardTests.SampleCatalog()),
            KeyboardFallback = () => system ?? new KeyboardSetting("us", "", "", ""),
            // Never the session's compositor: a page test that needs displays gives its own.
            Displays = () => displays,
            StateFolder = Path.Combine(_folder.Root, "state", "reika", "settings"),
        };
    }

    static string Text(Control control) =>
        string.Join(" ", control.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));

    static void Click(Button button) => button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    static T Named<T>(Control root, string name) where T : Control
        => root.GetLogicalDescendants().OfType<T>().First(c => c.Name == name);

    string CompFile => _folder.Read(_folder.User("comp", "config.toml"));

    string ShellFile => _folder.Read(_folder.User("shell", "shell.toml"));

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
        Assert.Equal("Changes take effect when you apply them.", Named<TextBlock>(footer, "DisplaysNote").Text);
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

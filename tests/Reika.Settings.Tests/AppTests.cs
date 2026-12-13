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

    SettingsContext Context(KeyboardSetting? system = null)
    {
        var xdg = new XdgEnvironment { DataHome = Path.Combine(_folder.Root, "data"), DataDirs = [], Home = _folder.Root };
        return new SettingsContext(_folder.Comp(), _folder.Shell(), xdg)
        {
            Xkb = new(KeyboardTests.SampleCatalog()),
            KeyboardFallback = () => system ?? new KeyboardSetting("us", "", "", ""),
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
}

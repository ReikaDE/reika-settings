// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Reika.Desktop;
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

    SettingsContext Context()
    {
        var xdg = new XdgEnvironment { DataHome = Path.Combine(_folder.Root, "data"), DataDirs = [], Home = _folder.Root };
        return new SettingsContext(_folder.Comp(), _folder.Shell(), xdg);
    }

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
}

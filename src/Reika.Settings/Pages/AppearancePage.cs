// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Reika.Config;
using Reika.Settings.Files;
using Reika.UI.Controls;

namespace Reika.Settings.Pages;

/// <summary>
/// Appearance: the theme (the compositor's <c>[appearance] theme</c>, which
/// the shell exports to GTK, Qt, and the portal), the wallpaper and the
/// icon theme (the shell's), the cursor's theme and size, and Reduce motion
/// (the compositor's animations). The guide's sunset schedule, text size,
/// fonts, and lock-screen scanlines wait for their features (M6, "Left out
/// of M6").
/// </summary>
sealed class AppearancePage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "appearance";
    public override PageGroup Group => PageGroup.Personalization;
    public override string Glyph => "moon";
    public override string Title => Strings.PageAppearance;
    public override IReadOnlyList<SettingsSource> Sources => [Context.Comp, Context.Shell];

    /// <summary>Cursor sizes offered, in logical pixels.</summary>
    static readonly long[] CursorSizes = [24, 32, 48, 64];

    Segmented _theme = null!;
    WrapPanel _wallpapers = null!;
    ComboBox _icons = null!;
    ComboBox _cursor = null!;
    Segmented _cursorSize = null!;
    ToggleSwitch _reduceMotion = null!;
    IReadOnlyList<InstalledTheme> _iconThemes = [];
    IReadOnlyList<InstalledTheme> _cursorThemes = [];
    IReadOnlyList<string> _pictures = [];
    bool _refreshing;

    protected override Control Build()
    {
        _theme = new Segmented { Name = "Theme", AutoScrollToSelectedItem = false };
        _theme.Items.Add(Item(() => Strings.AppearanceThemeNight));
        _theme.Items.Add(Item(() => Strings.AppearanceThemeSmog));
        _theme.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _theme.SelectedIndex < 0)
                return;
            var id = _theme.SelectedIndex == 0 ? "night" : "smog";
            Change($"theme {id}", () => Context.Comp.Set("appearance", "theme", ConfigEditor.String(id)));
        };

        _wallpapers = new WrapPanel { Name = "Wallpapers", ItemSpacing = 8, LineSpacing = 8, MaxWidth = 520 };
        _pictures = Pictures.Find(Context.Xdg);

        _iconThemes = Themes.Icons(Context.Xdg);
        // Themes go by their own names (and the default item with them).
        _icons = new ComboBox { Name = "IconTheme", MinWidth = 240 }.AsData();
        _icons.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _icons.SelectedItem is not ComboBoxItem { Tag: string id })
                return;
            Change($"icon theme {id}", () => Context.Shell.Set("icons", "theme", ConfigEditor.String(id)));
        };

        _cursorThemes = Themes.Cursors(Context.Xdg);
        _cursor = new ComboBox { Name = "CursorTheme", MinWidth = 240 }.AsData();
        _cursor.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _cursor.SelectedItem is not ComboBoxItem { Tag: string id })
                return;
            Change($"cursor theme {(id.Length == 0 ? "default" : id)}", () => Context.Comp.Set("cursor", "theme", ConfigEditor.String(id)));
        };
        _cursorSize = new Segmented { Name = "CursorSize", AutoScrollToSelectedItem = false };
        foreach (var size in CursorSizes)
            _cursorSize.Items.Add(new SegmentedItem { Content = $"{size}", Classes = { "mono" } });
        _cursorSize.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _cursorSize.SelectedIndex < 0)
                return;
            var size = CursorSizes[_cursorSize.SelectedIndex];
            Change($"cursor size {size}", () => Context.Comp.Set("cursor", "size", ConfigEditor.Integer(size)));
        };

        _reduceMotion = new ToggleSwitch { Name = "ReduceMotion" };
        _reduceMotion.Bind(ContentControl.ContentProperty, Reika.Localization.Localization.Observe(() => Strings.AppearanceReduceMotionOn));
        _reduceMotion.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var animations = _reduceMotion.IsChecked != true;
            Change($"animations {(animations ? "on" : "off")}", () => Context.Comp.Set("windows", "animations", ConfigEditor.Bool(animations)));
        };

        return new StackPanel
        {
            Children =
            {
                Ui.Section(() => Strings.AppearanceThemeSection,
                    Setting(() => Strings.AppearanceTheme, Ui.Field(() => Strings.AppearanceTheme, _theme, () => Strings.AppearanceThemeHint))),
                Ui.Section(() => Strings.AppearanceDesktopSection,
                    Setting(() => Strings.AppearanceWallpaper, Ui.Field(() => Strings.AppearanceWallpaper, _wallpapers)),
                    Setting(() => Strings.AppearanceIcons, Ui.Field(() => Strings.AppearanceIcons, _icons))),
                Ui.Section(() => Strings.AppearancePointerSection,
                    Setting(() => Strings.AppearanceCursor, Ui.Field(() => Strings.AppearanceCursor, _cursor)),
                    Setting(() => Strings.AppearanceCursorSize, Ui.Field(() => Strings.AppearanceCursorSize, _cursorSize, () => Strings.AppearanceCursorSizeHint))),
                Ui.Section(() => Strings.AppearanceMotionSection,
                    Setting(() => Strings.AppearanceReduceMotion, Ui.Field(() => Strings.AppearanceReduceMotion, _reduceMotion, () => Strings.AppearanceReduceMotionHint))),
            },
        };
    }

    static SegmentedItem Item(Func<string> text)
    {
        var item = new SegmentedItem();
        item.Bind(ContentControl.ContentProperty, Reika.Localization.Localization.Observe(text));
        return item;
    }

    public override void Refresh()
    {
        _refreshing = true;
        try
        {
            var comp = Context.Comp;
            var shell = Context.Shell;
            _theme.SelectedIndex = comp.Get("appearance.theme", "night") == "smog" ? 1 : 0;
            _theme.IsEnabled = comp.Writable;

            FillThemes(_icons, _iconThemes, shell.Get("icons.theme", "breeze"), null);
            _icons.IsEnabled = shell.Writable;
            FillThemes(_cursor, _cursorThemes, comp.Get("cursor.theme", ""), () => Strings.AppearanceCursorDefault);
            _cursor.IsEnabled = comp.Writable;

            var size = comp.Get("cursor.size", 0L);
            _cursorSize.SelectedIndex = Math.Max(0, Array.IndexOf(CursorSizes, size == 0 ? 24 : size));
            _cursorSize.IsEnabled = comp.Writable;

            _reduceMotion.IsChecked = !comp.Get("windows.animations", true);
            _reduceMotion.IsEnabled = comp.Writable;

            FillWallpapers(shell.Get("desktop.wallpaper", ""), shell.Writable);
        }
        finally
        {
            _refreshing = false;
        }
    }

    public override void Defaults() => Change("defaults", () =>
    {
        Context.Comp.Remove(("appearance", "theme"), ("cursor", "theme"), ("cursor", "size"), ("windows", "animations"));
        Context.Shell.Remove(("desktop", "wallpaper"), ("icons", "theme"));
    });

    /// <summary>The themes, with the one in effect chosen; one that is not installed is listed by its name.</summary>
    static void FillThemes(ComboBox box, IReadOnlyList<InstalledTheme> themes, string current, Func<string>? defaultName)
    {
        List<ComboBoxItem> items = [];
        if (defaultName is not null)
        {
            var item = new ComboBoxItem { Tag = "" };
            item.Bind(ContentControl.ContentProperty, Reika.Localization.Localization.Observe(defaultName));
            items.Add(item);
        }
        foreach (var theme in themes)
            items.Add(new ComboBoxItem { Content = theme.Name, Tag = theme.Id });
        if (current.Length > 0 && !themes.Any(t => t.Id == current))
            items.Add(new ComboBoxItem { Content = current, Tag = current });
        Ui.Choices(box, items, current);
    }

    void FillWallpapers(string current, bool writable)
    {
        _wallpapers.Children.Clear();
        _wallpapers.Children.Add(Tile("", SkylineTile(), () => Strings.AppearanceWallpaperSkyline, current, writable));
        var pictures = current.Length > 0 && !_pictures.Contains(current) ? _pictures.Prepend(current) : _pictures;
        foreach (var picture in pictures)
            _wallpapers.Children.Add(Tile(picture, Thumbnail(picture), () => Path.GetFileNameWithoutExtension(picture), current, writable));
    }

    Button Tile(string path, Control picture, Func<string> name, string current, bool writable)
    {
        var tile = new Button { Content = picture, IsEnabled = writable, Classes = { "tile" } };
        tile.Res(Button.ThemeProperty, "Reika.Settings.Row");
        tile.Classes.Set("current", path == current);
        ToolTip.SetTip(tile, name());
        Avalonia.Automation.AutomationProperties.SetName(tile, name());
        tile.Click += (_, _) =>
            Change($"wallpaper {(path.Length == 0 ? "skyline" : path)}", () => Context.Shell.Set("desktop", "wallpaper", ConfigEditor.String(path)));
        return tile;
    }

    /// <summary>Reika's own wallpaper, as a small skyline in the theme's sky and city colors: the shell draws the real one.</summary>
    static Control SkylineTile()
    {
        var canvas = new Canvas { Width = 118, Height = 66, ClipToBounds = true };
        canvas.Res(Panel.BackgroundProperty, "Reika.Brush.SkyMid");
        var haze = new Border { Width = 118, Height = 22 };
        haze.Res(Border.BackgroundProperty, "Reika.Brush.SkyHaze");
        Canvas.SetTop(haze, 44);
        canvas.Children.Add(haze);
        (double X, double W, double H, string Token)[] towers =
        [
            (0, 16, 34, "CityFar"), (14, 12, 48, "CityFar"), (30, 20, 30, "CityFar"), (54, 14, 56, "CityFar"),
            (70, 18, 38, "CityFar"), (90, 12, 50, "CityFar"), (100, 18, 32, "CityFar"),
            (6, 18, 22, "CityNear"), (38, 22, 18, "CityNear"), (76, 20, 24, "CityNear"), (104, 14, 16, "CityNear"),
        ];
        foreach (var (x, w, h, token) in towers)
        {
            var tower = new Border { Width = w, Height = h };
            tower.Res(Border.BackgroundProperty, "Reika.Brush." + token);
            Canvas.SetLeft(tower, x);
            Canvas.SetTop(tower, 66 - h);
            canvas.Children.Add(tower);
        }
        var sign = new Border { Width = 3, Height = 14 };
        sign.Res(Border.BackgroundProperty, "Reika.Brush.Magenta");
        Canvas.SetLeft(sign, 58);
        Canvas.SetTop(sign, 16);
        canvas.Children.Add(sign);
        return canvas;
    }

    /// <summary>Thumbnails made so far, by path: the page refreshes after each change.</summary>
    static readonly Dictionary<string, Task<Bitmap?>> Made = new(StringComparer.Ordinal);

    /// <summary>A picture, made small away from the UI thread.</summary>
    static Control Thumbnail(string path)
    {
        var image = new Image { Width = 118, Height = 66, Stretch = Stretch.UniformToFill };
        if (!Made.TryGetValue(path, out var made))
            Made[path] = made = Task.Run(() => Decode(path));
        if (made.IsCompletedSuccessfully)
            image.Source = made.Result;
        else
            made.ContinueWith(t => Dispatcher.UIThread.Post(() => image.Source = t.Result), TaskScheduler.Default);
        return image;
    }

    static Bitmap? Decode(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, 236);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Log.Write($"page appearance: no thumbnail for {path}: {e.Message}");
            return null;
        }
    }
}

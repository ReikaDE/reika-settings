// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Reika.Config;
using Reika.Settings.Files;
using Reika.UI.Controls;
using Tomlyn.Model;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Window behavior: the window switcher's layout (the shell's
/// <c>[switcher] layout</c>) and whether it has minimized windows (the
/// compositor's <c>[switcher] minimized</c>), the title bar buttons of programs that draw their own
/// (the shell's <c>[titlebar] buttons</c>, which it gives to GTK through
/// GSettings, M6 decision 6), the gaps between snapped windows, the
/// desktops and their names, and tearing (the compositor's). Animations are
/// Appearance's Reduce motion. The guide's shortcuts with "Try it", focus,
/// titlebar double-click, and custom tiles wait for their features (M6,
/// "Left out of M6").
/// </summary>
sealed class WindowsPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "windows";
    public override PageGroup Group => PageGroup.Personalization;
    public override string Glyph => "window";
    public override string Title => Strings.PageWindows;
    public override IReadOnlyList<SettingsSource> Sources => [Context.Comp, Context.Shell];

    /// <summary>The switcher's layouts, as the shell's file writes them.</summary>
    static readonly string[] Layouts = ["thumbnails", "icons", "list"];

    /// <summary>The title button choices offered, as the shell's file writes them.</summary>
    static readonly string[] Buttons = ["minimize,maximize,close", "minimize,close", "maximize,close", "close"];

    /// <summary>The compositor's limit.</summary>
    const int MaxDesktops = 6;

    /// <summary>The gaps a switch turned on gives.</summary>
    const long DefaultGaps = 8;

    Segmented _layout = null!;
    ToggleSwitch _minimized = null!;
    ComboBox _buttons = null!;
    ToggleSwitch _gaps = null!;
    Segmented _count = null!;
    StackPanel _names = null!;
    ToggleSwitch _tearing = null!;
    long _gapsShown = DefaultGaps;
    bool _refreshing;

    protected override Control Build()
    {
        _layout = new Segmented { Name = "SwitcherLayout", AutoScrollToSelectedItem = false };
        foreach (var text in (Func<string>[])[() => Strings.WindowsSwitcherThumbnails, () => Strings.WindowsSwitcherIcons, () => Strings.WindowsSwitcherList])
        {
            var item = new SegmentedItem();
            item.Bind(ContentControl.ContentProperty, L.Observe(text));
            _layout.Items.Add(item);
        }
        _layout.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _layout.SelectedIndex < 0)
                return;
            var layout = Layouts[_layout.SelectedIndex];
            Change($"switcher layout {layout}", () => Context.Shell.Set("switcher", "layout", ConfigEditor.String(layout)));
        };

        _minimized = new ToggleSwitch { Name = "SwitcherMinimized" };
        _minimized.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.WindowsSwitcherMinimizedOn));
        _minimized.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var on = _minimized.IsChecked == true;
            Change($"switcher minimized {(on ? "on" : "off")}", () => Context.Comp.Set("switcher", "minimized", ConfigEditor.Bool(on)));
        };

        _buttons = new ComboBox { Name = "TitleButtons", MinWidth = 280 };
        _buttons.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _buttons.SelectedItem is ComboBoxItem { Tag: string buttons })
                Change($"title buttons {buttons}", () => Context.Shell.Set("titlebar", "buttons", ConfigEditor.String(buttons)));
        };

        _gaps = new ToggleSwitch { Name = "Gaps" };
        _gaps.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.WindowsGapsOn(_gapsShown)));
        _gaps.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var gaps = _gaps.IsChecked == true ? DefaultGaps : 0;
            Change($"gaps {gaps}", () => Context.Comp.Set("windows", "gaps", ConfigEditor.Integer(gaps)));
        };

        _count = new Segmented { Name = "DesktopCount", AutoScrollToSelectedItem = false };
        for (var i = 1; i <= MaxDesktops; i++)
            _count.Items.Add(new SegmentedItem { Content = $"{i}", Classes = { "mono" } });
        _count.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _count.SelectedIndex < 0)
                return;
            WriteDesktops(_count.SelectedIndex + 1, Names());
        };
        _names = new StackPanel { Name = "DesktopNames", Spacing = 6 };

        _tearing = new ToggleSwitch { Name = "Tearing" };
        _tearing.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.WindowsTearingOn));
        _tearing.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var on = _tearing.IsChecked == true;
            Change($"tearing {(on ? "on" : "off")}", () => Context.Comp.Set("windows", "tearing", ConfigEditor.Bool(on)));
        };

        return new StackPanel
        {
            Children =
            {
                Ui.Section(() => Strings.WindowsSwitcherSection,
                    Setting(() => Strings.WindowsSwitcherLayout, Ui.Field(() => Strings.WindowsSwitcherLayout, _layout, () => Strings.WindowsSwitcherLayoutHint)),
                    Setting(() => Strings.WindowsSwitcherMinimized, Ui.Field(() => Strings.WindowsSwitcherMinimized, _minimized))),
                Ui.Section(() => Strings.WindowsTitleSection,
                    Setting(() => Strings.WindowsButtons, Ui.Field(() => Strings.WindowsButtons, _buttons, () => Strings.WindowsButtonsHint))),
                Ui.Section(() => Strings.WindowsSnapSection,
                    Setting(() => Strings.WindowsGaps, Ui.Field(() => Strings.WindowsGaps, _gaps, () => Strings.WindowsGapsHint))),
                Ui.Section(() => Strings.WindowsDesktopsSection,
                    Setting(() => Strings.WindowsDesktopCount, Ui.Field(() => Strings.WindowsDesktopCount, _count, () => Strings.WindowsDesktopCountHint)),
                    Setting(() => Strings.WindowsDesktopNames, Ui.Field(() => Strings.WindowsDesktopNames, _names, () => Strings.WindowsDesktopNamesHint))),
                Ui.Section(() => Strings.WindowsGamesSection,
                    Setting(() => Strings.WindowsTearing, Ui.Field(() => Strings.WindowsTearing, _tearing, () => Strings.WindowsTearingHint))),
            },
        };
    }

    public override void Refresh()
    {
        _refreshing = true;
        try
        {
            var comp = Context.Comp;
            var shell = Context.Shell;

            _layout.SelectedIndex = Array.IndexOf(Layouts, shell.Get("switcher.layout", Layouts[0]));
            _layout.IsEnabled = shell.Writable;
            _minimized.IsChecked = comp.Get("switcher.minimized", true);
            _minimized.IsEnabled = comp.Writable;

            var buttons = shell.Get("titlebar.buttons", Buttons[0]);
            List<ComboBoxItem> items = [];
            foreach (var choice in Buttons)
            {
                var item = new ComboBoxItem { Tag = choice };
                item.Bind(ContentControl.ContentProperty, L.Observe(() => ButtonsName(choice)));
                items.Add(item);
            }
            if (!Buttons.Contains(buttons))
                items.Add(new ComboBoxItem { Content = buttons, Tag = buttons });
            Ui.Choices(_buttons, items, buttons);
            _buttons.IsEnabled = shell.Writable;

            var gaps = comp.Get("windows.gaps", DefaultGaps);
            _gapsShown = gaps > 0 ? gaps : DefaultGaps;
            _gaps.Content = Strings.WindowsGapsOn(_gapsShown);
            _gaps.IsChecked = gaps > 0;
            _gaps.IsEnabled = comp.Writable;

            var names = NamesInFile();
            var count = (int)Math.Clamp(Math.Max(comp.Get("desktops.count", 4L), names.Count), 1, MaxDesktops);
            _count.SelectedIndex = count - 1;
            _count.IsEnabled = comp.Writable;
            ShowNames(count, names, comp.Writable);

            _tearing.IsChecked = comp.Get("windows.tearing", true);
            _tearing.IsEnabled = comp.Writable;
        }
        finally
        {
            _refreshing = false;
        }
    }

    static string ButtonsName(string buttons) => buttons switch
    {
        "minimize,maximize,close" => Strings.WindowsButtonsAll,
        "minimize,close" => Strings.WindowsButtonsMinimize,
        "maximize,close" => Strings.WindowsButtonsMaximize,
        _ => Strings.WindowsButtonsClose,
    };

    List<string> NamesInFile() => Context.Comp.Get("desktops.names", new TomlArray()).OfType<string>().ToList();

    /// <summary>A field per desktop, with its name or none; a field being typed in keeps its text.</summary>
    void ShowNames(int count, List<string> names, bool writable)
    {
        while (_names.Children.Count > count)
            _names.Children.RemoveAt(_names.Children.Count - 1);
        while (_names.Children.Count < count)
        {
            var number = _names.Children.Count + 1;
            var box = new TextBox { Name = $"DesktopName{number}", Width = 240, MaxLength = 40 };
            box.Bind(TextBox.PlaceholderTextProperty, L.Observe(() => Strings.WindowsDesktopPlaceholder(number)));
            box.LostFocus += (_, _) => WriteNames();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    WriteNames();
                    e.Handled = true;
                }
            };
            _names.Children.Add(box);
        }
        for (var i = 0; i < count; i++)
        {
            var box = (TextBox)_names.Children[i];
            box.IsEnabled = writable;
            if (!box.IsFocused)
                box.Text = i < names.Count ? names[i] : "";
        }
    }

    /// <summary>The names typed, one per desktop shown.</summary>
    List<string> Names() => _names.Children.OfType<TextBox>().Select(b => b.Text?.Trim() ?? "").ToList();

    void WriteNames()
    {
        if (_refreshing)
            return;
        var names = Trimmed(Names(), _names.Children.Count);
        if (names.SequenceEqual(Trimmed(NamesInFile(), _names.Children.Count)))
            return;
        WriteDesktops(_names.Children.Count, names);
    }

    /// <summary>
    /// The count and the names in one write. Names past the count go (the
    /// compositor would add desktops for them), and so do empty ones at
    /// the end.
    /// </summary>
    void WriteDesktops(int count, List<string> names)
    {
        var kept = Trimmed(names, count);
        Change($"desktops {count} [{string.Join(", ", kept)}]", () => Context.Comp.Set(
            ("desktops", "count", ConfigEditor.Integer(count)),
            ("desktops", "names", ConfigEditor.Array(kept))));
    }

    static List<string> Trimmed(List<string> names, int count)
    {
        var kept = names.Take(count).ToList();
        while (kept.Count > 0 && kept[^1].Length == 0)
            kept.RemoveAt(kept.Count - 1);
        return kept;
    }

    /// <summary>Writes a name being typed (the page is left or the window closes).</summary>
    public override void Flush()
    {
        if (_names is not null)
            WriteNames();
    }

    public override void Defaults() => Change("defaults", () =>
    {
        Context.Comp.Remove(("switcher", "minimized"), ("windows", "gaps"), ("windows", "tearing"), ("desktops", "count"), ("desktops", "names"));
        Context.Shell.Remove(("switcher", "layout"), ("titlebar", "buttons"));
    });
}

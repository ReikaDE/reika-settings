// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Reika.Config;
using Reika.Settings.Files;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Panel &amp; taskbar: the shell's <c>[panel]</c>, previewed and then
/// applied (M6 decision 8). Each change is written into <c>shell.toml</c>
/// at once, so the shell shows it, and the file as it was is kept in the
/// app's state folder: <b>Apply</b> keeps the changes, while <b>Reset</b>,
/// <b>Discard</b> (asked when the page is left), closing the app, and the
/// next start after a crash put it back. The primary display is chosen on
/// Displays. The guide's middle-click setting waits for the shell (M6,
/// "Left out of M6").
/// </summary>
sealed class PanelPage : SettingsPage
{
    static readonly string[] Edges = ["top", "bottom", "left", "right"];
    static readonly string[] OtherScreens = ["tasks", "full", "none"];
    static readonly string[] Groupings = ["always", "when-full", "never"];
    static readonly string[] PrimaryTasks = ["all", "screen"];

    /// <summary>The keys the page previews.</summary>
    static readonly (string Table, string Key)[] Keys =
    [
        ("panel", "edge"), ("panel", "thickness"), ("panel", "auto-hide"), ("panel", "other-screens"),
        ("panel", "grouping"), ("panel", "labels"), ("panel", "primary-tasks"),
    ];

    readonly Preview _preview;
    Segmented _edge = null!;
    SliderField _thickness = null!;
    ToggleSwitch _autoHide = null!;
    ComboBox _otherScreens = null!;
    Segmented _grouping = null!;
    TextBlock _groupingHint = null!;
    ToggleSwitch _labels = null!;
    Segmented _primaryTasks = null!;
    DockPanel? _footer;
    bool _refreshing;

    public PanelPage(SettingsContext context) : base(context)
    {
        _preview = new Preview(context.Shell, context.StateFolder, Keys);
        // A preview a crash left: the panel as it was before.
        if (_preview.Active)
            Restore("put back a preview left by an earlier run");
    }

    public override string Id => "panel";
    public override PageGroup Group => PageGroup.Personalization;
    public override string Glyph => "panel";
    public override string Title => Strings.PagePanel;
    public override PageApply Apply => PageApply.Preview;
    public override IReadOnlyList<SettingsSource> Sources => [Context.Shell];
    public override bool Previewing => _preview.Active;

    protected override Control Build()
    {
        _edge = Choice("PanelEdge", [() => Strings.PanelEdgeTop, () => Strings.PanelEdgeBottom, () => Strings.PanelEdgeLeft, () => Strings.PanelEdgeRight],
            i => Show($"edge {Edges[i]}", "edge", ConfigEditor.String(Edges[i])));
        _thickness = new SliderField("PanelThickness", 32, 64, 4, v => Strings.PanelPixels((long)Math.Round(v)),
            v => Show($"thickness {(long)Math.Round(v)}", "thickness", ConfigEditor.Integer((long)Math.Round(v))));
        _autoHide = Toggle("AutoHide", () => Strings.PanelAutoHideOn, on => Show($"auto-hide {(on ? "on" : "off")}", "auto-hide", ConfigEditor.Bool(on)));

        var displays = new Button { Name = "OpenDisplays" };
        displays.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.PanelOpenDisplays));
        displays.Click += (_, _) => Context.OpenPage?.Invoke("displays");
        var screen = Ui.Text(() => Strings.PanelScreenPrimary);
        screen.VerticalAlignment = VerticalAlignment.Center;
        var screenRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { screen, displays } };

        _otherScreens = new ComboBox { Name = "OtherScreens", MinWidth = 240 };
        foreach (var (value, name) in OtherScreens.Zip<string, Func<string>>([() => Strings.PanelOtherTasks, () => Strings.PanelOtherFull, () => Strings.PanelOtherNone]))
        {
            var item = new ComboBoxItem { Tag = value };
            item.Bind(ContentControl.ContentProperty, L.Observe(name));
            _otherScreens.Items.Add(item);
        }
        _otherScreens.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _otherScreens.SelectedItem is ComboBoxItem { Tag: string value })
                Show($"other screens {value}", "other-screens", ConfigEditor.String(value));
        };

        _grouping = Choice("Grouping", [() => Strings.PanelGroupingAlways, () => Strings.PanelGroupingWhenFull, () => Strings.PanelGroupingNever],
            i => Show($"grouping {Groupings[i]}", "grouping", ConfigEditor.String(Groupings[i])));
        var grouping = Ui.Field(() => Strings.PanelGrouping, _grouping, () => "");
        _groupingHint = ((StackPanel)grouping.Children[1]).Children.OfType<TextBlock>().Last();
        _labels = Toggle("Labels", () => Strings.PanelLabelsOn, on => Show($"labels {(on ? "on" : "off")}", "labels", ConfigEditor.Bool(on)));
        _primaryTasks = Choice("PrimaryTasks", [() => Strings.PanelTasksAll, () => Strings.PanelTasksScreen],
            i => Show($"primary tasks {PrimaryTasks[i]}", "primary-tasks", ConfigEditor.String(PrimaryTasks[i])));

        return new StackPanel
        {
            Children =
            {
                Ui.Section(() => Strings.PanelSection,
                    Setting(() => Strings.PanelEdge, Ui.Field(() => Strings.PanelEdge, _edge)),
                    Setting(() => Strings.PanelThickness, Ui.Field(() => Strings.PanelThickness, _thickness.View)),
                    Setting(() => Strings.PanelAutoHide, Ui.Field(() => Strings.PanelAutoHide, _autoHide, () => Strings.PanelAutoHideHint)),
                    Setting(() => Strings.PanelScreen, Ui.Field(() => Strings.PanelScreen, screenRow, () => Strings.PanelScreenHint)),
                    Setting(() => Strings.PanelOtherScreens, Ui.Field(() => Strings.PanelOtherScreens, _otherScreens, () => Strings.PanelOtherScreensHint))),
                Ui.Section(() => Strings.PanelTasksSection,
                    Setting(() => Strings.PanelGrouping, grouping),
                    Setting(() => Strings.PanelLabels, Ui.Field(() => Strings.PanelLabels, _labels, () => Strings.PanelLabelsHint)),
                    Setting(() => Strings.PanelTasks, Ui.Field(() => Strings.PanelTasks, _primaryTasks, () => Strings.PanelTasksHint))),
            },
        };
    }

    Segmented Choice(string name, Func<string>[] items, Action<int> write)
    {
        var segmented = new Segmented { Name = name, AutoScrollToSelectedItem = false };
        foreach (var text in items)
        {
            var item = new SegmentedItem();
            item.Bind(ContentControl.ContentProperty, L.Observe(text));
            segmented.Items.Add(item);
        }
        segmented.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && segmented.SelectedIndex >= 0)
                write(segmented.SelectedIndex);
        };
        return segmented;
    }

    ToggleSwitch Toggle(string name, Func<string> text, Action<bool> write)
    {
        var toggle = new ToggleSwitch { Name = name };
        toggle.Bind(ContentControl.ContentProperty, L.Observe(text));
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                write(toggle.IsChecked == true);
        };
        return toggle;
    }

    /// <summary>Writes a change for the shell to show, keeping the original first.</summary>
    void Show(string what, string key, string value)
    {
        var started = !_preview.Active;
        Change($"preview {what}", () =>
        {
            _preview.Begin();
            Context.Shell.Set("panel", key, value);
        });
        if (started)
            OnStateChanged();
    }

    public override void Refresh()
    {
        _refreshing = true;
        try
        {
            var shell = Context.Shell;
            var writable = shell.Writable;
            Select(_edge, Edges, shell.Get("panel.edge", "bottom"), writable);
            _thickness.Show(shell.Get("panel.thickness", 44L), writable);
            _autoHide.IsChecked = shell.Get("panel.auto-hide", false);
            _autoHide.IsEnabled = writable;
            _otherScreens.SelectedItem = _otherScreens.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, shell.Get("panel.other-screens", "tasks")));
            _otherScreens.IsEnabled = writable;
            var grouping = shell.Get("panel.grouping", "when-full");
            Select(_grouping, Groupings, grouping, writable);
            _groupingHint.Text = grouping switch
            {
                "always" => Strings.PanelGroupingAlwaysHint,
                "never" => Strings.PanelGroupingNeverHint,
                _ => Strings.PanelGroupingWhenFullHint,
            };
            _labels.IsChecked = shell.Get("panel.labels", true);
            _labels.IsEnabled = writable;
            Select(_primaryTasks, PrimaryTasks, shell.Get("panel.primary-tasks", "all"), writable);
        }
        finally
        {
            _refreshing = false;
        }
    }

    static void Select(Segmented segmented, string[] values, string value, bool writable)
    {
        segmented.SelectedIndex = Array.IndexOf(values, value);
        segmented.IsEnabled = writable;
    }

    /// <summary>Not offered: Reset puts the original back.</summary>
    public override void Defaults()
    {
    }

    public override void Flush() => _thickness?.Flush();

    /// <summary>Keeps the changes shown.</summary>
    public void Keep()
    {
        Flush();
        if (!_preview.Active)
            return;
        _preview.Keep();
        Log.Write("page panel: applied");
        OnStateChanged();
    }

    /// <summary>Puts the panel back as it was before the preview.</summary>
    public void Reset()
    {
        Flush();
        Restore("reset");
    }

    void Restore(string why)
    {
        try
        {
            if (_preview.Restore())
                Log.Write($"page panel: {why}");
            Context.Report(null);
        }
        catch (Exception e) when (e is ConfigException or IOException or UnauthorizedAccessException)
        {
            Log.Write($"page panel: {why}: not saved: {e.Message}");
            Context.Report(e.Message);
        }
        if (_edge is not null)
            Refresh();
        OnStateChanged();
    }

    public override void Closing()
    {
        Flush();
        if (_preview.Active)
            Restore("discarded: the window closed");
    }

    /// <summary>With changes only previewed, asks: Keep editing, Discard, or Apply.</summary>
    public override bool TryLeave(Action leave)
    {
        Flush();
        if (!_preview.Active || Context.ShowDialog is not { } show)
            return true;
        var text = new TextBlock { Name = "LeaveText", TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 360 };
        text.Bind(TextBlock.TextProperty, L.Observe(() => Strings.PanelLeaveText));
        var stay = DialogButton("KeepEditing", () => Strings.PanelKeepEditing, () =>
        {
            Log.Write("page panel: keep editing");
            show(null);
        });
        var discard = DialogButton("Discard", () => Strings.PanelDiscard, () =>
        {
            show(null);
            Restore("discarded");
            leave();
        });
        var apply = DialogButton("ApplyAndLeave", () => Strings.PanelApply, () =>
        {
            show(null);
            Keep();
            leave();
        });
        apply.Classes.Add("primary");
        var dialog = new DialogCard
        {
            Name = "LeaveDialog",
            Icon = "panel",
            Tone = DialogTone.Attention,
            Header = Strings.PanelLeaveTitle,
            Content = text,
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { stay, discard, apply } },
            MaxWidth = 440,
        };
        dialog.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => show(null));
        apply.Loaded += (_, _) => apply.Focus(Avalonia.Input.NavigationMethod.Tab);
        show(dialog);
        return false;
    }

    static Button DialogButton(string name, Func<string> text, Action click)
    {
        var button = new Button { Name = name };
        button.Bind(ContentControl.ContentProperty, L.Observe(text));
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The guide's preview footer: what the changes are, then Reset and Apply.</summary>
    public override Control Footer
    {
        get
        {
            if (_footer is null)
            {
                _footer = new DockPanel { Name = "PanelFooter" };
                var reset = new Button { Name = "Reset", Margin = new Thickness(8, 0, 0, 0) };
                reset.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.PanelReset));
                reset.Click += (_, _) => Reset();
                var apply = new Button { Name = "Apply", Classes = { "primary" }, Margin = new Thickness(8, 0, 0, 0) };
                apply.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.PanelApply));
                apply.Click += (_, _) => Keep();
                var icon = new Icon { Name = "PreviewIcon", Glyph = "warning", Size = 14, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                icon.Res(Icon.ForegroundProperty, "Reika.Brush.Amber");
                var note = new TextBlock { Name = "PanelNote", VerticalAlignment = VerticalAlignment.Center, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
                _footer.Children.Add(apply.Docked(Dock.Right));
                _footer.Children.Add(reset.Docked(Dock.Right));
                _footer.Children.Add(icon.Docked(Dock.Left));
                _footer.Children.Add(note);
                void ShowState()
                {
                    var previewing = _preview.Active;
                    reset.IsEnabled = apply.IsEnabled = previewing;
                    icon.IsVisible = previewing;
                    note.Text = previewing ? Strings.PanelPreviewing : Strings.PanelPreviewAtOnce;
                    note.Res(TextBlock.ForegroundProperty, previewing ? "Reika.Brush.Amber" : "Reika.Brush.InkMuted");
                }
                StateChanged += (_, _) => ShowState();
                L.LanguageChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(ShowState);
                ShowState();
            }
            return _footer;
        }
    }
}

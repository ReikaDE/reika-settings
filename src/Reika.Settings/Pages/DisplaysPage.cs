// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Reika.Settings.Files;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Displays: the arrangement (the guide's <c>DisplayArrangement</c>) over
/// the chosen display's settings. Nothing changes until Apply, which the
/// compositor runs as a trial (<c>reika_displays_v1</c>): it puts the
/// layout from before back after <see cref="TrialSeconds"/> unless "Keep
/// changes" is chosen, also when the app is gone or the screen shows
/// nothing. The compositor saves the layouts. Night light, below them, is in
/// the compositor's settings, and applies right away.
/// </summary>
sealed class DisplaysPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "displays";
    public override PageGroup Group => PageGroup.Hardware;
    public override string Glyph => "display";
    public override string Title => Strings.PageDisplays;
    public override PageApply Apply => PageApply.OnApply;
    public override IReadOnlyList<SettingsSource> Sources => [Context.Comp];

    /// <summary>How long a new layout lasts unless it is kept (the guide's 15 seconds).</summary>
    internal const int TrialSeconds = 15;

    /// <summary>The dialog's ticks, as the guide draws them.</summary>
    const int Ticks = 20;

    IDisplayService? _service;
    IReadOnlyList<Display> _current = [];
    IReadOnlyList<Display> _draft = [];
    string? _selected;
    bool _refreshing;
    bool _trying;
    string? _note;

    TextBlock _status = null!;
    DisplayArrangement _arrangement = null!;
    StackPanel _options = null!;
    TextBlock _heading = null!;
    ToggleSwitch _enabled = null!;
    Grid _enabledField = null!;
    TextBlock _enabledHint = null!;
    ComboBox _resolution = null!;
    ComboBox _refresh = null!;
    Segmented _scale = null!;
    Button _makePrimary = null!;
    TextBlock _isPrimary = null!;
    Grid _vrrField = null!;
    Segmented _vrr = null!;
    Segmented _bitDepth = null!;
    TextBlock _fixed = null!;
    Button _apply = null!;
    Button _reset = null!;
    TextBlock _footerNote = null!;
    DockPanel _footer = null!;
    NightLightSection _nightLight = null!;
    IReadOnlyList<double> _scales = [];

    static readonly VrrPolicy[] Policies = [VrrPolicy.Off, VrrPolicy.On, VrrPolicy.Fullscreen];
    static readonly int[] BitDepths = [8, 10];

    /// <summary>The layout as the page would apply it.</summary>
    internal IReadOnlyList<Display> Draft => _draft;

    /// <summary>A trial waits to be kept.</summary>
    internal bool Trying => _trying;

    protected override Control Build()
    {
        _status = new TextBlock { Name = "DisplaysStatus", Classes = { "muted" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 0, 0, 16) };
        _arrangement = new DisplayArrangement { Name = "Arrangement", Height = 240, HorizontalAlignment = HorizontalAlignment.Stretch };
        _arrangement.PropertyChanged += (_, e) =>
        {
            if (e.Property == DisplayArrangement.SelectedProperty && !_refreshing)
            {
                _selected = _arrangement.Selected;
                Refresh();
            }
        };
        _arrangement.Dropped += (name, x, y) => Edit($"move {name} to {x},{y}", DisplayLayout.Drop(_draft, name, x, y));
        var hint = Ui.Text(() => Strings.DisplaysArrangementHint, "hint");
        hint.FontSize = 12;
        var arrangement = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 0, 28), Children = { _arrangement, hint } };

        _enabled = new ToggleSwitch { Name = "DisplayEnabled" };
        _enabled.Bind(ToggleSwitch.OnContentProperty, L.Observe(() => Strings.SettingsOn));
        _enabled.Bind(ToggleSwitch.OffContentProperty, L.Observe(() => Strings.SettingsOff));
        _enabled.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing && Selected is { } d)
                Edit($"{d.Name} {(_enabled.IsChecked == true ? "on" : "off")}", DisplayLayout.Turn(_draft, d.Name, _enabled.IsChecked == true));
        };
        _enabledHint = new TextBlock { Classes = { "hint" }, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _enabledField = Ui.Field(() => Strings.DisplaysUse, new StackPanel { Spacing = 6, Children = { _enabled, _enabledHint } });

        _resolution = new ComboBox { Name = "DisplayResolution", MinWidth = 240 };
        _resolution.SelectionChanged += (_, _) =>
        {
            if (_refreshing || Selected is not { } d || _resolution.SelectedItem is not ComboBoxItem { Tag: (int w, int h) })
                return;
            if (d.Mode is { } m && (m.Width, m.Height) == (w, h))
                return;
            // The same rate as now if it has one, else its highest.
            var rates = DisplayLayout.Rates(d, w, h);
            var mode = rates.FirstOrDefault(r => d.Mode is { } now && Math.Abs(r.Refresh - now.Refresh) < 500) ?? rates[0];
            Edit($"{d.Name} {w}x{h}", DisplayLayout.With(_draft, d with { Mode = mode }));
        };
        _refresh = new ComboBox { Name = "DisplayRefresh", MinWidth = 240 };
        _refresh.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && Selected is { } d && _refresh.SelectedItem is ComboBoxItem { Tag: DisplayMode mode } && d.Mode != mode)
                Edit($"{d.Name} {mode.Hertz:0.###} Hz", DisplayLayout.With(_draft, d with { Mode = mode }));
        };
        _scale = new Segmented { Name = "DisplayScale", AutoScrollToSelectedItem = false };
        _scale.SelectionChanged += (_, _) =>
        {
            if (_refreshing || Selected is not { } d || _scale.SelectedIndex < 0 || _scale.SelectedIndex >= _scales.Count)
                return;
            var scale = _scales[_scale.SelectedIndex];
            if (Math.Abs(scale - d.Scale) > 1e-6)
                Edit($"{d.Name} scale {scale}", DisplayLayout.With(_draft, d with { Scale = scale }));
        };

        _makePrimary = new Button { Name = "MakePrimary" };
        _makePrimary.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DisplaysMakePrimary));
        _makePrimary.Click += (_, _) =>
        {
            if (Selected is { Enabled: true } d)
                Edit($"{d.Name} primary", _draft.Select(o => o with { Primary = o.Name == d.Name }).ToList());
        };
        _isPrimary = Ui.Text(() => Strings.DisplaysIsPrimary, "muted");
        _isPrimary.Name = "IsPrimary";
        _isPrimary.Margin = new Thickness(0, 6, 0, 0);
        var primary = new Panel { Children = { _makePrimary, _isPrimary } };

        _vrr = Choice("DisplayVrr", [() => Strings.DisplaysVrrOff, () => Strings.DisplaysVrrOn, () => Strings.DisplaysVrrFullscreen], i =>
        {
            if (Selected is { } d && d.Vrr != Policies[i])
                Edit($"{d.Name} vrr {Policies[i]}", DisplayLayout.With(_draft, d with { Vrr = Policies[i] }));
        });
        _vrrField = Ui.Field(() => Strings.DisplaysVrr, _vrr, () => Strings.DisplaysVrrHint);
        _bitDepth = Choice("DisplayBitDepth", [() => Strings.DisplaysBits(8), () => Strings.DisplaysBits(10)], i =>
        {
            if (Selected is { } d && d.BitDepth != BitDepths[i])
                Edit($"{d.Name} {BitDepths[i]} bits", DisplayLayout.With(_draft, d with { BitDepth = BitDepths[i] }));
        });
        _fixed = Ui.Text(() => Strings.DisplaysFixed, "hint");
        _fixed.Name = "DisplayFixed";
        _fixed.FontSize = 12;

        _heading = new TextBlock { Name = "DisplayHeading", Classes = { "heading" } }.AsData();
        _options = Ui.Section(_heading,
            Setting(() => Strings.DisplaysUse, _enabledField),
            Setting(() => Strings.DisplaysResolution, Ui.Field(() => Strings.DisplaysResolution, _resolution)),
            Setting(() => Strings.DisplaysRefresh, Ui.Field(() => Strings.DisplaysRefresh, _refresh)),
            Setting(() => Strings.DisplaysScale, Ui.Field(() => Strings.DisplaysScale, _scale)),
            Setting(() => Strings.DisplaysPrimary, Ui.Field(() => Strings.DisplaysPrimary, primary, () => Strings.DisplaysPrimaryHint)),
            Setting(() => Strings.DisplaysVrr, _vrrField),
            Setting(() => Strings.DisplaysBitDepth, Ui.Field(() => Strings.DisplaysBitDepth, _bitDepth, () => Strings.DisplaysBitDepthHint)),
            _fixed);

        _apply = new Button { Name = "Apply", Classes = { "primary" } };
        _apply.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DisplaysApply));
        _apply.Click += (_, _) => ApplyDraft();
        _reset = new Button { Name = "Reset" };
        _reset.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DisplaysReset));
        _reset.Click += (_, _) =>
        {
            _note = null;
            _draft = _current;
            Log.Write("page displays: reset");
            Refresh();
        };
        _footerNote = new TextBlock { Name = "DisplaysNote", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _footer = new DockPanel
        {
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _reset, _apply } }.Docked(Dock.Right),
                _footerNote,
            },
        };
        L.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(Refresh);

        _nightLight = new NightLightSection(Context, Change, Setting);

        Connect();
        return new StackPanel { Children = { _status, Setting(() => Strings.DisplaysArrangement, arrangement), _options, _nightLight.View } };
    }

    public override Control? Footer => _footer;

    void Connect()
    {
        _service = Context.Displays();
        if (_service is null)
            return;
        _current = _draft = _service.Current;
        _service.Changed += list => Dispatcher.UIThread.Post(() => Follow(list));
        _service.Applied += outcome => Dispatcher.UIThread.Post(() => Applied(outcome));
        _service.TrialEnded += outcome => Dispatcher.UIThread.Post(() => Ended(outcome));
    }

    /// <summary>The compositor's displays changed: a draft that changed nothing follows them.</summary>
    void Follow(IReadOnlyList<Display> list)
    {
        var unchanged = DisplayLayout.Same(_draft, _current) || _draft.Count == 0 || _trying
            || !_draft.Select(d => d.Name).SequenceEqual(list.Select(d => d.Name));
        _current = list;
        if (unchanged)
            _draft = list;
        Refresh();
    }

    Display? Selected => _draft.FirstOrDefault(d => d.Name == _selected);

    void Edit(string what, IReadOnlyList<Display> draft)
    {
        _draft = draft;
        _note = null;
        Log.Write($"page displays: {what}");
        Refresh();
    }

    void ApplyDraft()
    {
        if (_service is null || DisplayLayout.Same(_draft, _current) || _trying)
            return;
        _trying = true;
        _note = null;
        Log.Write("page displays: apply");
        _service.Apply(_draft, TrialSeconds);
        Refresh();
    }

    void Applied(ApplyOutcome outcome)
    {
        switch (outcome)
        {
            case ApplyOutcome.Trial:
                Context.ShowDialog?.Invoke(new KeepDialog(this).View);
                break;
            case ApplyOutcome.Failed:
                _trying = false;
                _note = Strings.DisplaysFailed;
                break;
            default:
                _trying = false;
                _note = Strings.DisplaysCancelled;
                break;
        }
        Refresh();
    }

    void Ended(TrialOutcome outcome)
    {
        _trying = false;
        Context.ShowDialog?.Invoke(null);
        _draft = _service?.Current ?? _current;
        _current = _draft;
        _note = outcome switch
        {
            TrialOutcome.Kept => null,
            TrialOutcome.MonitorsChanged => Strings.DisplaysMonitorsChanged,
            TrialOutcome.Failed => Strings.DisplaysFailed,
            _ => Strings.DisplaysReverted,
        };
        Refresh();
    }

    public override void Refresh()
    {
        if (_arrangement is null)
            return;
        _refreshing = true;
        try
        {
            ShowStatus();
            _arrangement.Layout = _draft;
            if (_selected is null || _draft.All(d => d.Name != _selected))
                _selected = (_draft.FirstOrDefault(d => d.Primary) ?? _draft.FirstOrDefault(d => d.Enabled) ?? _draft.FirstOrDefault())?.Name;
            _arrangement.Selected = _selected;
            _options.IsVisible = Selected is not null;
            if (Selected is { } d)
                ShowOptions(d);
            ShowFooter();
            _nightLight.Refresh();
        }
        finally
        {
            _refreshing = false;
        }
    }

    void ShowStatus()
    {
        string? status = _service switch
        {
            null => Strings.DisplaysUnavailable,
            { Available: false } => Strings.DisplaysUnavailable,
            _ when _draft.Count == 0 => Strings.DisplaysNone,
            _ => null,
        };
        _status.Text = status;
        _status.IsVisible = status is not null;
        _arrangement.IsVisible = _draft.Count > 0;
    }

    void ShowOptions(Display d)
    {
        var inches = d.Inches is { } i ? $" · {Strings.DisplaysInches(Math.Round(i).ToString(CultureInfo.CurrentCulture))}" : "";
        _heading.Text = d.Title == d.Name ? d.Name : $"{d.Name} · {d.Title}{inches}";
        var on = _draft.Count(o => o.Enabled);
        _enabled.IsChecked = d.Enabled;
        var lastOne = d.Enabled && on == 1;
        var primary = d.Enabled && d.Primary && on > 1;
        _enabled.IsEnabled = !lastOne && !primary && !d.IsFixed(DisplaySetting.Enabled) && !_trying;
        _enabledHint.Text = lastOne ? Strings.DisplaysLastOne : primary ? Strings.DisplaysPrimaryStays : null;
        _enabledHint.IsVisible = _enabledHint.Text is not null;

        var mode = d.Mode ?? DisplayLayout.DefaultMode(d);
        var sizes = DisplayLayout.Sizes(d).Select(s => Item((s.Width, s.Height), $"{s.Width} × {s.Height}")).ToList();
        Ui.Choices(_resolution, sizes, mode is null ? null : (mode.Width, mode.Height));
        var rates = mode is null ? [] : DisplayLayout.Rates(d, mode.Width, mode.Height).Select(r => Item(r, Strings.DisplaysHertz(Hertz(r)))).ToList();
        Ui.Choices(_refresh, rates, mode);
        _resolution.IsEnabled = _refresh.IsEnabled = d.Enabled && !d.IsFixed(DisplaySetting.Mode) && !_trying;

        _scales = DisplayLayout.Scales.Contains(d.Scale) ? DisplayLayout.Scales : [.. DisplayLayout.Scales.Append(d.Scale).Order()];
        if (_scale.Items.Count != _scales.Count || !_scale.Items.OfType<SegmentedItem>().Select(x => x.Tag).SequenceEqual(_scales.Cast<object>()))
        {
            _scale.Items.Clear();
            foreach (var scale in _scales)
                _scale.Items.Add(new SegmentedItem { Tag = scale, Content = Strings.DisplaysPercent(Math.Round(scale * 100).ToString(CultureInfo.CurrentCulture)) });
        }
        _scale.SelectedIndex = _scales.ToList().FindIndex(s => Math.Abs(s - d.Scale) < 1e-6);
        _scale.IsEnabled = d.Enabled && !d.IsFixed(DisplaySetting.Scale) && !_trying;

        _makePrimary.IsVisible = !d.Primary;
        _makePrimary.IsEnabled = d.Enabled && !d.IsFixed(DisplaySetting.Primary) && !_trying;
        _isPrimary.IsVisible = d.Primary;

        _vrrField.IsVisible = d.VrrCapable;
        _vrr.SelectedIndex = Array.IndexOf(Policies, d.Vrr);
        _vrr.IsEnabled = d.Enabled && !d.IsFixed(DisplaySetting.Vrr) && !_trying;
        _bitDepth.SelectedIndex = Array.IndexOf(BitDepths, d.BitDepth);
        _bitDepth.IsEnabled = d.Enabled && !d.IsFixed(DisplaySetting.BitDepth) && !_trying;
        _fixed.IsVisible = d.Fixed != DisplaySetting.None;
    }

    static string Hertz(DisplayMode mode) => mode.Hertz.ToString(Math.Abs(mode.Hertz - Math.Round(mode.Hertz)) < 0.005 ? "0" : "0.00", CultureInfo.CurrentCulture);

    static ComboBoxItem Item(object tag, string text) => new() { Tag = tag, Content = text };

    void ShowFooter()
    {
        var changed = _draft.Count > 0 && !DisplayLayout.Same(_draft, _current);
        _apply.IsEnabled = changed && !_trying && _service is { Available: true };
        _reset.IsEnabled = changed && !_trying;
        _footerNote.Text = _note ?? (changed ? Strings.DisplaysNotApplied : Strings.DisplaysOnApply);
        _footerNote.Classes.Set("attention", _note is not null || changed);
    }

    public override void Defaults()
    {
    }

    public override void Flush() => _nightLight?.Flush();

    Segmented Choice(string name, Func<string>[] items, Action<int> write)
    {
        // Choosing an item would otherwise scroll the page to it.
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

    /// <summary>
    /// "Keep these display settings?" with the time left and the guide's 20
    /// ticks. The compositor counts too, and its end closes the dialog; Keep
    /// and Revert (and Escape) answer at once.
    /// </summary>
    sealed class KeepDialog
    {
        readonly DisplaysPage _page;
        readonly TextBlock _text = new() { Name = "KeepText", TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 360 };
        readonly StackPanel _ticks = new() { Name = "KeepTicks", Orientation = Orientation.Horizontal, Spacing = 3 };
        readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
        int _left = TrialSeconds;

        public KeepDialog(DisplaysPage page)
        {
            _page = page;
            for (var i = 0; i < Ticks; i++)
                _ticks.Children.Add(new Border { Width = 7, Height = 12 });
            var keep = new Button { Name = "Keep", Classes = { "primary" } };
            keep.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DisplaysKeep));
            keep.Click += (_, _) => Answer(keep: true);
            var revert = new Button { Name = "Revert" };
            revert.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DisplaysRevert));
            revert.Click += (_, _) => Answer(keep: false);
            View = new DialogCard
            {
                Name = "KeepDialog",
                Icon = "display",
                Header = Strings.DisplaysKeepTitle,
                Content = new StackPanel { Spacing = 14, Children = { _text, _ticks } },
                Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { revert, keep } },
                MaxWidth = 440,
            };
            View.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Answer(keep: false));
            // Once loaded: Enter keeps, as the answer a person who can see it gives.
            keep.Loaded += (_, _) => keep.Focus(Avalonia.Input.NavigationMethod.Tab);
            View.DetachedFromVisualTree += (_, _) => _timer.Stop();
            _timer.Tick += (_, _) =>
            {
                _left = Math.Max(0, _left - 1);
                Show();
            };
            _timer.Start();
            Show();
        }

        public DialogCard View { get; }

        void Show()
        {
            _text.Text = Strings.DisplaysKeepText(_left);
            var lit = (int)Math.Ceiling(_left * (double)Ticks / TrialSeconds);
            for (var i = 0; i < Ticks; i++)
                ((Border)_ticks.Children[i]).Res(Border.BackgroundProperty, i < lit ? "Reika.Brush.Cyan" : "Reika.Brush.Surface400");
        }

        void Answer(bool keep)
        {
            _timer.Stop();
            Log.Write($"page displays: {(keep ? "keep" : "revert")}");
            if (keep)
                _page._service?.Keep();
            else
                _page._service?.Revert();
        }
    }
}

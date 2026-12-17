// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Config;
using Reika.Settings.Files;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Input devices: the compositor's <c>[keyboard]</c> (layouts as chips, the
/// key that switches them, key repeat), <c>[mouse]</c>, <c>[touchpad]</c>, and
/// the touchpad's desktop swipe in <c>[gestures]</c>. The compositor applies
/// each when its file is saved.
/// </summary>
sealed class InputPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "input";
    public override PageGroup Group => PageGroup.Hardware;
    public override string Glyph => "keyboard";
    public override string Title => Strings.PageInput;
    public override IReadOnlyList<SettingsSource> Sources => [Context.Comp];

    /// <summary>xkb allows four layouts at once.</summary>
    const int MaxLayouts = 4;

    /// <summary>The picker lists this many matches; typing narrows it.</summary>
    const int PickerRows = 40;

    /// <summary>The switch keys offered, in order; another one in the file is listed too.</summary>
    static readonly (string? Option, Func<string> Name)[] SwitchKeys =
    [
        (null, () => Strings.InputSwitchNone),
        ("grp:win_space_toggle", () => Strings.InputSwitchMetaSpace),
        ("grp:alt_shift_toggle", () => Strings.InputSwitchAltShift),
        ("grp:ctrl_shift_toggle", () => Strings.InputSwitchCtrlShift),
        ("grp:caps_toggle", () => Strings.InputSwitchCaps),
        ("grp:shift_caps_toggle", () => Strings.InputSwitchShiftCaps),
    ];

    /// <summary>The switch key that a second layout gets when none is set.</summary>
    internal const string FirstSwitchKey = "grp:win_space_toggle";

    WrapPanel _layouts = null!;
    Button _addLayout = null!;
    TextBlock _layoutsHint = null!;
    StackPanel _picker = null!;
    TextBox _pickerSearch = null!;
    StackPanel _pickerList = null!;
    TextBlock _pickerNote = null!;
    Grid _switchField = null!;
    ComboBox _switch = null!;
    SliderField _repeatDelay = null!;
    SliderField _repeatRate = null!;
    SliderField _mouseSpeed = null!;
    Segmented _mouseAcceleration = null!;
    Segmented _primary = null!;
    ToggleSwitch _mouseNatural = null!;
    SliderField _touchpadSpeed = null!;
    ToggleSwitch _tap = null!;
    Segmented _scroll = null!;
    ToggleSwitch _touchpadNatural = null!;
    ComboBox _click = null!;
    ToggleSwitch _whileTyping = null!;
    Segmented _swipe = null!;
    bool _refreshing;

    static readonly string[] ScrollMethods = ["two-finger", "edge", "none"];
    static readonly string[] ClickMethods = ["default", "areas", "fingers"];
    static readonly long[] SwipeFingers = [3, 4, 0];

    XkbCatalog Xkb => Context.Xkb.Value;

    protected override Control Build()
    {
        _layouts = new WrapPanel { Name = "Layouts", ItemSpacing = 8, LineSpacing = 8, MaxWidth = 520 };
        _addLayout = new Button { Name = "AddLayout", Classes = { "ghost" }, VerticalAlignment = VerticalAlignment.Center };
        _addLayout.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.InputAddLayout));
        _addLayout.Click += (_, _) => ShowPicker(!_picker.IsVisible);
        _layoutsHint = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Classes = { "hint" } };
        BuildPicker();
        var layoutsBlock = new StackPanel { Spacing = 6, Children = { _layouts, _layoutsHint, _picker } };

        _switch = new ComboBox { Name = "SwitchKey", MinWidth = 240 };
        _switch.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _switch.SelectedItem is not ComboBoxItem item)
                return;
            var option = item.Tag as string;
            var keyboard = Keyboard();
            var options = KeyboardSetting.WithSwitch(keyboard.Options, option);
            Change($"switch key {option ?? "none"}", () => Context.Comp.Set(LayoutValues(keyboard, keyboard.Layouts, options)));
        };
        _switchField = Ui.Field(() => Strings.InputSwitch, _switch);
        _switchField.Name = "SwitchField";

        _repeatDelay = new SliderField("RepeatDelay", 200, 1000, 50, v => Strings.InputMilliseconds(Integer(v)),
            v => Change($"repeat delay {Integer(v)}", () => Context.Comp.Set("keyboard", "repeat-delay", ConfigEditor.Integer(Integer(v)))));
        _repeatRate = new SliderField("RepeatRate", 5, 50, 1, v => Strings.InputPerSecond(Integer(v)),
            v => Change($"repeat rate {Integer(v)}", () => Context.Comp.Set("keyboard", "repeat-rate", ConfigEditor.Integer(Integer(v)))));
        var test = new TextBox { Name = "TestKeys", Width = 340 };
        test.Bind(TextBox.PlaceholderTextProperty, L.Observe(() => Strings.InputTestPlaceholder));

        _mouseSpeed = SpeedField("MouseSpeed", "mouse");
        _mouseAcceleration = Choice("MouseAcceleration", [() => Strings.InputAccelerationAdaptive, () => Strings.InputAccelerationFlat],
            i => Write("mouse", "acceleration", ConfigEditor.String(i == 0 ? "adaptive" : "flat")));
        _primary = Choice("PrimaryButton", [() => Strings.InputPrimaryLeft, () => Strings.InputPrimaryRight],
            i => Write("mouse", "left-handed", ConfigEditor.Bool(i == 1)));
        _mouseNatural = OnOff("MouseNatural", on => Write("mouse", "natural-scroll", ConfigEditor.Bool(on)));

        _touchpadSpeed = SpeedField("TouchpadSpeed", "touchpad");
        _tap = OnOff("Tap", on => Write("touchpad", "tap", ConfigEditor.Bool(on)));
        _scroll = Choice("TouchpadScroll", [() => Strings.InputScrollTwoFinger, () => Strings.InputScrollEdge, () => Strings.InputScrollNone],
            i => Write("touchpad", "scroll", ConfigEditor.String(ScrollMethods[i])));
        _touchpadNatural = OnOff("TouchpadNatural", on => Write("touchpad", "natural-scroll", ConfigEditor.Bool(on)));
        _click = new ComboBox { Name = "TouchpadClick", MinWidth = 240 };
        foreach (var (method, name) in ClickMethods.Zip<string, Func<string>>([() => Strings.InputClickDefault, () => Strings.InputClickAreas, () => Strings.InputClickFingers]))
        {
            var item = new ComboBoxItem { Tag = method };
            item.Bind(ContentControl.ContentProperty, L.Observe(name));
            _click.Items.Add(item);
        }
        _click.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _click.SelectedItem is ComboBoxItem { Tag: string method })
                Write("touchpad", "click", ConfigEditor.String(method));
        };
        _whileTyping = OnOff("WhileTyping", on => Write("touchpad", "disable-while-typing", ConfigEditor.Bool(on)));
        _swipe = Choice("DesktopSwipe", [() => Strings.InputSwipeThree, () => Strings.InputSwipeFour, () => Strings.InputSwipeOff],
            i => Write("gestures", "desktop-swipe", ConfigEditor.Integer(SwipeFingers[i])));

        return new StackPanel
        {
            Children =
            {
                Ui.Section(() => Strings.InputKeyboardSection,
                    Setting(() => Strings.InputLayouts, Ui.Field(() => Strings.InputLayouts, layoutsBlock)),
                    Setting(() => Strings.InputSwitch, _switchField),
                    Setting(() => Strings.InputRepeatDelay, Ui.Field(() => Strings.InputRepeatDelay, _repeatDelay.View)),
                    Setting(() => Strings.InputRepeatRate, Ui.Field(() => Strings.InputRepeatRate, _repeatRate.View)),
                    Ui.Field(() => Strings.InputTest, test)),
                Ui.Section(() => Strings.InputMouseSection,
                    Setting(() => Strings.InputMouseSpeed, Ui.Field(() => Strings.InputSpeed, _mouseSpeed.View)),
                    Setting(() => Strings.InputAcceleration, Ui.Field(() => Strings.InputAcceleration, _mouseAcceleration, () => Strings.InputAccelerationHint)),
                    Setting(() => Strings.InputPrimaryButton, Ui.Field(() => Strings.InputPrimaryButton, _primary)),
                    Setting(() => Strings.InputMouseNaturalScroll, Ui.Field(() => Strings.InputNaturalScroll, _mouseNatural, () => Strings.InputNaturalScrollHint))),
                Ui.Section(() => Strings.InputTouchpadSection,
                    Setting(() => Strings.InputTouchpadSpeed, Ui.Field(() => Strings.InputSpeed, _touchpadSpeed.View)),
                    Setting(() => Strings.InputTap, Ui.Field(() => Strings.InputTap, _tap, () => Strings.InputTapHint)),
                    Setting(() => Strings.InputScrolling, Ui.Field(() => Strings.InputScrolling, _scroll)),
                    Setting(() => Strings.InputTouchpadNaturalScroll, Ui.Field(() => Strings.InputNaturalScroll, _touchpadNatural)),
                    Setting(() => Strings.InputRightClick, Ui.Field(() => Strings.InputRightClick, _click)),
                    Setting(() => Strings.InputWhileTyping, Ui.Field(() => Strings.InputWhileTyping, _whileTyping, () => Strings.InputWhileTypingHint)),
                    Setting(() => Strings.InputDesktopSwipe, Ui.Field(() => Strings.InputDesktopSwipe, _swipe, () => Strings.InputDesktopSwipeHint))),
            },
        };
    }

    static long Integer(double value) => (long)Math.Round(value);

    void Write(string table, string key, string value) =>
        Change($"{table} {key} {value}", () => Context.Comp.Set(table, key, value));

    SliderField SpeedField(string name, string table) =>
        new(name, -1, 1, 0.1, v => v.ToString("+0.0;-0.0;0.0", CultureInfo.CurrentCulture),
            v => Write(table, "speed", ConfigEditor.Float(Math.Round(v, 1))));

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

    ToggleSwitch OnOff(string name, Action<bool> write)
    {
        var toggle = new ToggleSwitch { Name = name };
        toggle.Bind(ToggleSwitch.OnContentProperty, L.Observe(() => Strings.SettingsOn));
        toggle.Bind(ToggleSwitch.OffContentProperty, L.Observe(() => Strings.SettingsOff));
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                write(toggle.IsChecked == true);
        };
        return toggle;
    }

    /// <summary>The keyboard the compositor uses: its file's, or, with no layout there, the fallback's for what the file leaves empty.</summary>
    internal KeyboardSetting Keyboard() => Keyboard(Context.Comp, Context.KeyboardFallback);

    internal static KeyboardSetting Keyboard(SettingsSource comp, Func<KeyboardSetting> fallback)
    {
        var file = new KeyboardSetting(comp.Get("keyboard.layout", ""), comp.Get("keyboard.variant", ""),
            comp.Get("keyboard.model", ""), comp.Get("keyboard.options", ""));
        if (file.Layout.Trim().Length > 0)
            return file;
        var system = fallback();
        return new KeyboardSetting(system.Layout,
            file.Variant.Length > 0 ? file.Variant : system.Variant,
            file.Model.Length > 0 ? file.Model : system.Model,
            file.Options.Length > 0 ? file.Options : system.Options);
    }

    /// <summary>Whether the layouts come from the fallback (the file sets none).</summary>
    bool FromSystem => Context.Comp.Get("keyboard.layout", "").Trim().Length == 0;

    /// <summary>
    /// The keys for new layouts. The first change copies the system's model
    /// and options into the file, which the compositor would otherwise stop
    /// taking with the system's layout; a second layout gets a switch key.
    /// </summary>
    (string, string, string)[] LayoutValues(KeyboardSetting keyboard, IReadOnlyList<KeyboardLayout> layouts, string options)
    {
        var (layout, variant) = KeyboardSetting.Join(layouts);
        List<(string, string, string)> values =
        [
            ("keyboard", "layout", ConfigEditor.String(layout)),
            ("keyboard", "variant", ConfigEditor.String(variant)),
        ];
        if (FromSystem && keyboard.Model.Length > 0)
            values.Add(("keyboard", "model", ConfigEditor.String(keyboard.Model)));
        if (FromSystem || options != Context.Comp.Get("keyboard.options", ""))
            values.Add(("keyboard", "options", ConfigEditor.String(options)));
        return [.. values];
    }

    void WriteLayouts(IReadOnlyList<KeyboardLayout> layouts, string what)
    {
        var keyboard = Keyboard();
        var options = keyboard.Options;
        // A second layout needs a way to reach it.
        if (layouts.Count > 1 && keyboard.Layouts.Count <= 1 && keyboard.Switch is null)
            options = KeyboardSetting.WithSwitch(options, FirstSwitchKey);
        Change(what, () => Context.Comp.Set(LayoutValues(keyboard, layouts, options)));
    }

    /// <summary>Adds a layout at the end.</summary>
    internal void AddLayout(KeyboardLayout layout)
    {
        var layouts = Keyboard().Layouts;
        if (layouts.Contains(layout) || layouts.Count >= MaxLayouts)
            return;
        ShowPicker(false);
        WriteLayouts([.. layouts, layout], $"add layout {layout}");
    }

    /// <summary>Removes a layout; the last one stays.</summary>
    internal void RemoveLayout(KeyboardLayout layout)
    {
        var layouts = Keyboard().Layouts;
        if (layouts.Count <= 1)
            return;
        WriteLayouts([.. layouts.Where(l => l != layout)], $"remove layout {layout}");
    }

    void BuildPicker()
    {
        _pickerSearch = new TextBox { Name = "LayoutSearch", Width = 340 };
        _pickerSearch.Bind(TextBox.PlaceholderTextProperty, L.Observe(() => Strings.InputLayoutSearch));
        _pickerSearch.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty && _picker.IsVisible)
                FillPicker();
        };
        _pickerSearch.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                ShowPicker(false);
                _addLayout.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && _pickerList.Children.OfType<Button>().FirstOrDefault() is { Tag: KeyboardLayout first })
            {
                AddLayout(first);
                e.Handled = true;
            }
        };
        _pickerList = new StackPanel { Name = "LayoutList" };
        _pickerNote = new TextBlock { FontSize = 12, Classes = { "hint" }, Margin = new Thickness(8, 4) };
        var scroller = new ScrollViewer { MaxHeight = 240, Width = 340, HorizontalAlignment = HorizontalAlignment.Left, Content = _pickerList };
        var frame = new Border { BorderThickness = new Thickness(1), Child = scroller };
        frame.Res(Border.BorderBrushProperty, "Reika.Brush.Line");
        frame.Res(Border.BackgroundProperty, "Reika.Brush.Surface100");
        frame.HorizontalAlignment = HorizontalAlignment.Left;
        _picker = new StackPanel { Name = "LayoutPicker", Spacing = 6, IsVisible = false, Margin = new Thickness(0, 4, 0, 0), Children = { _pickerSearch, frame, _pickerNote } };
    }

    void ShowPicker(bool show)
    {
        _picker.IsVisible = show;
        if (!show)
            return;
        _pickerSearch.Text = "";
        FillPicker();
        _pickerSearch.Focus();
    }

    /// <summary>
    /// The layouts and variants whose name (in the page's language or in
    /// English) or xkb name contains what was typed, without those chosen.
    /// </summary>
    void FillPicker()
    {
        var query = (_pickerSearch.Text ?? "").Trim();
        var chosen = Keyboard().Layouts;
        var language = Context.XkbLanguage();
        var matches = Xkb.Entries.Where(e => !chosen.Contains(e.Layout))
            .Select(e => (Entry: e, Name: Xkb.Name(e.Description, language)))
            .Where(m => query.Length == 0
                || m.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || m.Entry.Description.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || m.Entry.Layout.ToString().Contains(query, StringComparison.OrdinalIgnoreCase));
        _pickerList.Children.Clear();
        var count = 0;
        foreach (var (entry, name) in matches)
        {
            if (count++ == PickerRows)
                break;
            var row = new Button
            {
                Tag = entry.Layout,
                Classes = { "result" },
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = Xkb.Short(entry.Layout), Width = 28, Classes = { "mono" }, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }.AsData().Res(TextBlock.ForegroundProperty, "Reika.Brush.Cyan"),
                        new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }.AsData(),
                    },
                },
            };
            row.Res(Button.ThemeProperty, "Reika.Settings.Row");
            row.Click += (_, _) => AddLayout(entry.Layout);
            _pickerList.Children.Add(row);
        }
        _pickerNote.Text = count == 0 ? Strings.InputLayoutNone : count > PickerRows ? Strings.InputLayoutMore : "";
        _pickerNote.IsVisible = _pickerNote.Text.Length > 0;
    }

    Control Chip(KeyboardLayout layout, bool removable, bool writable)
    {
        var name = Xkb.Describe(layout, Context.XkbLanguage());
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = Xkb.Short(layout), FontSize = 11, FontWeight = FontWeight.Medium, Classes = { "mono" }, VerticalAlignment = VerticalAlignment.Center }
                    .AsData().Res(TextBlock.ForegroundProperty, "Reika.Brush.Cyan"),
                new TextBlock { Text = name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }.AsData(),
            },
        };
        if (removable)
        {
            var remove = new Button
            {
                Classes = { "ghost", "small" },
                Padding = new Thickness(4, 0),
                IsEnabled = writable,
                Content = new Icon { Glyph = "close", Size = 12 },
                VerticalAlignment = VerticalAlignment.Center,
            };
            var label = Strings.InputRemoveLayout(name);
            ToolTip.SetTip(remove, label);
            Avalonia.Automation.AutomationProperties.SetName(remove, label);
            remove.Click += (_, _) => RemoveLayout(layout);
            content.Children.Add(remove);
        }
        var chip = new Border
        {
            Name = $"Layout-{layout}",
            Padding = new Thickness(8, removable ? 2 : 4, removable ? 2 : 8, removable ? 2 : 4),
            BorderThickness = new Thickness(1),
            MinHeight = 26,
            Child = content,
        };
        chip.Res(Border.BackgroundProperty, "Reika.Brush.Surface300");
        chip.Res(Border.BorderBrushProperty, "Reika.Brush.Line");
        return chip;
    }

    public override void Refresh()
    {
        _refreshing = true;
        try
        {
            var comp = Context.Comp;
            var writable = comp.Writable;
            var keyboard = Keyboard();
            var layouts = keyboard.Layouts;

            _layouts.Children.Clear();
            foreach (var layout in layouts)
                _layouts.Children.Add(Chip(layout, layouts.Count > 1, writable));
            _layouts.Children.Add(_addLayout);
            _addLayout.IsEnabled = writable && layouts.Count < MaxLayouts;
            if (!_addLayout.IsEnabled)
                _picker.IsVisible = false;
            else if (_picker.IsVisible)
                FillPicker();
            _layoutsHint.Text = FromSystem ? Strings.InputLayoutsSystem : layouts.Count > 1 ? Strings.InputLayoutsFirst : "";
            _layoutsHint.IsVisible = _layoutsHint.Text.Length > 0;

            FillSwitch(keyboard.Switch);
            _switchField.IsVisible = layouts.Count > 1 || keyboard.Switch is not null;
            _switch.IsEnabled = writable;

            _repeatDelay.Show(comp.Get("keyboard.repeat-delay", 600L), writable);
            _repeatRate.Show(comp.Get("keyboard.repeat-rate", 25L), writable);

            _mouseSpeed.Show(comp.Get("mouse.speed", 0.0), writable);
            _mouseAcceleration.SelectedIndex = comp.Get("mouse.acceleration", "adaptive") == "flat" ? 1 : 0;
            _primary.SelectedIndex = comp.Get("mouse.left-handed", false) ? 1 : 0;
            _mouseNatural.IsChecked = comp.Get("mouse.natural-scroll", false);

            _touchpadSpeed.Show(comp.Get("touchpad.speed", 0.0), writable);
            _tap.IsChecked = comp.Get("touchpad.tap", true);
            _scroll.SelectedIndex = Math.Max(0, Array.IndexOf(ScrollMethods, comp.Get("touchpad.scroll", "two-finger")));
            _touchpadNatural.IsChecked = comp.Get("touchpad.natural-scroll", false);
            var click = comp.Get("touchpad.click", "default");
            _click.SelectedItem = _click.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag! == click) ?? _click.Items[0];
            _whileTyping.IsChecked = comp.Get("touchpad.disable-while-typing", true);
            _swipe.SelectedIndex = Math.Max(0, Array.IndexOf(SwipeFingers, comp.Get("gestures.desktop-swipe", 4L)));

            foreach (var control in new Control[] { _mouseAcceleration, _primary, _mouseNatural, _tap, _scroll, _touchpadNatural, _click, _whileTyping, _swipe })
                control.IsEnabled = writable;
        }
        finally
        {
            _refreshing = false;
        }
    }

    void FillSwitch(string? current)
    {
        List<ComboBoxItem> items = [];
        foreach (var (option, name) in SwitchKeys)
        {
            var item = new ComboBoxItem { Tag = option };
            item.Bind(ContentControl.ContentProperty, L.Observe(name));
            items.Add(item);
        }
        if (current is not null && SwitchKeys.All(k => k.Option != current))
            items.Add(new ComboBoxItem { Tag = current, Content = Xkb.Switches.TryGetValue(current, out var english) ? Xkb.Name(english, Context.XkbLanguage()) : current });
        Ui.Choices(_switch, items, current);
    }

    public override void Defaults() => Change("defaults", () => Context.Comp.Remove(
        ("keyboard", "layout"), ("keyboard", "variant"), ("keyboard", "model"), ("keyboard", "options"),
        ("keyboard", "repeat-delay"), ("keyboard", "repeat-rate"),
        ("mouse", "speed"), ("mouse", "acceleration"), ("mouse", "natural-scroll"), ("mouse", "left-handed"),
        ("touchpad", "speed"), ("touchpad", "tap"), ("touchpad", "scroll"), ("touchpad", "natural-scroll"),
        ("touchpad", "click"), ("touchpad", "disable-while-typing"),
        ("gestures", "desktop-swipe")));

    /// <summary>Writes the pending slider values now (the window is closing, or a test).</summary>
    public override void Flush()
    {
        foreach (var slider in new[] { _repeatDelay, _repeatRate, _mouseSpeed, _touchpadSpeed })
            slider?.Flush();
    }
}

/// <summary>
/// A slider with its value in mono beside it (the guide's 64 px column).
/// Dragging writes once the value rests for a moment, so a drag is one
/// change for the compositor rather than one per step.
/// </summary>
sealed class SliderField
{
    /// <summary>How long a value rests before it is written, unless the field says.</summary>
    static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(350);

    readonly Slider _slider;
    readonly TextBlock _value;
    readonly Func<double, string> _format;
    readonly Action<double> _write;
    readonly DispatcherTimer _timer;
    bool _showing;

    public SliderField(string name, double minimum, double maximum, double step, Func<double, string> format, Action<double> write,
        TimeSpan? rest = null)
    {
        _format = format;
        _write = write;
        _slider = new Slider
        {
            Name = name,
            Minimum = minimum,
            Maximum = maximum,
            TickFrequency = step,
            SmallChange = step,
            LargeChange = step * 4,
            IsSnapToTickEnabled = true,
            Width = 264,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _value = new TextBlock { MinWidth = 64, FontSize = 12, Classes = { "mono", "muted" }, VerticalAlignment = VerticalAlignment.Center };
        _timer = new DispatcherTimer { Interval = rest ?? Rest };
        _timer.Tick += (_, _) => Flush();
        _slider.ValueChanged += (_, _) =>
        {
            _value.Text = _format(_slider.Value);
            if (_showing)
                return;
            _timer.Stop();
            _timer.Start();
        };
        L.LanguageChanged += (_, _) => _value.Text = _format(_slider.Value);
        View = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { _slider, _value } };
    }

    public Control View { get; }

    public Slider Slider => _slider;

    /// <summary>Whether a value waits to be written.</summary>
    public bool Pending => _timer.IsEnabled;

    /// <summary>Shows the value in effect, unless the user's newer one waits to be written.</summary>
    public void Show(double value, bool writable)
    {
        _slider.IsEnabled = writable;
        if (Pending)
            return;
        _showing = true;
        _slider.Value = value;
        _value.Text = _format(_slider.Value);
        _showing = false;
    }

    /// <summary>Writes the waiting value now.</summary>
    public void Flush()
    {
        if (!_timer.IsEnabled)
            return;
        _timer.Stop();
        _write(_slider.Value);
    }
}

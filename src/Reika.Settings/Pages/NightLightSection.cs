// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Reika.Config;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Night light on the Displays page: the compositor's <c>[night-light]</c>.
/// Unlike the layout above it, a change applies right away, and the
/// compositor shows a new color for a few seconds, also in the daytime.
/// </summary>
sealed class NightLightSection
{
    const string Table = "night-light";

    /// <summary>The schedules as the file names them, in the order shown.</summary>
    static readonly string[] Schedules = ["sun", "times", "always"];

    readonly SettingsContext _context;
    readonly Action<string, Action> _change;
    readonly ToggleSwitch _enabled;
    readonly Segmented _schedule;
    readonly TextBlock _scheduleHint;
    readonly ComboBox _from;
    readonly ComboBox _to;
    readonly Grid _times;
    readonly SliderField _temperature;
    bool _refreshing;

    /// <param name="context">The files.</param>
    /// <param name="change">The page's way to write a change, with what it is for the log.</param>
    /// <param name="register">Registers a setting for search.</param>
    public NightLightSection(SettingsContext context, Action<string, Action> change, Func<Func<string>, Control, Control> register)
    {
        _context = context;
        _change = change;

        _enabled = new ToggleSwitch { Name = "NightLight" };
        _enabled.Bind(ToggleSwitch.OnContentProperty, L.Observe(() => Strings.SettingsOn));
        _enabled.Bind(ToggleSwitch.OffContentProperty, L.Observe(() => Strings.SettingsOff));
        _enabled.IsCheckedChanged += (_, _) => Write("enabled", ConfigEditor.Bool(_enabled.IsChecked == true));

        // Choosing an item would otherwise scroll the page to it.
        _schedule = new Segmented { Name = "NightLightSchedule", AutoScrollToSelectedItem = false };
        foreach (var text in new Func<string>[] { () => Strings.DisplaysNightSun, () => Strings.DisplaysNightTimes, () => Strings.DisplaysNightAlways })
        {
            var item = new SegmentedItem();
            item.Bind(ContentControl.ContentProperty, L.Observe(text));
            _schedule.Items.Add(item);
        }
        _schedule.SelectionChanged += (_, _) =>
        {
            if (_schedule.SelectedIndex >= 0)
                Write("schedule", ConfigEditor.String(Schedules[_schedule.SelectedIndex]));
        };
        _scheduleHint = Ui.Text(() => Strings.DisplaysNightSunHint, "hint");
        _scheduleHint.FontSize = 12;

        _from = TimeBox("NightLightFrom", "from");
        _to = TimeBox("NightLightTo", "to");
        var until = Ui.Text(() => Strings.DisplaysNightTo, "muted");
        until.VerticalAlignment = VerticalAlignment.Center;
        _times = Ui.Field(() => Strings.DisplaysNightFrom, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { _from, until, _to } });
        Avalonia.Automation.AutomationProperties.SetLabeledBy(_to, until);

        _temperature = new SliderField("NightLightTemperature", 2500, 6000, 100,
            v => Strings.DisplaysNightKelvin(Kelvin(v).ToString(CultureInfo.InvariantCulture)),
            v => Write("temperature", ConfigEditor.Integer(Kelvin(v))), TimeSpan.FromMilliseconds(120));

        View = Ui.Section(() => Strings.DisplaysNightLight,
            register(() => Strings.DisplaysNightLight, Ui.Field(() => Strings.DisplaysNightUse, _enabled, () => Strings.DisplaysNightHint)),
            register(() => Strings.DisplaysNightSchedule, Ui.Field(() => Strings.DisplaysNightSchedule,
                new StackPanel { Spacing = 6, Children = { _schedule, _scheduleHint } })),
            _times,
            register(() => Strings.DisplaysNightTemperature,
                Ui.Field(() => Strings.DisplaysNightTemperature, _temperature.View, () => Strings.DisplaysNightTemperatureHint)));
        View.Name = "NightLightSection";
    }

    public Control View { get; }

    static long Kelvin(double value) => (long)Math.Round(value);

    void Write(string key, string value)
    {
        if (!_refreshing)
            _change($"night light {key} {value}", () => _context.Comp.Set(Table, key, value));
    }

    ComboBox TimeBox(string name, string key)
    {
        var box = new ComboBox { Name = name, MinWidth = 112 };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem { Tag: Choice choice })
                Write(key, ConfigEditor.String(choice.Time));
        };
        return box;
    }

    /// <summary>A time as the file has it, and as it is shown, which follows the clock's setting.</summary>
    sealed record Choice(string Time, string Text);

    /// <summary>Every half hour, and the time from the file when it is another.</summary>
    void ShowTimes(ComboBox box, string time)
    {
        var format = _context.Shell.Get("clock.24-hour", true) ? Strings.DatetimeTime24 : Strings.DatetimeTime12;
        var chosen = TimeOnly.TryParseExact(time, "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : new TimeOnly(20, 0);
        var choices = Enumerable.Range(0, 48).Select(i => new TimeOnly(i / 2, i % 2 * 30)).Append(chosen).Distinct().Order()
            .ToDictionary(x => x, x => new Choice(x.ToString("HH:mm", CultureInfo.InvariantCulture), x.ToString(format, L.Culture)));
        Ui.Choices(box, [.. choices.Values.Select(c => new ComboBoxItem { Tag = c, Content = c.Text })], choices[chosen]);
    }

    /// <summary>Shows the values in effect again.</summary>
    public void Refresh()
    {
        _refreshing = true;
        try
        {
            var comp = _context.Comp;
            var enabled = comp.Get($"{Table}.enabled", false);
            var schedule = Math.Max(0, Array.IndexOf(Schedules, comp.Get($"{Table}.schedule", "sun")));
            var writable = comp.Writable;
            _enabled.IsChecked = enabled;
            _enabled.IsEnabled = writable;
            _schedule.SelectedIndex = schedule;
            _scheduleHint.IsVisible = Schedules[schedule] == "sun";
            _times.IsVisible = Schedules[schedule] == "times";
            ShowTimes(_from, comp.Get($"{Table}.from", "20:00"));
            ShowTimes(_to, comp.Get($"{Table}.to", "07:00"));
            // Off, a new color would not show, so there is nothing to choose it by.
            _schedule.IsEnabled = _from.IsEnabled = _to.IsEnabled = writable && enabled;
            _temperature.Show(comp.Get($"{Table}.temperature", 4000L), writable && enabled);
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>Writes a color that waits.</summary>
    public void Flush() => _temperature.Flush();
}

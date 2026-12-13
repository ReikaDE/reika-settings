// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Reika.Config;
using Reika.Services.Power;
using Reika.Settings.Files;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Power: the power profile (power-profiles-daemon); when the screen turns
/// off and the computer sleeps, plugged in and on battery, and whether it
/// sleeps when idle (the session's file, M6 decision 7); the power key (the
/// shell's) and the lid (the session's); and the battery's charge limit
/// (UPower, question 37), where the battery has one. The guide's critical
/// battery action is UPower's system setting (M6, "Left out of M6").
/// </summary>
sealed class PowerPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "power";
    public override PageGroup Group => PageGroup.Hardware;
    public override string Glyph => "power";
    public override string Title => Strings.PagePower;
    public override IReadOnlyList<SettingsSource> Sources => [Context.Session, Context.Shell];

    /// <summary>The times offered, in minutes; 0 is never.</summary>
    static readonly long[] Minutes = [1, 2, 5, 10, 15, 30, 60, 0];

    static readonly string[] Profiles = ["power-saver", "balanced", "performance"];
    static readonly string[] Keys = ["prompt", "sleep", "shutdown", "nothing"];
    static readonly string[] Lids = ["sleep", "lock", "nothing"];

    PowerService? _power;
    StackPanel _profileSection = null!;
    Segmented _profile = null!;
    TextBlock _profileNote = null!;
    ToggleSwitch _sleeps = null!;
    TextBlock _sleepsHint = null!;
    ComboBox _offPlugged = null!, _offBattery = null!, _sleepPlugged = null!, _sleepBattery = null!;
    StackPanel _offBatteryPart = null!, _sleepBatteryPart = null!;
    TextBlock _offPluggedLabel = null!, _sleepPluggedLabel = null!;
    Grid _sleepField = null!;
    ComboBox _key = null!;
    ComboBox _lid = null!;
    Grid _lidField = null!;
    StackPanel _batterySection = null!;
    ToggleSwitch _chargeLimit = null!;
    TextBlock _chargeHint = null!;
    bool _refreshing;

    PowerState Power => _power?.State ?? PowerState.None;

    bool HasBattery => Power.Battery is not null;

    protected override Control Build()
    {
        _power = Context.Power();
        _power.Changed += (_, _) => Refresh();
        _power.Diagnostic += (_, what) => Log.Write($"page power: {what}");
        _ = _power.StartAsync();

        _profile = new Segmented { Name = "Profile", AutoScrollToSelectedItem = false };
        _profile.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _profile.SelectedItem is not SegmentedItem { Tag: string profile } || profile == Power.Profile)
                return;
            Log.Write($"page power: profile {profile}");
            _ = _power.SetProfileAsync(profile);
        };
        _profileNote = new TextBlock { Name = "ProfileNote", FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _profileSection = Ui.Section(() => Strings.PowerProfileSection,
            Setting(() => Strings.PowerProfile, Ui.Field(() => Strings.PowerProfile, new StackPanel { Spacing = 6, Children = { _profile, _profileNote } })));

        _sleeps = new ToggleSwitch { Name = "SleepWhenIdle" };
        _sleeps.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.PowerSleepOn));
        _sleeps.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var on = _sleeps.IsChecked == true;
            Change($"sleep when idle {(on ? "on" : "off")}", () => Context.Session.Set("sleep", "when-idle", ConfigEditor.String(on ? "on" : "off")));
        };
        _sleepsHint = Ui.Text(() => Strings.PowerSleepS2idle, "hint");
        _sleepsHint.FontSize = 12;

        _offPlugged = Times("ScreenOffPlugged", "idle.plugged", "off");
        _offPluggedLabel = Ui.Text(() => Strings.PowerPlugged, "muted");
        _offBattery = Times("ScreenOffBattery", "idle.battery", "off");
        _sleepPlugged = Times("SleepPlugged", "idle.plugged", "sleep");
        _sleepPluggedLabel = Ui.Text(() => Strings.PowerPlugged, "muted");
        _sleepBattery = Times("SleepBattery", "idle.battery", "sleep");
        _offBatteryPart = Part(() => Strings.PowerOnBattery, _offBattery);
        _sleepBatteryPart = Part(() => Strings.PowerOnBattery, _sleepBattery);
        _sleepField = Ui.Field(() => Strings.PowerSleepAfter, Pair(_sleepPluggedLabel, _sleepPlugged, _sleepBatteryPart));

        _key = new ComboBox { Name = "PowerKey", MinWidth = 280 };
        _key.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _key.SelectedItem is ComboBoxItem { Tag: string key })
                Change($"power key {key}", () => Context.Shell.Set("power", "key", ConfigEditor.String(key)));
        };
        _lid = new ComboBox { Name = "Lid", MinWidth = 280 };
        _lid.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _lid.SelectedItem is ComboBoxItem { Tag: string lid })
                Change($"lid {lid}", () => Context.Session.Set("lid", "closed", ConfigEditor.String(lid)));
        };
        _lidField = Ui.Field(() => Strings.PowerLid, _lid, () => Strings.PowerLidHint);

        _chargeLimit = new ToggleSwitch { Name = "ChargeLimit" };
        _chargeLimit.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing || Power.ChargeLimit is not { } limit || (_chargeLimit.IsChecked == true) == limit.Enabled)
                return;
            var on = _chargeLimit.IsChecked == true;
            Log.Write($"page power: charge limit {(on ? "on" : "off")}");
            _ = SetChargeLimitAsync(on);
        };
        _chargeHint = Ui.Text(() => Power.ChargeLimit is { } l ? Strings.PowerChargeLimitHint(l.Start) : "", "hint");
        _chargeHint.FontSize = 12;
        _batterySection = Ui.Section(() => Strings.PowerBatterySection,
            Setting(() => Strings.PowerChargeLimit, Ui.Field(() => Strings.PowerChargeLimit,
                new StackPanel { Spacing = 6, Children = { _chargeLimit, _chargeHint } })));

        return new StackPanel
        {
            Children =
            {
                _profileSection,
                Ui.Section(() => Strings.PowerIdleSection,
                    Setting(() => Strings.PowerScreenOff, Ui.Field(() => Strings.PowerScreenOff,
                        Pair(_offPluggedLabel, _offPlugged, _offBatteryPart), () => Strings.PowerScreenOffHint)),
                    Setting(() => Strings.PowerSleepWhenIdle, Ui.Field(() => Strings.PowerSleepWhenIdle,
                        new StackPanel { Spacing = 6, Children = { _sleeps, _sleepsHint } })),
                    Setting(() => Strings.PowerSleepAfter, _sleepField)),
                Ui.Section(() => Strings.PowerButtonsSection,
                    Setting(() => Strings.PowerButton, Ui.Field(() => Strings.PowerButton, _key, () => Strings.PowerButtonHint)),
                    Setting(() => Strings.PowerLid, _lidField)),
                _batterySection,
            },
        };
    }

    async Task SetChargeLimitAsync(bool on)
    {
        if (_power is null || !await _power.SetChargeLimitAsync(on))
            Context.Report(Strings.PowerChargeLimitFailed);
        Refresh();
    }

    /// <summary>A box of times for one key of the session's file.</summary>
    ComboBox Times(string name, string table, string key)
    {
        var box = new ComboBox { Name = name, MinWidth = 150 };
        box.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && box.SelectedItem is ComboBoxItem { Tag: long minutes })
                Change($"{table}.{key} {minutes}", () => Context.Session.Set(table, key, ConfigEditor.Integer(minutes)));
        };
        return box;
    }

    static StackPanel Part(Func<string> label, ComboBox box) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        Children = { Label(Ui.Text(label, "muted")), box },
    };

    static TextBlock Label(TextBlock text)
    {
        text.VerticalAlignment = VerticalAlignment.Center;
        text.MinWidth = 88;
        return text;
    }

    /// <summary>Plugged in, and on battery where there is one.</summary>
    static StackPanel Pair(TextBlock pluggedLabel, ComboBox plugged, StackPanel battery) => new()
    {
        Spacing = 6,
        Children =
        {
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Label(pluggedLabel), plugged } },
            battery,
        },
    };

    public override void Refresh()
    {
        if (_power is null)
            return;
        _refreshing = true;
        try
        {
            var power = Power;
            var session = Context.Session;
            var shell = Context.Shell;

            // The profile, when power-profiles-daemon is there.
            var offered = Profiles.Where(power.Profiles.Contains).ToList();
            _profileSection.IsVisible = offered.Count > 0;
            var tags = _profile.Items.OfType<SegmentedItem>().Select(i => i.Tag as string);
            if (!tags.SequenceEqual(offered))
            {
                _profile.Items.Clear();
                foreach (var profile in offered)
                {
                    var item = new SegmentedItem { Tag = profile };
                    item.Bind(ContentControl.ContentProperty, L.Observe(() => ProfileName(profile)));
                    _profile.Items.Add(item);
                }
            }
            _profile.SelectedItem = _profile.Items.OfType<SegmentedItem>().FirstOrDefault(i => Equals(i.Tag, power.Profile));
            ShowProfileNote(power);

            // When idle: on battery only with one.
            var battery = HasBattery;
            _offPluggedLabel.IsVisible = _sleepPluggedLabel.IsVisible = battery;
            _offBatteryPart.IsVisible = _sleepBatteryPart.IsVisible = battery;
            ShowTimes(_offPlugged, session.Get("idle.plugged.off", 10L));
            ShowTimes(_offBattery, session.Get("idle.battery.off", 5L));
            ShowTimes(_sleepPlugged, session.Get("idle.plugged.sleep", 15L));
            ShowTimes(_sleepBattery, session.Get("idle.battery.sleep", 10L));
            foreach (var box in new[] { _offPlugged, _offBattery, _sleepPlugged, _sleepBattery })
                box.IsEnabled = session.Writable;

            var whenIdle = session.Get("sleep.when-idle", "auto");
            var s2idleOnly = S2idleOnly(Context.Sys);
            var sleeps = whenIdle switch
            {
                "on" => true,
                "off" => false,
                _ => !s2idleOnly,
            };
            _sleeps.IsChecked = sleeps;
            _sleeps.IsEnabled = session.Writable;
            _sleepsHint.IsVisible = s2idleOnly && !sleeps;
            _sleepField.IsVisible = sleeps;

            Ui.Choices(_key, Choices(Keys, shell.Get("power.key", "prompt"), KeyName), shell.Get("power.key", "prompt"));
            _key.IsEnabled = shell.Writable;
            _lidField.IsVisible = power.HasLid;
            Ui.Choices(_lid, Choices(Lids, session.Get("lid.closed", "sleep"), LidName), session.Get("lid.closed", "sleep"));
            _lid.IsEnabled = session.Writable;

            _batterySection.IsVisible = power.ChargeLimit is not null;
            if (power.ChargeLimit is { } limit)
            {
                _chargeLimit.Content = Strings.PowerChargeLimitOn(limit.End);
                _chargeLimit.IsChecked = limit.Enabled;
                _chargeHint.Text = Strings.PowerChargeLimitHint(limit.Start);
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    void ShowProfileNote(PowerState power)
    {
        var held = power.PerformanceDegraded.Length > 0 && power.Profile == "performance";
        var warm = power.Profile == "performance";
        _profileNote.IsVisible = warm;
        _profileNote.Text = held ? Strings.PowerProfileHeld(power.PerformanceDegraded) : Strings.PowerProfileWarm;
        _profileNote.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
    }

    static string ProfileName(string profile) => profile switch
    {
        "power-saver" => Strings.PowerProfileSaver,
        "performance" => Strings.PowerProfilePerformance,
        _ => Strings.PowerProfileBalanced,
    };

    static string KeyName(string key) => key switch
    {
        "sleep" => Strings.PowerButtonSleep,
        "shutdown" => Strings.PowerButtonShutdown,
        "nothing" => Strings.PowerButtonNothing,
        _ => Strings.PowerButtonPrompt,
    };

    static string LidName(string lid) => lid switch
    {
        "lock" => Strings.PowerLidLock,
        "nothing" => Strings.PowerLidNothing,
        _ => Strings.PowerLidSleep,
    };

    /// <summary>The choices, and the file's own value if it is none of them.</summary>
    static List<ComboBoxItem> Choices(string[] values, string current, Func<string, string> name)
    {
        List<ComboBoxItem> items = [];
        foreach (var value in values)
        {
            var item = new ComboBoxItem { Tag = value };
            item.Bind(ContentControl.ContentProperty, L.Observe(() => name(value)));
            items.Add(item);
        }
        if (!values.Contains(current))
            items.Add(new ComboBoxItem { Content = current, Tag = current });
        return items;
    }

    /// <summary>The times, with the file's own if it is none of them.</summary>
    static void ShowTimes(ComboBox box, long minutes)
    {
        List<ComboBoxItem> items = [];
        foreach (var m in Minutes.Contains(minutes) ? Minutes : [.. Minutes.Where(m => m > 0 && m < minutes), minutes, .. Minutes.Where(m => m == 0 || m > minutes)])
        {
            var item = new ComboBoxItem { Tag = m };
            item.Bind(ContentControl.ContentProperty, L.Observe(() => m == 0 ? Strings.PowerNever : Strings.PowerMinutes(m)));
            items.Add(item);
        }
        Ui.Choices(box, items, minutes);
    }

    /// <summary>
    /// As the session decides when sleep is "auto": only <c>s2idle</c>, and
    /// no sign of low-power S0 idle. What cannot be read counts as not.
    /// </summary>
    internal static bool S2idleOnly(string sys)
    {
        try
        {
            var modes = File.ReadAllText(Path.Combine(sys, "power", "mem_sleep")).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (modes.Any(m => m.Trim('[', ']') == "deep"))
                return false;
            var acpi = Path.Combine(sys, "bus", "acpi", "devices");
            var lowPower = Directory.Exists(acpi) && Directory.EnumerateFileSystemEntries(acpi)
                .Select(Path.GetFileName)
                .Any(n => n is not null && (n.StartsWith("PNP0D80:", StringComparison.Ordinal) || n.StartsWith("INT33A1:", StringComparison.Ordinal)));
            return !lowPower;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public override void Closing()
    {
        Flush();
        if (_power is { } power)
            _ = power.DisposeAsync().AsTask();
        _power = null;
    }

    /// <summary>The files' keys; the profile and the charge limit are the system's, and stay.</summary>
    public override void Defaults() => Change("defaults", () =>
    {
        Context.Session.Remove(("idle.plugged", "off"), ("idle.plugged", "sleep"), ("idle.battery", "off"), ("idle.battery", "sleep"),
            ("sleep", "when-idle"), ("lid", "closed"));
        Context.Shell.Remove(("power", "key"));
    });
}

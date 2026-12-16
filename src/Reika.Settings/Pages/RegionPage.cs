// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Config;
using Reika.Settings.Files;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Region &amp; language (M6 question 35; not in the guide, a plain page from
/// existing parts). The language and the formats go into the user's
/// <c>locale.conf</c>, which the session reads at the next login, so the
/// page says so and offers Log out. Only installed locales are offered. The
/// clock's 24-hour time and the calendar's first day are the shell's; the
/// forms of Han characters are <c>[appearance] han</c> in the compositor's
/// file, which Reika's programs read, and a fontconfig rule for the others.
/// </summary>
sealed class RegionPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "region";
    public override PageGroup Group => PageGroup.System;
    public override string Glyph => "globe";
    public override string Title => Strings.PageRegion;
    public override IReadOnlyList<SettingsSource> Sources => [Context.Comp, Context.Shell];

    /// <summary>What the page compares with the app's own environment, to tell whether a change waits for a login.</summary>
    static readonly string[] Compared = ["LANG", "LANGUAGE", "LC_ALL", .. LocaleFile.FormatNames];

    static readonly string[] FirstDays = ["auto", "monday", "sunday", "saturday"];

    /// <summary>A sample whose forms differ between the languages: "straight" and "bone".</summary>
    const string HanSample = "直骨";

    LocaleFile _file = null!;
    IReadOnlyList<string>? _locales;
    ComboBox _language = null!, _formats = null!, _firstDay = null!, _han = null!;
    ToggleSwitch _clock24 = null!;
    Grid _pending = null!;
    bool _refreshing;

    protected override Control Build()
    {
        _file = new LocaleFile(Path.Combine(Context.ConfigHome, "locale.conf"));

        // Locales go by their own languages' names.
        _language = new ComboBox { Name = "Language", MinWidth = 280 }.AsData();
        _language.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _language.SelectedItem is ComboBoxItem { Tag: string value })
                Change($"language {value}", () => _file.Set(new Dictionary<string, string?> { ["LANG"] = value }));
        };
        _formats = new ComboBox { Name = "Formats", MinWidth = 280 }.AsData();
        _formats.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _formats.SelectedItem is ComboBoxItem { Tag: string value })
                Change($"formats {(value.Length == 0 ? "as the language" : value)}", () => SetFormats(value));
        };
        var logOut = new Button { Name = "LogOut" };
        logOut.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.RegionLogOut));
        logOut.Click += (_, _) =>
        {
            Log.Write("page region: log out");
            Context.LogOut();
        };
        var note = Ui.Text(() => Strings.RegionNextLogin, "hint");
        note.TextWrapping = TextWrapping.Wrap;
        note.VerticalAlignment = VerticalAlignment.Center;
        note.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        // The whole row, so that it leaves no gap while hidden.
        _pending = Ui.Field(() => "", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { note, logOut } });
        _pending.Name = "Pending";

        _clock24 = new ToggleSwitch { Name = "Clock24" };
        _clock24.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.RegionClock24On));
        _clock24.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var on = _clock24.IsChecked == true;
            Change($"24-hour clock {(on ? "on" : "off")}", () => Context.Shell.Set("clock", "24-hour", ConfigEditor.Bool(on)));
        };
        _firstDay = new ComboBox { Name = "FirstDay", MinWidth = 280 };
        _firstDay.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _firstDay.SelectedItem is ComboBoxItem { Tag: string day })
                Change($"first day {day}", () => Context.Shell.Set("clock", "first-day", ConfigEditor.String(day)));
        };

        _han = new ComboBox { Name = "Han", MinWidth = 280 };
        _han.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _han.SelectedItem is ComboBoxItem { Tag: string han })
                Change($"han {han}", () =>
                {
                    // The compositor's file first: a file with a mistake stops both.
                    Context.Comp.Set("appearance", "han", ConfigEditor.String(han));
                    HanRule.Write(Context.ConfigHome, han);
                });
        };

        return new StackPanel
        {
            Children =
            {
                Ui.Section(() => Strings.RegionLanguageSection,
                    Setting(() => Strings.RegionLanguage, Ui.Field(() => Strings.RegionLanguage, _language, () => Strings.RegionLanguageHint)),
                    Setting(() => Strings.RegionFormats, Ui.Field(() => Strings.RegionFormats, _formats, () => Strings.RegionFormatsHint)),
                    _pending),
                Ui.Section(() => Strings.RegionClockSection,
                    Setting(() => Strings.RegionClock24, Ui.Field(() => Strings.RegionClock24, _clock24)),
                    Setting(() => Strings.RegionFirstDay, Ui.Field(() => Strings.RegionFirstDay, _firstDay, () => Strings.RegionFirstDayHint))),
                Ui.Section(() => Strings.RegionTextSection,
                    Setting(() => Strings.RegionHan, Ui.Field(() => Strings.RegionHan, _han, () => Strings.RegionHanHint))),
            },
        };
    }

    /// <summary>The formats, or the language's (an empty value); the file keeps a language, so the session does not unset it.</summary>
    void SetFormats(string value)
    {
        Dictionary<string, string?> changes = [];
        foreach (var name in LocaleFile.FormatNames)
            changes[name] = value.Length == 0 ? null : value;
        if (value.Length > 0 && !_file.Read().ContainsKey("LANG"))
            changes["LANG"] = Language();
        _file.Set(changes);
    }

    /// <summary>The language after the next login: the file's, else the one in effect now.</summary>
    string Language() => _file.Read().TryGetValue("LANG", out var lang) ? lang : Context.Variable("LANG") is { Length: > 0 } now ? Normalize(now) : "C.UTF-8";

    public override void Refresh()
    {
        if (_file is null)
            return;
        _refreshing = true;
        try
        {
            _locales ??= [.. Context.Locales().Select(Normalize).OfType<string>().Where(IsLanguage).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            var file = _file.Read();
            var language = Language();
            Ui.Choices(_language, Locales(language, null), language);
            var formats = file.TryGetValue("LC_TIME", out var time) ? time : "";
            Ui.Choices(_formats, Locales(formats, () => Strings.RegionFormatsSame), formats);
            _pending.IsVisible = File.Exists(_file.Path) && Compared.Any(n => (file.GetValueOrDefault(n) ?? "") != Normalize(Context.Variable(n) ?? ""));

            var shell = Context.Shell;
            _clock24.IsChecked = shell.Get("clock.24-hour", true);
            _clock24.IsEnabled = shell.Writable;
            var firstDay = shell.Get("clock.first-day", "auto");
            Ui.Choices(_firstDay, FirstDayChoices(firstDay), firstDay);
            _firstDay.IsEnabled = shell.Writable;

            var han = Context.Comp.Get("appearance.han", "ja");
            Ui.Choices(_han, HanChoices(han), han);
            _han.IsEnabled = Context.Comp.Writable;
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>The installed locales by their own names, first <paramref name="same"/> if given, and the current value if it is not installed.</summary>
    List<ComboBoxItem> Locales(string current, Func<string>? same)
    {
        List<ComboBoxItem> items = [];
        if (same is not null)
        {
            var item = new ComboBoxItem { Tag = "" };
            item.Bind(ContentControl.ContentProperty, L.Observe(same));
            items.Add(item);
        }
        var values = _locales!.ToList();
        if (current.Length > 0 && !values.Contains(current))
            values.Add(current);
        foreach (var value in values)
            items.Add(new ComboBoxItem { Tag = value, Content = NameOf(value) });
        return items;
    }

    /// <summary>A locale by its language's own name, and the locale for those who know it.</summary>
    internal static string NameOf(string locale)
    {
        var tag = locale.Split('.', '@')[0].Replace('_', '-');
        try
        {
            var culture = CultureInfo.GetCultureInfo(tag, predefinedOnly: true);
            return $"{culture.NativeName} · {locale}";
        }
        catch (CultureNotFoundException)
        {
            return locale;
        }
    }

    /// <summary><c>ja_JP.utf8</c> as the files write it: <c>ja_JP.UTF-8</c>; other names as they are.</summary>
    internal static string Normalize(string locale)
    {
        var dot = locale.IndexOf('.');
        if (dot < 0)
            return locale;
        var at = locale.IndexOf('@', dot);
        var codeset = at < 0 ? locale[(dot + 1)..] : locale[(dot + 1)..at];
        if (!codeset.Replace("-", "", StringComparison.Ordinal).Equals("utf8", StringComparison.OrdinalIgnoreCase))
            return locale;
        return locale[..dot] + ".UTF-8" + (at < 0 ? "" : locale[at..]);
    }

    /// <summary>A language with UTF-8 (<c>ja_JP.UTF-8</c>): not C or POSIX, and not another codeset.</summary>
    internal static bool IsLanguage(string locale) =>
        locale.Contains(".UTF-8", StringComparison.Ordinal) && !locale.StartsWith("C.", StringComparison.Ordinal) && char.IsLower(locale[0]);

    List<ComboBoxItem> FirstDayChoices(string current)
    {
        List<ComboBoxItem> items = [];
        foreach (var day in FirstDays.Contains(current) ? FirstDays : [.. FirstDays, current])
        {
            var item = new ComboBoxItem { Tag = day };
            item.Bind(ContentControl.ContentProperty, L.Observe(() => day switch
            {
                "auto" => Strings.RegionFirstDayAuto(L.Culture.DateTimeFormat.GetDayName(L.Culture.DateTimeFormat.FirstDayOfWeek)),
                "monday" => L.Culture.DateTimeFormat.GetDayName(DayOfWeek.Monday),
                "sunday" => L.Culture.DateTimeFormat.GetDayName(DayOfWeek.Sunday),
                "saturday" => L.Culture.DateTimeFormat.GetDayName(DayOfWeek.Saturday),
                _ => day,
            }));
            items.Add(item);
        }
        return items;
    }

    static List<ComboBoxItem> HanChoices(string current)
    {
        List<ComboBoxItem> items = [];
        var forms = Reika.UI.Theme.Appearance.HanForms;
        foreach (var han in forms.Contains(current) ? forms : [.. forms, current])
        {
            var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            name.Bind(TextBlock.TextProperty, L.Observe(() => HanName(han)));
            var sample = new TextBlock
            {
                Text = HanSample,
                FontFamily = new FontFamily(HanFace(han)),
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 36,
            };
            items.Add(new ComboBoxItem
            {
                Tag = han,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { sample, name } },
            });
        }
        return items;
    }

    static string HanFace(string han) => han switch
    {
        "zh-CN" => "Noto Sans CJK SC",
        "zh-TW" => "Noto Sans CJK TC",
        "zh-HK" => "Noto Sans CJK HK",
        "ko" => "Noto Sans CJK KR",
        _ => "Noto Sans CJK JP",
    };

    static string HanName(string han) => han switch
    {
        "ja" => Strings.RegionHanJapanese,
        "zh-CN" => Strings.RegionHanSimplified,
        "zh-TW" => Strings.RegionHanTaiwan,
        "zh-HK" => Strings.RegionHanHongKong,
        "ko" => Strings.RegionHanKorean,
        _ => han,
    };

    /// <summary>The files' keys; the language goes back to the system's at the next login.</summary>
    public override void Defaults() => Change("defaults", () =>
    {
        Context.Shell.Remove(("clock", "24-hour"), ("clock", "first-day"));
        Context.Comp.Remove(("appearance", "han"));
        HanRule.Write(Context.ConfigHome, "ja");
        Dictionary<string, string?> changes = new() { ["LANG"] = null };
        foreach (var name in LocaleFile.FormatNames)
            changes[name] = null;
        _file.Set(changes);
    });
}

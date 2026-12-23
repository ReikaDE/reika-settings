// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Reika.Services.Time;
using Reika.Settings.Files;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Date &amp; time: the time now, network time, and the time zone. These
/// are the computer's, through systemd's timedated, not a file's, and a
/// change asks for an administrator's password (the shell's prompt); when
/// that is not given, the page shows what is in effect. 24-hour time and
/// the first day of the week are on Region &amp; language.
/// </summary>
sealed class DateTimePage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "datetime";
    public override PageGroup Group => PageGroup.System;
    public override string Glyph => "clock";
    public override string Title => Strings.PageDatetime;
    // The clock's format is the shell's.
    public override IReadOnlyList<SettingsSource> Sources => [];

    /// <summary>How often the page asks whether the clock is set, which nothing announces.</summary>
    static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(5);

    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    TimeService? _service;
    TextBlock _time = null!;
    TextBlock _date = null!;
    TextBlock _where = null!;
    TextBlock _absent = null!;
    TextBlock _problem = null!;
    StackPanel _section = null!;
    ToggleSwitch _automatic = null!;
    TextBlock _synchronized = null!;
    TextBlock _zone = null!;
    Button _change = null!;
    Control? _footer;
    DateTime _asked;
    Func<string>? _said;
    bool _started;
    bool _busy;
    bool _refreshing;

    /// <summary>A note instead of Defaults: nothing here is in a file.</summary>
    public override Control Footer => _footer ??= Ui.Text(() => Strings.SettingsRightAway, "muted");

    TimeState State => _service?.State ?? TimeState.None;

    protected override Control Build()
    {
        _service = Context.Time();
        _service.Changed += (_, _) => Refresh();
        _service.Diagnostic += (_, what) => Log.Write($"page datetime: {what}");

        _time = new TextBlock { Name = "TimeNow", Classes = { "mono" }, FontSize = 32, LineHeight = 40, VerticalAlignment = VerticalAlignment.Center };
        _date = new TextBlock { Name = "DateNow" };
        // The city, by its own name.
        _where = new TextBlock { Name = "ZoneNow", Classes = { "muted" } }.AsData();
        var now = new ChamferBorder
        {
            Name = "Now",
            Padding = new Thickness(16, 12),
            Margin = new Thickness(0, 0, 0, 28),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 20,
                Children = { _time, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _date, _where } } },
            },
        };
        now.Res(ChamferBorder.BackgroundProperty, "Reika.Brush.Surface300");

        _absent = Ui.Text(() => Strings.DatetimeNoService, "muted");
        _absent.Name = "NoTimeService";
        _problem = new TextBlock { Name = "TimeProblem", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");

        _automatic = new ToggleSwitch { Name = "NetworkTime" };
        _automatic.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DatetimeAutomaticOn));
        _automatic.IsCheckedChanged += (_, _) =>
        {
            if (_refreshing)
                return;
            var on = _automatic.IsChecked == true;
            Set($"network time {(on ? "on" : "off")}", service => service.SetNetworkTimeAsync(on));
        };
        _synchronized = new TextBlock { Name = "Synchronized", Classes = { "hint" }, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _zone = new TextBlock { Name = "Zone", VerticalAlignment = VerticalAlignment.Center }.AsData();
        _change = new Button { Name = "ChangeZone" };
        _change.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DatetimeZoneChange));
        _change.Click += (_, _) => Choose();

        _section = Ui.Section(() => Strings.DatetimeClockSection,
            Ui.Text(() => Strings.DatetimeAdministrator, "hint"),
            _problem,
            Setting(() => Strings.DatetimeAutomatic, Ui.Field(() => Strings.DatetimeAutomatic, new StackPanel { Spacing = 6, Children = { _automatic, _synchronized } })),
            Setting(() => Strings.DatetimeZone, Ui.Field(() => Strings.DatetimeZone,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _zone, _change } }, () => Strings.DatetimeZoneHint)));

        _tick.Tick += (_, _) => Tick();
        var view = new StackPanel { Children = { now, _absent, _section } };
        view.AttachedToVisualTree += (_, _) => _tick.Start();
        view.DetachedFromVisualTree += (_, _) => _tick.Stop();
        L.LanguageChanged += OnLanguage;
        _ = StartAsync(_service);
        return view;
    }

    void OnLanguage(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);

    async Task StartAsync(TimeService service)
    {
        await service.StartAsync();
        _started = true;
        Log.Write($"page datetime: {(service.State.Zone.Length > 0 ? "ready" : "no service")}");
        Refresh();
    }

    void Tick()
    {
        ShowNow();
        if (_service is not { } service || State is not { NetworkTime: true, Synchronized: false } || DateTime.UtcNow - _asked < AskAgain)
            return;
        _asked = DateTime.UtcNow;
        _ = service.ReadAsync();
    }

    void ShowNow()
    {
        var utc = DateTime.UtcNow;
        var now = TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
        _time.Text = now.ToString(Context.Shell.Get("clock.24-hour", true) ? Strings.DatetimeTime24 : Strings.DatetimeTime12, L.Culture);
        _date.Text = now.ToString(Strings.DatetimeDate, L.Culture);
        var zone = State.Zone;
        // The offset changes with daylight saving time.
        _where.Text = _zone.Text = zone.Length == 0 ? ""
            : TimeZones.Offset(zone, utc) is { } offset ? Strings.DatetimeZoneOffset(TimeZones.City(zone), TimeZones.Text(offset)) : TimeZones.City(zone);
    }

    public override void Refresh()
    {
        if (_service is null)
            return;
        _refreshing = true;
        try
        {
            var state = State;
            var known = state.Zone.Length > 0;
            _absent.IsVisible = _started && !known;
            _section.IsVisible = known;
            _automatic.IsChecked = state.NetworkTime;
            _automatic.IsEnabled = !_busy && (state.CanNetworkTime || state.NetworkTime);
            _synchronized.Text = !state.CanNetworkTime ? Strings.DatetimeNoNetworkTime
                : state.Synchronized ? Strings.DatetimeSynchronized : Strings.DatetimeNotSynchronized;
            _synchronized.IsVisible = state.NetworkTime || !state.CanNetworkTime;
            _change.IsEnabled = !_busy;
            _problem.Text = _said?.Invoke();
            _problem.IsVisible = _said is not null;
            ShowNow();
        }
        finally
        {
            _refreshing = false;
        }
    }

    async void Set(string what, Func<TimeService, Task<TimeResult>> set)
    {
        if (_service is not { } service || _busy)
            return;
        _busy = true;
        _said = null;
        Refresh();
        var result = await set(service);
        Log.Write($"page datetime: {what}: {result}");
        _busy = false;
        _said = result switch
        {
            TimeResult.Done => null,
            TimeResult.NotAllowed => () => Strings.DatetimeNotAllowed,
            _ => () => Strings.DatetimeFailed,
        };
        // Also puts a switch back that was not allowed.
        Refresh();
    }

    async void Choose()
    {
        if (_service is not { } service || Context.ShowDialog is not { } show)
            return;
        var current = State.Zone;
        var dialog = new ZoneDialog(current, id =>
        {
            show(null);
            _change.Focus();
            if (id is not null && id != State.Zone)
                Set("time zone", s => s.SetZoneAsync(id));
        });
        show(dialog.View);
        var culture = L.Culture;
        var ids = await service.ListZonesAsync();
        dialog.Fill(await Task.Run(() => TimeZones.Choices(ids, TimeZones.Countries(Context.ZoneInfo), current, culture, DateTime.UtcNow)));
        Log.Write("page datetime: zones listed");
    }

    public override void Closing()
    {
        _tick.Stop();
        L.LanguageChanged -= OnLanguage;
        if (_service is { } service)
            _ = service.DisposeAsync();
        _service = null;
    }

    /// <summary>Nothing here is in a file.</summary>
    public override void Defaults()
    {
    }
}

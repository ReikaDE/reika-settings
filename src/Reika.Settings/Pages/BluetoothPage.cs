// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Bluetooth;
using Reika.Services.Network;
using Reika.Settings.Files;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Bluetooth: on and off, visible while the page is open, the paired
/// devices, and adding one, as in the shell's Bluetooth applet. The devices
/// are BlueZ's, not a file's. While the page is on screen, devices may ask
/// to be paired. Names, addresses, and codes are never logged.
/// </summary>
sealed class BluetoothPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "bluetooth";
    public override PageGroup Group => PageGroup.Connections;
    public override string Glyph => "bluetooth";
    public override string Title => Strings.PageBluetooth;
    public override IReadOnlyList<SettingsSource> Sources => [];

    /// <summary>Nothing to reset, as the guide has it.</summary>
    public override bool HasFooter => false;

    readonly Dictionary<string, BluetoothDeviceRow> _rows = [];
    readonly Dictionary<string, BluetoothTrouble> _troubles = [];
    RadioSwitch? _radios;
    BluetoothService? _service;
    TextBlock _note = null!;
    StackPanel _sections = null!;
    ToggleSwitch _power = null!, _visible = null!;
    TextBlock _problem = null!;
    TextBlock _empty = null!;
    StackPanel _known = null!;
    Button _add = null!;
    StackPanel _more = null!;
    TextBlock _searching = null!;
    Button _again = null!;
    StackPanel _nearby = null!;
    TextBlock _nearbyNote = null!;
    // Turning visible on and off, one after the other.
    Task _turningVisible = Task.CompletedTask;
    bool _started, _shown, _refreshing, _turning, _adding, _madeVisible, _starting, _focusFound, _byKey;
    bool? _failed;

    BluetoothState State => _service?.State ?? BluetoothState.None;

    protected override Control Build()
    {
        _radios = Context.Radios();
        if (_radios is not null)
        {
            _radios.Diagnostic += (_, what) => Log.Write($"page bluetooth: {what}");
            _radios.Start();
        }
        _service = Context.Bluetooth(_radios);
        _service.Changed += (_, _) => Refresh();
        _service.Diagnostic += (_, what) => Log.Write($"page bluetooth: {what}");

        _note = Ui.Text(() => Strings.BluetoothNoService, "muted");
        _note.Name = "BluetoothNote";
        _power = new ToggleSwitch { Name = "BluetoothOn" };
        _power.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                AskToTurn(_power.IsChecked == true);
        };
        _problem = new TextBlock { Name = "BluetoothProblem", TextWrapping = TextWrapping.Wrap };
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        _visible = new ToggleSwitch { Name = "Visible" };
        _visible.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                SetVisible(_visible.IsChecked == true);
        };

        _empty = new TextBlock { Name = "NoDevices", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
        _known = new StackPanel { Name = "Devices" };
        _add = new Button
        {
            Name = "AddDevice",
            Classes = { "ghost" },
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new Icon { Glyph = "bluetooth", Size = 16 }, Ui.Text(() => Strings.BluetoothAdd) },
            },
        };
        _add.Bind(AutomationProperties.NameProperty, L.Observe(() => Strings.BluetoothAdd));
        _add.Click += (_, _) =>
        {
            _adding = true;
            // The button goes, and the keyboard with it to what is found.
            _focusFound = true;
            _byKey = _add.Classes.Contains(":focus-visible");
            Search();
            Refresh();
            Dispatcher.UIThread.Post(_more.BringIntoView, DispatcherPriority.Background);
        };
        _searching = Ui.Text(() => Strings.BluetoothSearching, "label");
        _searching.Name = "Searching";
        _searching.Res(TextBlock.ForegroundProperty, "Reika.Brush.Cyan");
        _searching.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(_searching, AutomationLiveSetting.Polite);
        _again = new Button { Name = "SearchAgain", Classes = { "ghost", "small" } };
        _again.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.BluetoothSearchAgain));
        _again.Click += (_, _) => Search();
        _nearby = new StackPanel { Name = "Nearby" };
        _nearbyNote = new TextBlock { Name = "NearbyNote", Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var nearby = Ui.Text(() => Strings.BluetoothNearby, "label");
        nearby.VerticalAlignment = VerticalAlignment.Center;
        _more = new StackPanel
        {
            Spacing = 8,
            // Room for three devices, which is scrolled to before any is found.
            MinHeight = 200,
            Children =
            {
                // As high with the button as without it.
                new DockPanel { MinHeight = 28, Children = { nearby.Docked(Dock.Left), new Panel { HorizontalAlignment = HorizontalAlignment.Right, Children = { _searching, _again } } } },
                _nearby,
                _nearbyNote,
            },
        };

        _sections = new StackPanel
        {
            Children =
            {
                Ui.Section(() => Strings.PageBluetooth,
                    Setting(() => Strings.PageBluetooth, Ui.Field(() => Strings.PageBluetooth, _power)),
                    _problem,
                    Setting(() => Strings.BluetoothVisible, Ui.Field(() => Strings.BluetoothVisible, _visible, () => Strings.BluetoothVisibleHint))),
                Setting(() => Strings.BluetoothDevices, Ui.Section(() => Strings.BluetoothDevices, _empty, _known, Setting(() => Strings.BluetoothAdd, _add), _more)),
            },
        };
        L.LanguageChanged += OnLanguage;
        _ = StartAsync(_service);
        var view = new StackPanel { Children = { _note, _sections } };
        view.AttachedToVisualTree += (_, _) => Enter();
        view.DetachedFromVisualTree += (_, _) => _ = LeaveAsync();
        return view;
    }

    void OnLanguage(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);

    async Task StartAsync(BluetoothService service)
    {
        await service.StartAsync();
        _started = true;
        Log.Write($"page bluetooth: {(service.State.Available ? "ready" : "not available")}");
        Refresh();
    }

    /// <summary>On screen: devices may ask.</summary>
    void Enter()
    {
        _shown = true;
        Follow(_service?.AcceptRequestsAsync(true));
    }

    /// <summary>
    /// Off screen: nobody would see a device's question, so none may ask,
    /// and one that waits is given up.
    /// </summary>
    async Task LeaveAsync()
    {
        if (!_shown || _service is not { } service)
            return;
        _shown = _adding = false;
        _failed = null;
        _troubles.Clear();
        List<Task> ending = [service.AcceptRequestsAsync(false), service.EndSearchAsync(), service.CancelPairingAsync()];
        if (_madeVisible)
        {
            SetVisible(false);
            ending.Add(_turningVisible);
        }
        Refresh();
        await Task.WhenAll(ending);
    }

    /// <summary>What goes wrong in a call is in the service's own log lines; this is for what should not happen.</summary>
    static async void Follow(Task? task)
    {
        try
        {
            await (task ?? Task.CompletedTask);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log.Write($"page bluetooth: {e.GetType().Name}");
        }
    }

    void Search()
    {
        Follow(SearchAsync());

        async Task SearchAsync()
        {
            if (_starting || _service is not { } service)
                return;
            // From the click on, so that it does not look over before it began.
            _starting = true;
            Refresh();
            try
            {
                await service.SearchAsync();
            }
            finally
            {
                _starting = false;
                Refresh();
            }
        }
    }

    public override void Refresh()
    {
        if (_service is null)
            return;
        _refreshing = true;
        try
        {
            var state = State;
            _note.IsVisible = _started && !state.Available;
            _sections.IsVisible = state.Available;
            if (!state.On)
            {
                _adding = _madeVisible = false;
                _troubles.Clear();
            }
            else if (_failed == true)
                _failed = null;

            // While it is being turned, what was asked for.
            if (!_turning)
                _power.IsChecked = state.On;
            _power.IsEnabled = !_turning && !state.SwitchedOff;
            _power.Content = _turning ? Strings.BluetoothTurning : state.On ? Strings.BluetoothOn : Strings.BluetoothOff;
            _problem.Text = state.SwitchedOff ? Strings.BluetoothSwitchedOff
                : _failed switch { true => Strings.BluetoothTurnFailed, false => Strings.BluetoothFailed, _ => null };
            _problem.IsVisible = _problem.Text is not null;
            _visible.IsChecked = state.Visible;
            _visible.IsEnabled = state.On;
            _visible.Content = Strings.BluetoothVisibleAs(state.Name);

            ShowDevices(state.On ? state : BluetoothState.None);
            _known.IsVisible = _known.Children.Count > 0;
            _empty.Text = state.On ? Strings.BluetoothNone : Strings.BluetoothOffDevices;
            _empty.IsVisible = !_known.IsVisible;
            // A device that asks is shown without a search, too.
            var asks = _nearby.Children.OfType<BluetoothDeviceRow>().Any(r => r.Speaks);
            _add.IsVisible = state.On && !_adding;
            _more.IsVisible = state.On && (_adding || asks);
            var searching = state.Searching || _starting;
            _searching.IsVisible = searching;
            // A search would get in the way of a device that is on its way.
            _again.IsVisible = _adding && !searching && state.Devices.All(d => d.Work == BluetoothWork.None);
            _nearby.IsVisible = _nearby.Children.Count > 0;
            _nearbyNote.Text = state.Unnamed > 0 ? Strings.BluetoothUnnamed(state.Unnamed) : Strings.BluetoothNothing;
            _nearbyNote.IsVisible = _adding && !searching && (state.Unnamed > 0 || !_nearby.IsVisible);
            if (_focusFound && (_nearby.IsVisible || _again.IsVisible || !_adding))
            {
                _focusFound = false;
                if (_adding)
                    Dispatcher.UIThread.Post(FocusFound, DispatcherPriority.Loaded);
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    void FocusFound()
    {
        // Not away from where the user went meanwhile.
        if (!FocusIsFree)
            return;
        var how = _byKey ? NavigationMethod.Tab : NavigationMethod.Unspecified;
        if (_nearby.Children.OfType<BluetoothDeviceRow>().FirstOrDefault() is { } first)
            first.FocusFirst(how);
        else
            _again.Focus(how);
    }

    /// <summary>The control that had the keyboard is gone or disabled, and nothing else has it.</summary>
    bool FocusIsFree => TopLevel.GetTopLevel(_sections) is { FocusManager: { } focus } top
        && focus.GetFocusedElement() is var element && (element is null || element == top || element is Control { IsEffectivelyVisible: false } or Control { IsEffectivelyEnabled: false });

    void ShowDevices(BluetoothState state)
    {
        foreach (var gone in _rows.Keys.Except(state.Devices.Select(d => d.Id)).ToList())
        {
            var focused = _rows[gone].IsKeyboardFocusWithin;
            (_rows[gone].Parent as Panel)?.Children.Remove(_rows[gone]);
            _rows.Remove(gone);
            _troubles.Remove(gone);
            if (focused)
                Dispatcher.UIThread.Post(() => (_add.IsEffectivelyVisible ? _add : _again).Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
        }
        Fill(_known, state, d => d.Paired);
        Fill(_nearby, state, d => !d.Paired);
    }

    void Fill(StackPanel list, BluetoothState state, Func<BluetoothDevice, bool> belongs)
    {
        var at = 0;
        foreach (var device in state.Devices.Where(belongs))
        {
            if (!_rows.TryGetValue(device.Id, out var row))
            {
                row = _rows[device.Id] = new BluetoothDeviceRow();
                row.Asked += (_, action) => Ask(device.Id, action);
            }
            var focused = false;
            if (list.Children.IndexOf(row) != at)
            {
                // Moving a control takes the keyboard from it.
                focused = row.IsKeyboardFocusWithin;
                (row.Parent as Panel)?.Children.Remove(row);
                list.Children.Insert(at, row);
            }
            at++;
            var news = row.Set(device, state.Request?.Device == device.Id ? state.Request : null,
                _troubles.TryGetValue(device.Id, out var trouble) ? trouble : null);
            if (focused)
                row.FocusFirst();
            if (news)
                Dispatcher.UIThread.Post(row.BringIntoView, DispatcherPriority.Background);
        }
        // What is left belongs to the next list, which takes it from here.
    }

    static bool IsInput(BluetoothDevice device) => device is { Connected: true, Kind: BluetoothDeviceKind.Mouse or BluetoothDeviceKind.Keyboard };

    /// <summary>Off asks first when a mouse or a keyboard would stop working: it may be the only one.</summary>
    void AskToTurn(bool on)
    {
        var input = on ? [] : State.Devices.Where(IsInput).ToList();
        if (input.Count == 0)
        {
            Follow(TurnAsync(on));
            return;
        }
        Dispatcher.UIThread.Post(Refresh);
        Confirm("TurnOffDialog", Strings.BluetoothTurnOffTitle, input, Strings.BluetoothInputText, Strings.BluetoothTurnOff,
            _power, () => Follow(TurnAsync(false)));
    }

    async Task TurnAsync(bool on)
    {
        if (_turning || _service is not { } service)
            return;
        var (focused, byKey) = (_power.IsKeyboardFocusWithin, _power.Classes.Contains(":focus-visible"));
        _turning = true;
        _failed = null;
        _refreshing = true;
        _power.IsChecked = on;
        _refreshing = false;
        Refresh();
        var done = false;
        try
        {
            done = await service.SetOnAsync(on);
            // The state tells of it on its own.
            for (var i = 0; done && i < 60 && State.On != on; i++)
                await Task.Delay(30);
            Log.Write($"page bluetooth: turn {(on ? "on" : "off")}: {(done ? "Done" : "Failed")}");
        }
        finally
        {
            _turning = false;
            _failed = done ? null : on;
            Refresh();
            // It was disabled, which takes the keyboard from it.
            if (focused && FocusIsFree)
                _power.Focus(byKey ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }
    }

    void SetVisible(bool on)
    {
        if (_service is not { } service)
            return;
        _madeVisible = on;
        _turningVisible = After(_turningVisible);
        Follow(_turningVisible);

        async Task After(Task before)
        {
            await before;
            var done = await service.SetVisibleAsync(on);
            Log.Write($"page bluetooth: visible {(on ? "on" : "off")}: {(done ? "Done" : "Failed")}");
            // Puts a switch back that could not be changed.
            if (!done)
                Refresh();
        }
    }

    /// <summary>What a row's button wants; some of it asks first.</summary>
    void Ask(string id, BluetoothAction action)
    {
        var device = State.Devices.FirstOrDefault(d => d.Id == id);
        if (device is not null && action == BluetoothAction.Forget)
        {
            Confirm("ForgetDialog", Strings.BluetoothForgetTitle, [device],
                IsInput(device) ? $"{Strings.BluetoothForgetText}\n{Strings.BluetoothInputText}" : Strings.BluetoothForgetText,
                Strings.BluetoothForget, _rows[id], () => Follow(DoAsync(id, action)));
        }
        else if (device is not null && action == BluetoothAction.Disconnect && IsInput(device))
        {
            Confirm("DisconnectDialog", Strings.BluetoothDisconnectTitle, [device], Strings.BluetoothInputText,
                Strings.BluetoothDisconnect, _rows[id], () => Follow(DoAsync(id, action)));
        }
        else
            Follow(DoAsync(id, action));
    }

    async Task DoAsync(string device, BluetoothAction action)
    {
        if (_service is not { } service)
            return;
        _troubles.Remove(device);
        switch (action)
        {
            case BluetoothAction.Pair or BluetoothAction.Connect:
                {
                    var pairing = action == BluetoothAction.Pair;
                    var result = await (pairing ? service.PairAsync(device) : service.ConnectAsync(device));
                    Log.Write($"page bluetooth: {(pairing ? "pair" : "connect")}: {result}");
                    if (_shown && result is not (BluetoothResult.Done or BluetoothResult.Canceled))
                        _troubles[device] = new BluetoothTrouble(result, pairing);
                    break;
                }
            case BluetoothAction.Disconnect:
                Log.Write($"page bluetooth: disconnect: {(await service.DisconnectAsync(device) ? "Done" : "Failed")}");
                break;
            case BluetoothAction.Forget:
                Log.Write($"page bluetooth: forget: {(await service.ForgetAsync(device) ? "Done" : "Failed")}");
                break;
            case BluetoothAction.Accept or BluetoothAction.Cancel when State.Request is { } request && request.Device == device:
                await service.AnswerAsync(request, action == BluetoothAction.Accept);
                break;
            case BluetoothAction.Cancel:
                if (State.Devices.FirstOrDefault(d => d.Id == device)?.Work == BluetoothWork.Connecting)
                    await service.DisconnectAsync(device);
                else
                    await service.CancelPairingAsync();
                break;
        }
        Refresh();
    }

    void Confirm(string name, string title, IReadOnlyList<BluetoothDevice> devices, string text, string yes, Control from, Action act)
    {
        if (Context.ShowDialog is not { } show)
            return;
        var go = new Button { Name = "Confirm", Classes = { "primary" }, Content = yes };
        var cancel = new Button { Name = "Keep", Content = Strings.BluetoothCancel };
        var content = new StackPanel { Spacing = 8, MaxWidth = 380 };
        foreach (var device in devices)
            content.Children.Add(new TextBlock { Text = device.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }.AsData());
        content.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        var card = new DialogCard
        {
            Name = name,
            Tone = DialogTone.Attention,
            Header = title,
            Content = content,
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, go } },
        };
        void Close()
        {
            show(null);
            if (from is BluetoothDeviceRow row)
                row.FocusFirst();
            else
                from.Focus();
        }
        card.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Close());
        cancel.Click += (_, _) => Close();
        go.Click += (_, _) =>
        {
            Close();
            act();
        };
        // The answer that changes nothing.
        cancel.Loaded += (_, _) => cancel.Focus();
        show(card);
    }

    public override void Closing()
    {
        L.LanguageChanged -= OnLanguage;
        if (_service is not { } service)
            return;
        var leaving = LeaveAsync();
        _service = null;
        Follow(EndAsync(leaving, service, _radios));
        _radios = null;

        static async Task EndAsync(Task leaving, BluetoothService service, RadioSwitch? radios)
        {
            await leaving;
            await service.DisposeAsync();
            radios?.Dispose();
        }
    }

    /// <summary>Nothing here is in a file.</summary>
    public override void Defaults()
    {
    }
}

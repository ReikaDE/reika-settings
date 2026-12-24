// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Network;
using Reika.Settings.Files;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Network: the saved networks beside the chosen one's details; what is
/// connected, with its addresses; joining by itself; and forgetting. The
/// networks are NetworkManager's, not a file's. Joining one is the shell's
/// network applet's. Names of networks are never logged.
/// </summary>
sealed class NetworkPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "network";
    public override PageGroup Group => PageGroup.Connections;
    public override string Glyph => "wifi";
    public override string Title => Strings.PageNetwork;
    public override IReadOnlyList<SettingsSource> Sources => [];

    /// <summary>Nothing to reset, as the guide has it.</summary>
    public override bool HasFooter => false;

    /// <summary>How long a change may take to be heard back.</summary>
    static readonly TimeSpan Heard = TimeSpan.FromSeconds(2);

    readonly Dictionary<string, Row> _rows = [];
    NetworkService? _service;
    TextBlock _note = null!;
    Grid _networks = null!;
    ListBox _list = null!;
    TextBlock _name = null!;
    TextBlock _status = null!;
    TextBlock _security = null!;
    TextBlock _problem = null!;
    ToggleSwitch _automatic = null!;
    Button _forget = null!;
    Detail _addresses = null!, _gateways = null!, _servers = null!, _adapter = null!, _hardware = null!;
    IReadOnlyList<Entry> _entries = [];
    string? _selected;
    Func<string>? _said;
    bool _started;
    bool _busy;
    bool _refreshing;

    /// <summary>A network to show: saved, connected, or both.</summary>
    sealed record Entry(string Key, SavedNetwork? Saved, NetworkConnection? Connection)
    {
        public string Name => Connection?.Name is { Length: > 0 } name ? name : Saved?.Name ?? "";

        public NetworkKind Kind => Connection?.Kind ?? Saved?.Kind ?? NetworkKind.Wifi;
    }

    NetworkState State => _service?.State ?? NetworkState.None;

    Entry? Selected => _entries.FirstOrDefault(e => e.Key == _selected);

    protected override Control Build()
    {
        _service = Context.Network();
        _service.Changed += (_, _) => Refresh();
        _service.Diagnostic += (_, what) => Log.Write($"page network: {what}");

        _note = new TextBlock { Name = "NetworkNote", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
        _list = new ListBox { Name = "Networks", SelectionMode = SelectionMode.AlwaysSelected, MaxHeight = 420, VerticalAlignment = VerticalAlignment.Top };
        _list.Res(ListBox.BackgroundProperty, "Reika.Brush.Surface300");
        // Not the virtualizing panel, a ListBox's own: it does not show a row
        // again that was taken out and put back, as ShowList does.
        _list.ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel());
        _list.Bind(AutomationProperties.NameProperty, L.Observe(() => Strings.NetworkSaved));
        _list.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _list.SelectedItem is not ListBoxItem { Tag: string key } || key == _selected)
                return;
            _selected = key;
            _said = null;
            Refresh();
        };

        _name = new TextBlock { Name = "NetworkName", Classes = { "heading" }, TextWrapping = TextWrapping.Wrap }.AsData();
        _status = new TextBlock { Name = "NetworkStatus" };
        _security = new TextBlock { Name = "NetworkSecurity", Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        _problem = new TextBlock { Name = "NetworkProblem", TextWrapping = TextWrapping.Wrap };
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        _automatic = new ToggleSwitch { Name = "ConnectAutomatically" };
        _automatic.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.NetworkAutomatic));
        _automatic.IsCheckedChanged += (_, _) =>
        {
            if (!_refreshing)
                SetAutomatic(_automatic.IsChecked == true);
        };
        _addresses = new Detail("Addresses", () => Strings.NetworkAddresses);
        _gateways = new Detail("Gateways", () => Strings.NetworkGateway);
        _servers = new Detail("NameServers", () => Strings.NetworkDns);
        _adapter = new Detail("Adapter", () => Strings.NetworkAdapter);
        _hardware = new Detail("HardwareAddress", () => Strings.NetworkHardware);
        _forget = new Button { Name = "Forget", HorizontalAlignment = HorizontalAlignment.Left };
        _forget.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.NetworkForget));
        _forget.Click += (_, _) => AskToForget();

        var details = new StackPanel
        {
            Spacing = 14,
            Children =
            {
                new StackPanel { Spacing = 4, Children = { _name, _status, _security } },
                new PixelLine().Res(PixelLine.BrushProperty, "Reika.Brush.Line"),
                _problem,
                Setting(() => Strings.NetworkAutomatic, _automatic),
                Setting(() => Strings.NetworkAddresses, _addresses),
                _gateways,
                Setting(() => Strings.NetworkDns, _servers),
                _adapter,
                Setting(() => Strings.NetworkHardware, _hardware),
                Setting(() => Strings.NetworkForget, _forget),
            },
        };
        Grid.SetColumn(details, 1);
        _networks = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("2*,3*"),
            ColumnSpacing = 24,
            Children = { Setting(() => Strings.NetworkSaved, _list), details },
        };
        L.LanguageChanged += OnLanguage;
        _ = StartAsync(_service);
        return new StackPanel { Children = { _note, _networks } };
    }

    void OnLanguage(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);

    async Task StartAsync(NetworkService service)
    {
        await service.StartAsync();
        _started = true;
        Log.Write($"page network: {(service.State.Available ? "ready" : "no service")}");
        Refresh();
    }

    /// <summary>The connected ones first, then the saved ones by name.</summary>
    static IReadOnlyList<Entry> Entries(NetworkState state)
    {
        var connected = state.Connections.DistinctBy(c => c.SavedId ?? c.Interface)
            .Select(c => new Entry(c.SavedId ?? c.Interface, state.Saved.FirstOrDefault(s => s.Id == c.SavedId), c)).ToList();
        return [.. connected, .. state.Saved.Where(s => connected.All(c => c.Key != s.Id)).Select(s => new Entry(s.Id, s, null))];
    }

    public override void Refresh()
    {
        if (_service is null)
            return;
        _refreshing = true;
        try
        {
            var state = State;
            _entries = Entries(state);
            if (Selected is null)
            {
                _selected = _entries.Count > 0 ? _entries[0].Key : null;
                _said = null;
            }
            _note.Text = !state.Available ? Strings.NetworkNoService : Strings.NetworkNone;
            _note.IsVisible = _started && _entries.Count == 0;
            _networks.IsVisible = _entries.Count > 0;
            ShowList(state);
            if (Selected is { } entry)
                ShowDetails(entry, state);
        }
        finally
        {
            _refreshing = false;
        }
    }

    void ShowList(NetworkState state)
    {
        foreach (var gone in _rows.Keys.Except(_entries.Select(e => e.Key)).ToList())
            _rows.Remove(gone);
        foreach (var entry in _entries)
        {
            if (!_rows.TryGetValue(entry.Key, out var row))
                _rows[entry.Key] = row = new Row(entry.Key);
            row.Set(entry, Words(entry, state));
        }
        // Only when they differ: a row that is taken out loses the keyboard.
        if (!_list.Items.OfType<ListBoxItem>().Select(i => i.Tag).SequenceEqual(_entries.Select(e => e.Key)))
        {
            var focused = _list.IsKeyboardFocusWithin;
            _list.Items.Clear();
            foreach (var entry in _entries)
                _list.Items.Add(_rows[entry.Key].Item);
            if (focused)
                Dispatcher.UIThread.Post(() => (_list.SelectedItem as ListBoxItem)?.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
        }
        _list.SelectedItem = _selected is not null && _rows.TryGetValue(_selected, out var chosen) ? chosen.Item : null;
    }

    void ShowDetails(Entry entry, NetworkState state)
    {
        _name.Text = entry.Name;
        _status.Text = Words(entry, state);
        _status.Res(TextBlock.ForegroundProperty, Color(entry, state));
        var security = entry.Saved is { Kind: NetworkKind.Wifi } wifi ? Security(wifi.Security) : null;
        _security.Text = security is not null && entry.Saved!.Hidden ? Strings.NetworkHiddenToo(security) : security;
        _security.IsVisible = security is not null;
        _problem.Text = _said?.Invoke();
        _problem.IsVisible = _said is not null;
        _automatic.IsVisible = entry.Saved is not null;
        // While it is being changed, what was asked for.
        if (!_busy)
            _automatic.IsChecked = entry.Saved?.AutoConnect == true;
        // NetworkManager does not make a forgotten cable's connection again,
        // and nothing in Reika can.
        _forget.IsVisible = entry.Saved is { Kind: NetworkKind.Wifi };
        var connection = entry.Connection;
        _addresses.Set(connection?.Addresses);
        _gateways.Set(connection?.Gateways);
        _servers.Set(connection?.NameServers);
        _adapter.Set(connection is { Interface.Length: > 0 } ? [connection.Interface] : null);
        _hardware.Set(connection is { HardwareAddress.Length: > 0 } ? [connection.HardwareAddress] : null);
    }

    /// <summary>What is known of the internet, which is reached through the first connection.</summary>
    static InternetAccess Internet(Entry entry, NetworkState state) =>
        entry.Connection is { Stage: LinkStage.Connected } connection && connection == state.Connections.FirstOrDefault(c => c.Stage == LinkStage.Connected)
            ? state.Internet : InternetAccess.Unknown;

    static string Words(Entry entry, NetworkState state) => entry.Connection?.Stage switch
    {
        LinkStage.Connected => Internet(entry, state) switch
        {
            InternetAccess.SignIn => Strings.NetworkSignIn,
            InternetAccess.Limited => Strings.NetworkNoInternet,
            _ => Strings.NetworkConnected,
        },
        LinkStage.Connecting => Strings.NetworkConnecting,
        _ => Strings.NetworkNotConnected,
    };

    static string Color(Entry entry, NetworkState state) => entry.Connection?.Stage != LinkStage.Connected ? "Reika.Brush.InkMuted"
        : Internet(entry, state) is InternetAccess.SignIn or InternetAccess.Limited ? "Reika.Brush.Amber" : "Reika.Brush.Phosphor";

    static string Security(WifiSecurity security) => security switch
    {
        WifiSecurity.Open => Strings.NetworkSecurityOpen,
        WifiSecurity.Password => Strings.NetworkSecurityPassword,
        WifiSecurity.Enterprise => Strings.NetworkSecurityAccount,
        _ => Strings.NetworkSecurityOld,
    };

    async void SetAutomatic(bool on)
    {
        if (_service is not { } service || Selected?.Saved is not { } saved)
            return;
        if (_busy)
        {
            Dispatcher.UIThread.Post(Refresh);
            return;
        }
        _busy = true;
        var done = await service.SetAutoConnectAsync(saved.Id, on);
        if (done)
            await HearAsync(state => state.Saved.FirstOrDefault(s => s.Id == saved.Id) is not { } now || now.AutoConnect == on);
        _busy = false;
        Finish($"connect automatically {(on ? "on" : "off")}", saved.Id, done);
    }

    void AskToForget()
    {
        if (_busy || Selected is not { Saved: { } saved } entry || Context.ShowDialog is not { } show)
            return;
        var forget = new Button { Name = "ForgetNetwork", Classes = { "primary" }, Content = Strings.NetworkForgetYes };
        var cancel = new Button { Name = "KeepNetwork", Content = Strings.NetworkForgetCancel };
        var card = new DialogCard
        {
            Name = "ForgetDialog",
            Tone = DialogTone.Attention,
            Header = Strings.NetworkForgetTitle,
            Content = new StackPanel
            {
                Spacing = 8,
                MaxWidth = 380,
                Children =
                {
                    new TextBlock { Text = entry.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }.AsData(),
                    new TextBlock
                    {
                        Name = "ForgetText",
                        TextWrapping = TextWrapping.Wrap,
                        Text = saved.Security == WifiSecurity.Open ? Strings.NetworkForgetOpen : Strings.NetworkForgetPassword,
                    },
                },
            },
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, forget } },
        };
        void Close()
        {
            show(null);
            _forget.Focus();
        }
        card.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Close());
        cancel.Click += (_, _) => Close();
        forget.Click += (_, _) =>
        {
            Close();
            Forget(saved.Id);
        };
        // The answer that changes nothing.
        cancel.Loaded += (_, _) => cancel.Focus();
        show(card);
    }

    async void Forget(string id)
    {
        if (_service is not { } service || _busy)
            return;
        _busy = true;
        var done = await service.ForgetAsync(id);
        if (done)
            await HearAsync(state => state.Saved.All(s => s.Id != id));
        _busy = false;
        Finish("forget", id, done);
    }

    /// <summary>Waits until a change that was made is in the state, which tells of it on its own.</summary>
    async Task HearAsync(Func<NetworkState, bool> heard)
    {
        var until = DateTime.UtcNow + Heard;
        while (_service is not null && !heard(State) && DateTime.UtcNow < until)
            await Task.Delay(30);
    }

    void Finish(string what, string id, bool done)
    {
        Log.Write($"page network: {what}: {(done ? "Done" : "Failed")}");
        // Said beside the network it is about.
        _said = done || id != _selected ? null : () => Strings.NetworkFailed;
        // Also puts a switch back that could not be changed.
        Refresh();
    }

    public override void Closing()
    {
        L.LanguageChanged -= OnLanguage;
        if (_service is { } service)
            _ = service.DisposeAsync();
        _service = null;
    }

    /// <summary>Nothing here is in a file.</summary>
    public override void Defaults()
    {
    }

    /// <summary>A network in the list: its glyph, name, and state in words.</summary>
    sealed class Row
    {
        readonly Icon _icon = new() { Size = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        readonly TextBlock _name = new TextBlock { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
        readonly TextBlock _state = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };

        public Row(string key)
        {
            Item = new ListBoxItem
            {
                Tag = key,
                Content = new DockPanel { Children = { _icon.Docked(Dock.Left), new StackPanel { Children = { _name, _state } } } },
            };
            Item.Res(StyledElement.ThemeProperty, "Reika.Settings.ListRow");
        }

        public ListBoxItem Item { get; }

        public void Set(Entry entry, string words)
        {
            _icon.Glyph = entry.Kind == NetworkKind.Wired ? "wired" : "wifi";
            _icon.Res(Icon.ForegroundProperty, entry.Connection is null ? "Reika.Brush.InkMuted" : "Reika.Brush.Cyan");
            _name.Text = entry.Name;
            _state.Text = words;
            AutomationProperties.SetName(Item, $"{entry.Name}, {words}");
        }
    }

    /// <summary>What cannot be changed here: a label over its values, one to a line, which can be selected and copied.</summary>
    sealed class Detail : StackPanel
    {
        readonly SelectableTextBlock _values;

        public Detail(string name, Func<string> label)
        {
            Name = name;
            Spacing = 2;
            var title = Ui.Text(label, "muted");
            title.FontSize = 12;
            _values = new SelectableTextBlock { Classes = { "mono" }, TextWrapping = TextWrapping.Wrap }.AsData();
            _values.Res(SelectableTextBlock.SelectionBrushProperty, "Reika.Brush.CyanHaze");
            AutomationProperties.SetLabeledBy(_values, title);
            Children.AddRange([title, _values]);
        }

        public string? Values => _values.Text;

        public void Set(IReadOnlyList<string>? values)
        {
            IsVisible = values is { Count: > 0 };
            var text = values is null ? "" : string.Join('\n', values);
            // The same again would drop a selection.
            if (_values.Text != text)
                _values.Text = text;
        }
    }
}

// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Settings.Files;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Chooses the time zone: a search field over the list of cities, with
/// their country and difference from UTC. Up and Down move in the list
/// while typing; Enter, a double click, or the button chooses.
/// </summary>
sealed class ZoneDialog
{
    readonly TextBox _search = new() { Name = "ZoneSearch", Classes = { "search" } };
    readonly ListBox _list = new() { Name = "Zones", Height = 280, SelectionMode = SelectionMode.Single };
    readonly TextBlock _none = Ui.Text(() => Strings.DatetimeChooseNone, "muted");
    readonly Button _set = new() { Name = "SetZone", Classes = { "primary" } };
    readonly string _current;
    IReadOnlyList<ZoneChoice> _choices = [];

    /// <param name="current">The zone in effect, chosen at first.</param>
    /// <param name="answer">Gets the zone's ID, or null when canceled; called once.</param>
    public ZoneDialog(string current, Action<string?> answer)
    {
        _current = current;
        _search.Bind(TextBox.PlaceholderTextProperty, L.Observe(() => Strings.DatetimeChooseSearch));
        _search.TextChanged += (_, _) => Show();
        _list.ItemTemplate = new FuncDataTemplate<ZoneChoice>((zone, _) => zone is null ? null : Row(zone));
        _list.Res(ItemsControl.ItemContainerThemeProperty, "Reika.Settings.ListRow");
        _list.Res(ListBox.BackgroundProperty, "Reika.Brush.Surface300");
        AutomationProperties.SetName(_list, Strings.DatetimeChoose);
        _list.SelectionChanged += (_, _) => _set.IsEnabled = Chosen is not null;
        _list.DoubleTapped += (_, e) =>
        {
            // On a row, not on the scroll bar.
            if ((e.Source as Control)?.DataContext is ZoneChoice)
                Answer();
        };
        _none.Name = "NoZones";
        _none.IsVisible = false;
        _set.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DatetimeChooseSet));
        _set.IsEnabled = false;
        _set.Click += (_, _) => Answer();
        var cancel = new Button { Name = "CancelZone" };
        cancel.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.DatetimeChooseCancel));
        cancel.Click += (_, _) => answer(null);
        View = new DialogCard
        {
            Name = "ZoneDialog",
            Icon = "globe",
            Header = Strings.DatetimeChoose,
            Content = new StackPanel { Spacing = 10, Children = { _search, new Panel { Height = 280, Children = { _list, _none } } } },
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, _set } },
        };
        View.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => answer(null));
        _search.Loaded += (_, _) => _search.Focus();
        _search.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        _list.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            Answer();
        };

        void Answer()
        {
            if (Chosen is { } zone)
                answer(zone.Id);
        }

        void OnKey(object? sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    Answer();
                    break;
                case Key.Down:
                    Move(1);
                    break;
                case Key.Up:
                    Move(-1);
                    break;
                case Key.PageDown:
                    Move(8);
                    break;
                case Key.PageUp:
                    Move(-8);
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }
    }

    public DialogCard View { get; }

    ZoneChoice? Chosen => _list.SelectedItem as ZoneChoice;

    /// <summary>The zones, once they are read.</summary>
    public void Fill(IReadOnlyList<ZoneChoice> choices)
    {
        _choices = choices;
        Show();
    }

    void Show()
    {
        var typed = _search.Text ?? "";
        var found = TimeZones.Search(_choices, typed);
        _list.ItemsSource = found;
        // The zone in effect while nothing is typed; then the best match.
        _list.SelectedItem = (typed.Trim().Length == 0 ? found.FirstOrDefault(z => z.Id == _current) : null) ?? found.FirstOrDefault();
        _none.IsVisible = _choices.Count > 0 && found.Count == 0;
        _list.IsVisible = !_none.IsVisible;
        _set.IsEnabled = Chosen is not null;
        Dispatcher.UIThread.Post(() =>
        {
            // With some of the zones after it.
            if (_list.SelectedIndex >= 0)
                _list.ScrollIntoView(Math.Min(_list.SelectedIndex + 4, _list.ItemCount - 1));
            Reveal();
        }, DispatcherPriority.Background);
    }

    void Move(int by)
    {
        if (_list.ItemCount == 0)
            return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + by, 0, _list.ItemCount - 1);
        Reveal();
    }

    void Reveal()
    {
        if (_list.SelectedIndex >= 0)
            _list.ScrollIntoView(_list.SelectedIndex);
    }

    static DockPanel Row(ZoneChoice zone)
    {
        var offset = new TextBlock { Text = zone.OffsetText, Classes = { "mono", "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var city = new TextBlock { Text = zone.City };
        var country = new TextBlock { Text = zone.Country, Classes = { "muted" }, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        return new DockPanel { Children = { offset.Docked(Dock.Right), city.Docked(Dock.Left), country } }.AsData();
    }
}

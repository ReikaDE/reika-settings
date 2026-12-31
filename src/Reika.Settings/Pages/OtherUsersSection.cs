// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Accounts;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// The other users of this computer, on the Users page: adding one, and
/// managing each. Changes ask for an administrator's password. No name is
/// logged.
/// </summary>
sealed class OtherUsersSection
{
    /// <summary>
    /// accountsservice follows its own changes a moment later. A user added
    /// before that gets the number of the one just deleted, and is taken for
    /// them.
    /// </summary>
    static readonly TimeSpan Settling = TimeSpan.FromSeconds(1.5);

    readonly SettingsContext _context;
    readonly AccountService _service;
    readonly StackPanel _list = new() { Name = "OtherUsers", Width = 460, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock _none = Ui.Text(() => Strings.UsersOthersNone, "muted");
    readonly Button _add = new() { Name = "AddUser", HorizontalAlignment = HorizontalAlignment.Left };
    ManageUserDialog? _managing;
    // What the rows were made for.
    (AccountState State, string Language)? _made;
    // Whose button gets the keyboard back; 0 is "Add user…".
    uint? _focus;
    bool _busy;

    public OtherUsersSection(SettingsContext context, AccountService service)
    {
        _context = context;
        _service = service;
        _none.Name = "NoOtherUsers";
        _none.Margin = new Thickness(0, 6, 0, 0);
        _add.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersAdd));
        _add.Click += (_, _) => Add();
        Field = Ui.Field(() => Strings.UsersOthersList, new StackPanel { Spacing = 10, Children = { _none, _list, _add } });
        View = Ui.Section(() => Strings.UsersOthers, Field);
        View.IsVisible = false;
    }

    public Control View { get; }

    /// <summary>What search finds.</summary>
    public Control Field { get; }

    public void Refresh()
    {
        var state = _service.State;
        View.IsVisible = state.You is not null;
        var others = state.Users.Where(u => !u.IsYou).ToList();
        _none.IsVisible = others.Count == 0;
        _list.IsVisible = !_none.IsVisible;
        _list.IsEnabled = _add.IsEnabled = !_busy;
        var now = (state, L.Language);
        if (_made != now)
        {
            _made = now;
            _list.Children.Clear();
            foreach (var user in others)
                _list.Children.Add(Row(user));
        }
        _managing?.Refresh();
        if (_focus is { } uid && !_busy)
        {
            _focus = null;
            var to = _list.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<DockPanel>()).SelectMany(p => p.Children.OfType<Button>())
                .FirstOrDefault(b => b.Tag is uint tag && tag == uid) ?? _add;
            Dispatcher.UIThread.Post(() =>
            {
                // Not away from where the user went meanwhile.
                if (TopLevel.GetTopLevel(to) is { FocusManager: { } focus } top
                    && focus.GetFocusedElement() is var element && (element is null || element == top || element is Control { IsEffectivelyVisible: false } or Control { IsEffectivelyEnabled: false }))
                    to.Focus();
            }, DispatcherPriority.Loaded);
        }
    }

    Panel Row(UserAccount user)
    {
        var avatar = new Avatar(32, 14, user.Name) { VerticalAlignment = VerticalAlignment.Center };
        avatar.Show(user.Picture);
        var manage = new Button { Name = "ManageUser", Content = Strings.UsersManage, Tag = user.Uid, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(manage, Strings.UsersManageName(user.Name));
        manage.Click += (_, _) => Manage(user);
        var row = new DockPanel
        {
            Margin = new Thickness(0, 6),
            Children =
            {
                avatar.Docked(Dock.Left),
                manage.Docked(Dock.Right),
                new StackPanel
                {
                    Margin = new Thickness(12, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = user.Name, TextTrimming = TextTrimming.CharacterEllipsis }.AsData(),
                        new TextBlock
                        {
                            Name = "OtherType",
                            FontSize = 12,
                            Classes = { "muted" },
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            Text = user.IsLocked ? Strings.UsersNoPassword : user.IsAdministrator ? Strings.UsersTypeAdministrator : Strings.UsersTypeStandard,
                        },
                    },
                },
            },
        };
        return new Panel { Children = { row, new PixelLine { VerticalAlignment = VerticalAlignment.Bottom }.Res(PixelLine.BrushProperty, "Reika.Brush.Line") } };
    }

    /// <summary>Takes the dialog away, and gives the keyboard back.</summary>
    void Closed(uint uid)
    {
        _managing = null;
        _context.ShowDialog?.Invoke(null);
        _focus = uid;
        Refresh();
    }

    void Add()
    {
        if (_context.ShowDialog is not { } show || _busy)
            return;
        var dialog = new AddUserDialog(login => _service.State.Users.Any(u => u.Login == login), _context.HomesFolder,
            async (login, name, administrator, password) =>
            {
                var result = await _service.CreateAsync(login, name, administrator, password);
                Log.Write($"page users: add a user: {result}");
                return result;
            }, () => Closed(0));
        show(dialog.View);
    }

    void Manage(UserAccount user)
    {
        if (_context.ShowDialog is not { } show || _busy)
            return;
        // The number alone may be another's by now.
        UserAccount? Now() => _service.State.Users.FirstOrDefault(u => u.Uid == user.Uid && u.Login == user.Login);
        if (Now() is null)
            return;
        var dialog = _managing = new ManageUserDialog(Now, u => _service.State.IsLastAdministrator(u), async (what, change) =>
        {
            if (Now() is not { } now)
                return AccountResult.Failed;
            var result = await change(_service, now);
            Log.Write($"page users: {what}: {result}");
            if (result == AccountResult.Done && _service.State.Users.All(u => u.Uid != user.Uid))
                Settle();
            return result;
        }, () => Closed(user.Uid));
        show(dialog.View);
    }

    /// <summary>After a deletion, nobody is added for a moment.</summary>
    async void Settle()
    {
        _busy = true;
        Refresh();
        await Task.Delay(Settling);
        _busy = false;
        Refresh();
    }
}

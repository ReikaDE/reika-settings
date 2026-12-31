// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Accounts;
using Reika.Settings.Files;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Users: your picture, name, password, and fingerprints, and the other users. The picture and the name are
/// accountsservice's, so every program that asks it shows them; the password
/// is changed by the system's own <c>passwd</c>. Your account type and the
/// other users need an administrator. No name is logged.
/// </summary>
sealed class UsersPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "users";
    public override PageGroup Group => PageGroup.System;
    public override string Glyph => "user";
    public override string Title => Strings.PageUsers;
    public override IReadOnlyList<SettingsSource> Sources => [];
    public override bool HasFooter => false;

    AccountService? _service;
    Avatar _avatar = null!;
    TextBlock _name = null!;
    TextBlock _login = null!;
    Button _choose = null!;
    Button _remove = null!;
    TextBox _fullName = null!;
    Button _save = null!;
    TextBlock _type = null!;
    Button _changeType = null!;
    TextBlock _last = null!;
    Button _password = null!;
    TextBlock _absent = null!;
    TextBlock _problem = null!;
    Control _section = null!;
    FingerprintSection _fingerprints = null!;
    OtherUsersSection _others = null!;
    (string? File, DateTime Time)? _shown;
    string? _known;
    Func<string>? _said;
    bool _started;
    bool _busy;

    UserAccount? You => _service?.State.You;

    protected override Control Build()
    {
        _service = Context.Accounts();
        _service.Changed += (_, _) => Refresh();
        _service.Diagnostic += (_, what) => Log.Write($"page users: {what}");

        _avatar = new Avatar(64, 26, "") { Name = "Avatar", Corners = ChamferCorners.Diagonal, Chamfer = 10 };
        // Names are the user's own.
        _name = new TextBlock { Name = "FullName", FontSize = 20, LineHeight = 26, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
        _login = new TextBlock { Name = "Login", Classes = { "mono", "muted" }, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
        _choose = new Button { Name = "ChangePicture" };
        _choose.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersPictureChange));
        _choose.Click += (_, _) => ChoosePicture();
        _remove = new Button { Name = "RemovePicture", Classes = { "ghost" } };
        _remove.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersPictureRemove));
        _remove.Click += (_, _) => Set("picture removed", (service, you) => service.SetPictureAsync(you, null));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), Children = { _remove, _choose } };
        var me = new DockPanel
        {
            Margin = new Thickness(0, 4, 0, 6),
            Children =
            {
                _avatar.Docked(Dock.Left),
                buttons.Docked(Dock.Right),
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), Children = { _name, _login } },
            },
        };

        _absent = Ui.Text(() => Strings.UsersNoService, "muted");
        _absent.Name = "NoAccounts";
        _problem = new TextBlock { Name = "UserProblem", TextWrapping = TextWrapping.Wrap };
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");

        _fullName = new TextBox { Name = "Name", Width = 240, MaxLength = 128 };
        _fullName.TextChanged += (_, _) => ShowSave();
        _fullName.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _save.IsEnabled)
            {
                e.Handled = true;
                SaveName();
            }
            else if (e.Key == Key.Escape && You is { } you && _fullName.Text != you.Name)
            {
                e.Handled = true;
                _fullName.Text = you.Name;
            }
        };
        _save = new Button { Name = "SaveName" };
        _save.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersNameSave));
        _save.Click += (_, _) => SaveName();
        _type = new TextBlock { Name = "AccountType", VerticalAlignment = VerticalAlignment.Center };
        _changeType = new Button { Name = "ChangeYourType", VerticalAlignment = VerticalAlignment.Center };
        _changeType.Click += (_, _) => ChangeType();
        _last = Ui.Text(() => Strings.UsersLastAdministratorYou, "hint");
        _last.Name = "LastAdministrator";
        _last.FontSize = 12;
        _password = new Button { Name = "ChangePassword" };
        _password.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersPasswordChange));
        _password.Click += (_, _) => ChangePassword();

        _section = Ui.Section(() => Strings.UsersYou,
            Setting(() => Strings.UsersPicture, me),
            _problem,
            Setting(() => Strings.UsersName, Ui.Field(() => Strings.UsersName,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _fullName, _save } }, () => Strings.UsersNameHint)),
            Setting(() => Strings.UsersType, Ui.Field(() => Strings.UsersType, new StackPanel
            {
                Spacing = 6,
                Children = { new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _type, _changeType } }, _last },
            })),
            Setting(() => Strings.UsersPassword, Ui.Field(() => Strings.UsersPassword, _password)));

        L.LanguageChanged += OnLanguage;
        _ = StartAsync(_service);
        _fingerprints = new FingerprintSection(Context);
        // Without a reader, search does not find it.
        _fingerprints.Found += (_, _) => Setting(() => Strings.UsersFingerprints, _fingerprints.Field);
        _fingerprints.Read();
        _others = new OtherUsersSection(Context, _service);
        Setting(() => Strings.UsersOthers, _others.Field);
        var view = new StackPanel { Children = { _absent, _section, _fingerprints.View, _others.View } };
        view.AttachedToVisualTree += (_, _) => _fingerprints.Read();
        return view;
    }

    void OnLanguage(object? sender, EventArgs e) => Dispatcher.UIThread.Post(Refresh);

    async Task StartAsync(AccountService service)
    {
        await service.StartAsync();
        _started = true;
        Log.Write($"page users: {(service.State.You is not null ? "ready" : "no service")}");
        Refresh();
    }

    public override void Refresh()
    {
        if (_service is null)
            return;
        _fingerprints.Refresh();
        _others.Refresh();
        var you = You;
        _absent.IsVisible = _started && you is null;
        _section.IsVisible = you is not null;
        _problem.Text = _said?.Invoke();
        _problem.IsVisible = _said is not null;
        if (you is null)
            return;
        _avatar.Shown = you.Name;
        if (_shown != (you.Picture, you.PictureTime))
        {
            _shown = (you.Picture, you.PictureTime);
            _avatar.Show(you.Picture);
        }
        _name.Text = you.Name;
        _login.Text = you.Login;
        // What is being typed stays, unless the name was changed.
        if (_known != you.Name)
        {
            _known = you.Name;
            _fullName.Text = you.Name;
        }
        _type.Text = you.IsAdministrator ? Strings.UsersTypeAdministrator : Strings.UsersTypeStandard;
        _changeType.Content = you.IsAdministrator ? Strings.UsersBeStandard : Strings.UsersMakeAdministrator;
        _last.IsVisible = _service.State.IsLastAdministrator(you);
        _changeType.IsVisible = !_last.IsVisible;
        _changeType.IsEnabled = !_busy;
        _choose.IsEnabled = _remove.IsEnabled = _fullName.IsEnabled = !_busy;
        // One from ~/.face was not set here, and is not removed here.
        _remove.IsVisible = you.Picture is { } picture && Path.GetFileName(picture) != ".face";
        ShowSave();
    }

    void ShowSave()
    {
        var typed = _fullName.Text?.Trim() ?? "";
        _save.IsEnabled = !_busy && You is { } you && typed.Length > 0 && typed != you.Name && AccountNames.IsName(typed);
    }

    void SaveName()
    {
        var name = _fullName.Text?.Trim() ?? "";
        Set("name", (service, you) => service.SetNameAsync(you, name));
    }

    async void ChoosePicture()
    {
        string? file;
        try
        {
            file = await Context.ChoosePicture(_choose);
        }
        catch (Exception e)
        {
            Log.Write($"page users: no file dialog: {e.Message}");
            _said = () => Strings.UsersFailed;
            Refresh();
            return;
        }
        if (file is not null)
            Set("picture", (service, you) => SetPictureAsync(service, you, file));
    }

    async Task<AccountResult?> SetPictureAsync(AccountService service, UserAccount you, string file)
    {
        var made = await Task.Run(() => PictureFile.Make(file, Context.RuntimeFolder));
        if (made is null)
            return null;
        try
        {
            return await service.SetPictureAsync(you, made);
        }
        finally
        {
            File.Delete(made);
        }
    }

    void Set(string what, Func<AccountService, UserAccount, Task<AccountResult>> set) =>
        Set(what, async (service, you) => (AccountResult?)await set(service, you));

    /// <param name="what">For the log.</param>
    /// <param name="set">The change; null when the picture cannot be read.</param>
    async void Set(string what, Func<AccountService, UserAccount, Task<AccountResult?>> set)
    {
        if (_service is not { } service || You is not { } you || _busy)
            return;
        _busy = true;
        _said = null;
        Refresh();
        AccountResult? result;
        try
        {
            result = await set(service, you);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"page users: {what}: {e.GetType().Name}");
            result = AccountResult.Failed;
        }
        Log.Write($"page users: {what}: {result?.ToString() ?? "no picture"}");
        _busy = false;
        _said = result switch
        {
            AccountResult.Done => null,
            null => () => Strings.UsersPictureUnreadable,
            AccountResult.NotAllowed => () => Strings.UsersNotAllowed,
            AccountResult.LastAdministrator => () => Strings.UsersLastAdministratorYou,
            _ => () => Strings.UsersFailed,
        };
        Refresh();
    }

    void ChangeType()
    {
        if (You is not { } you)
            return;
        if (!you.IsAdministrator)
        {
            Set("account type", (service, now) => service.SetAdministratorAsync(now, true));
            return;
        }
        // Only another administrator can undo this.
        if (Context.ShowDialog is not { } show)
            return;
        var keep = new Button { Name = "Keep", Content = Strings.UsersPasswordCancel };
        var standard = new Button { Name = "Confirm", Classes = { "primary" }, Content = Strings.UsersMakeStandard };
        void Close()
        {
            show(null);
            _changeType.Focus();
        }
        var card = new DialogCard
        {
            Name = "StandardDialog",
            Tone = DialogTone.Attention,
            Header = Strings.UsersBeStandardTitle,
            Content = new TextBlock { Text = Strings.UsersBeStandardText, TextWrapping = TextWrapping.Wrap, MaxWidth = 380 },
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { keep, standard } },
        };
        card.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Close());
        keep.Click += (_, _) => Close();
        standard.Click += (_, _) =>
        {
            Close();
            Set("account type", (service, now) => service.SetAdministratorAsync(now, false));
        };
        keep.Loaded += (_, _) => keep.Focus();
        show(card);
    }

    void ChangePassword()
    {
        if (Context.ShowDialog is not { } show)
            return;
        var dialog = new PasswordDialog(Context, () =>
        {
            show(null);
            _password.Focus();
        });
        show(dialog.View);
    }

    public override void Closing()
    {
        L.LanguageChanged -= OnLanguage;
        if (_service is { } service)
        {
            _ = service.DisposeAsync();
            _fingerprints.Close();
        }
        _service = null;
    }

    /// <summary>Nothing here is in a file.</summary>
    public override void Defaults()
    {
    }
}

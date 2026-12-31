// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Accounts;
using Reika.UI;
using Reika.UI.Controls;

namespace Reika.Settings.Pages;

/// <summary>
/// Another user: administrator or not, a new password, and deleting them.
/// What must not be, accountsservice's client refuses; here it is only not
/// offered.
/// </summary>
sealed class ManageUserDialog : StepDialog
{
    readonly Func<UserAccount?> _user;
    readonly Func<UserAccount, bool> _last;
    readonly Func<string, Func<AccountService, UserAccount, Task<AccountResult>>, Task<AccountResult>> _change;
    readonly TextBlock _problem = new() { Name = "ManageProblem", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    bool _busy;
    bool _overview;
    // What the overview was made for.
    (UserAccount User, bool Last)? _made;

    /// <param name="user">The user, as last heard; null when they are gone.</param>
    /// <param name="last">Whether they are the last administrator who can sign in.</param>
    /// <param name="change">Makes a change, named for the log.</param>
    /// <param name="close">Takes the dialog away.</param>
    public ManageUserDialog(Func<UserAccount?> user, Func<UserAccount, bool> last,
        Func<string, Func<AccountService, UserAccount, Task<AccountResult>>, Task<AccountResult>> change, Action close)
        : base("ManageUserDialog", "user", Strings.UsersManageTitle, close)
    {
        _user = user;
        _last = last;
        _change = change;
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        Overview();
    }

    protected override bool CanClose => !_busy;

    /// <summary>The users changed.</summary>
    public void Refresh()
    {
        if (_busy || IsClosed)
            return;
        if (_user() is null)
            Close();
        else if (_overview && _user() is { } user && _made != (user, _last(user)))
            Overview();
    }

    void Say(string? problem)
    {
        _problem.Text = problem;
        _problem.IsVisible = problem is not null;
    }

    static StackPanel Who(UserAccount user) => new()
    {
        Children =
        {
            new TextBlock { Name = "ManagedName", Text = user.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.AsData(),
            new TextBlock { Text = user.Login, Classes = { "mono", "muted" }, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }.AsData(),
        },
    };

    static DockPanel Row(string label, Button button)
    {
        button.VerticalAlignment = VerticalAlignment.Center;
        return new DockPanel
        {
            Children = { button.Docked(Dock.Right), new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) } },
        };
    }

    static TextBlock Hint(Func<string> text)
    {
        var hint = Ui.Text(text, "hint");
        hint.FontSize = 12;
        return hint;
    }

    void Overview(string? problem = null)
    {
        if (_user() is not { } user)
        {
            Close();
            return;
        }
        var focused = _overview ? (TopLevel.GetTopLevel(View)?.FocusManager?.GetFocusedElement() as Control)?.Name : null;
        _overview = true;
        Say(problem);
        var last = _last(user);
        _made = (user, last);
        var type = Answer("ChangeType", user.IsAdministrator ? Strings.UsersMakeStandard : Strings.UsersMakeAdministrator, () => ChangeType(!user.IsAdministrator));
        var password = Answer("GivePassword", Strings.UsersGivePassword, Password);
        var delete = Answer("DeleteUser", Strings.UsersDelete, () => Delete());
        type.IsEnabled = delete.IsEnabled = !last;
        var close = Answer("CloseManage", Strings.UsersPasswordClose, Close, primary: true);
        List<Control> content =
        [
            Who(user),
            Row(user.IsAdministrator ? Strings.UsersTypeAdministrator : Strings.UsersTypeStandard, type),
            Row(user.IsLocked ? Strings.UsersNoPassword : Strings.UsersPassword, password),
            Row(Strings.UsersDeleteLabel, delete),
            _problem,
        ];
        if (last)
            content.Add(Hint(() => Strings.UsersLastAdministrator));
        var focus = new[] { type, password, delete }.FirstOrDefault(b => b.Name == focused && b.IsEnabled) ?? close;
        Show(focus, [.. content], close);
    }

    /// <summary>Makes a change; false when it did not work, and why was said.</summary>
    async Task<AccountResult> ChangeAsync(string what, Func<AccountService, UserAccount, Task<AccountResult>> change)
    {
        _busy = true;
        View.IsEnabled = false;
        Say(Strings.UsersWaiting);
        try
        {
            return await _change(what, change);
        }
        finally
        {
            _busy = false;
            View.IsEnabled = true;
            Say(null);
        }
    }

    static string? Problem(AccountResult result) => result switch
    {
        AccountResult.Done => null,
        AccountResult.NotAllowed => Strings.UsersNotAllowedAdministrator,
        AccountResult.LastAdministrator => Strings.UsersLastAdministrator,
        AccountResult.SignedIn => Strings.UsersDeleteSignedIn,
        _ => Strings.UsersFailed,
    };

    async void ChangeType(bool administrator) =>
        Overview(Problem(await ChangeAsync("account type", (service, user) => service.SetAdministratorAsync(user, administrator))));

    void Password()
    {
        if (_user() is not { } user)
            return;
        _overview = false;
        Say(null);
        var fields = new NewPassword();
        Button set = null!;
        set = Answer("SetUserPassword", Strings.UsersPasswordSet, Set, primary: true);
        set.IsEnabled = false;
        fields.Edited += (_, _) =>
        {
            set.IsEnabled = fields.IsFilled;
            Say(fields.CapsLock ? Strings.UsersPasswordCapsLock : null);
        };
        fields.Submitted += (_, _) => Set();
        Show(fields.First, [Who(user), fields, _problem, Hint(() => Strings.UsersGivePasswordHint)],
            Answer("Back", Strings.UsersPasswordCancel, () => Overview()), set);

        async void Set()
        {
            if (!set.IsEnabled || _busy)
                return;
            if (fields.Read() is not { } password)
            {
                Say(Strings.UsersPasswordDiffer);
                return;
            }
            AccountResult result;
            try
            {
                result = await ChangeAsync("a user's password", (service, now) => service.SetPasswordAsync(now, password));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(password);
            }
            if (result == AccountResult.Done)
                Overview();
            else
            {
                Say(Problem(result));
                set.Focus();
            }
        }
    }

    void Delete()
    {
        if (_user() is not { } user)
            return;
        _overview = false;
        Say(null);
        var files = new CheckBox { Name = "DeleteFiles", Content = Strings.UsersDeleteFiles };
        var hint = Hint(() => Strings.UsersDeleteKeepHint);
        files.IsCheckedChanged += (_, _) => hint.IsVisible = files.IsChecked != true;
        var back = Answer("Back", Strings.UsersPasswordCancel, () => Overview());
        var delete = Answer("DeleteNow", Strings.UsersDeleteNow, () =>
        {
            if (files.IsChecked == true)
                DeleteFiles(user);
            else
                Delete(false);
        }, primary: true);
        // The answer that changes nothing.
        Show(back, [Who(user), Ui.Text(() => Strings.UsersDeleteText), files, hint, _problem], back, delete);
    }

    /// <summary>Asked once more: this is the only change here that cannot be undone.</summary>
    void DeleteFiles(UserAccount user)
    {
        var back = Answer("Back", Strings.UsersPasswordCancel, () => Overview());
        Show(back, [Who(user), Ui.Text(() => Strings.UsersDeleteFilesText), _problem], back,
            Answer("DeleteWithFiles", Strings.UsersDeleteFilesNow, () => Delete(true), primary: true));
    }

    async void Delete(bool files)
    {
        var result = await ChangeAsync(files ? "delete a user with files" : "delete a user", (service, user) => service.DeleteAsync(user, files));
        if (result == AccountResult.Done)
            Close();
        else
            Overview(Problem(result));
    }
}

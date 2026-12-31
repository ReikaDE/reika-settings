// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Reika.Services.Accounts;
using Reika.UI.Controls;

namespace Reika.Settings.Pages;

/// <summary>Adds a user: the name, the login name, a password, and whether they are an administrator.</summary>
sealed class AddUserDialog : StepDialog
{
    /// <summary>Adds a user; the password is wiped by the caller.</summary>
    public delegate Task<AccountResult> Adding(string login, string name, bool administrator, ReadOnlyMemory<byte> password);

    readonly TextBox _name = new() { Name = "NewName", MaxLength = 128 };
    readonly TextBox _login = new() { Name = "NewLogin", MaxLength = 32 };
    readonly NewPassword _password = new();
    readonly CheckBox _administrator = new() { Name = "NewAdministrator", Content = Strings.UsersAddAdministrator };
    readonly TextBlock _problem = new() { Name = "AddUserProblem", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    readonly Button _add, _cancel;
    readonly Func<string, bool> _taken;
    readonly string _homes;
    readonly Adding _adding;
    // The login name follows the name until it is typed.
    string _suggested = "";
    bool _busy;

    /// <param name="taken">Whether a user has this login name.</param>
    /// <param name="homes">Where the users' folders are.</param>
    /// <param name="adding">Adds the user.</param>
    /// <param name="close">Takes the dialog away.</param>
    public AddUserDialog(Func<string, bool> taken, string homes, Adding adding, Action close)
        : base("AddUserDialog", "user", Strings.UsersAddTitle, close)
    {
        _taken = taken;
        _homes = homes;
        _adding = adding;
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        _name.PlaceholderText = Strings.UsersName;
        _login.PlaceholderText = Strings.UsersAddLogin;
        AutomationProperties.SetName(_name, Strings.UsersName);
        AutomationProperties.SetName(_login, Strings.UsersAddLogin);
        _name.TextChanged += (_, _) =>
        {
            if ((_login.Text ?? "") == _suggested)
                _login.Text = _suggested = Suggest(_name.Text ?? "");
            Edited();
        };
        _login.TextChanged += (_, _) => Edited();
        _password.Edited += (_, _) => Edited();
        _password.Submitted += (_, _) => Add();
        Next(_name, _login);
        Next(_login, _password.First);
        _add = Answer("AddUserNow", Strings.UsersAddNow, Add, primary: true);
        _cancel = Answer("CancelAddUser", Strings.UsersPasswordCancel, Close);
        var hint = Ui.Text(() => Strings.UsersAddLoginHint, "hint");
        hint.FontSize = 12;
        Edited();
        Show(_name, [_name, _login, hint, _password, _administrator, _problem], _cancel, _add);
    }

    protected override bool CanClose => !_busy;

    static void Next(TextBox from, Control to) => from.KeyDown += (_, e) =>
    {
        if (e.Key != Key.Enter)
            return;
        e.Handled = true;
        to.Focus();
    };

    /// <summary>A login name from the first word of a name, if it is written with these letters.</summary>
    internal static string Suggest(string name)
    {
        var first = name.Trim().Split(' ')[0].ToLowerInvariant();
        return AccountNames.IsLogin(first) ? first : "";
    }

    void Edited()
    {
        if (_add is null)
            return;
        _name.IsEnabled = _login.IsEnabled = _password.IsEnabled = _administrator.IsEnabled = _cancel.IsEnabled = !_busy;
        _add.IsEnabled = !_busy && AccountNames.IsName(_name.Text ?? "") && AccountNames.IsLogin(_login.Text ?? "") && _password.IsFilled;
        Say(_busy ? Strings.UsersWaiting : _password.CapsLock ? Strings.UsersPasswordCapsLock : null);
    }

    void Say(string? what)
    {
        _problem.Text = what;
        _problem.IsVisible = what is not null;
    }

    async void Add()
    {
        if (!_add.IsEnabled)
            return;
        var (login, name) = (_login.Text!, _name.Text!.Trim());
        // A folder that is there belongs to a deleted user: the new one could not open it, nor sign in properly.
        var problem = _taken(login) ? Strings.UsersAddExists
            : Path.Exists(Path.Combine(_homes, login)) ? Strings.UsersAddFolder(Path.Combine(_homes, login)) : null;
        if (problem is not null)
        {
            _login.Focus();
            Say(problem);
            return;
        }
        if (_password.Read() is not { } password)
        {
            Say(Strings.UsersPasswordDiffer);
            return;
        }
        _busy = true;
        Edited();
        AccountResult result;
        try
        {
            result = await _adding(login, name, _administrator.IsChecked == true, password);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(password);
        }
        _busy = false;
        Edited();
        if (IsClosed)
            return;
        switch (result)
        {
            case AccountResult.Done:
                Close();
                break;
            case AccountResult.WithoutPassword:
                _password.Clear();
                var close = Answer("CloseAddUser", Strings.UsersPasswordClose, Close, primary: true);
                var text = Ui.Text(() => Strings.UsersAddNoPassword);
                text.Name = "AddedNoPassword";
                Show(close, [text], close);
                break;
            default:
                _add.Focus();
                Say(result switch
                {
                    AccountResult.NotAllowed => Strings.UsersAddNotAllowed,
                    AccountResult.Exists => Strings.UsersAddExists,
                    _ => Strings.UsersAddFailed,
                });
                break;
        }
    }
}

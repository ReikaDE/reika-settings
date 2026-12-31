// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Reika.Services.Accounts;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Changes your password: the present one, and the new one twice. Afterward
/// it offers KWallet's own dialog, as the wallet keeps the old password.
/// </summary>
sealed class PasswordDialog
{
    readonly PasswordField _present, _next, _again;
    readonly TextBlock _problem = new() { Name = "PasswordProblem", TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    readonly Button _set = new() { Name = "SetPassword", Classes = { "primary" } };
    readonly Button _cancel = new() { Name = "CancelPassword" };
    readonly SettingsContext _context;
    readonly Action _close;
    bool _busy;

    /// <param name="context">What changes the password, and the wallet.</param>
    /// <param name="close">Closes the dialog; called once.</param>
    public PasswordDialog(SettingsContext context, Action close)
    {
        _context = context;
        _close = close;
        _present = Field("PresentPassword", () => Strings.UsersPasswordPresent);
        _next = Field("NewPassword", () => Strings.UsersPasswordNew);
        _again = Field("NewPasswordAgain", () => Strings.UsersPasswordAgain);
        _present.Submitted += (_, _) => _next.Focus();
        _next.Submitted += (_, _) => _again.Focus();
        _again.Submitted += (_, _) => Change();
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        _set.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersPasswordSet));
        _set.Click += (_, _) => Change();
        _cancel.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersPasswordCancel));
        _cancel.Click += (_, _) => Close();
        var wallet = Ui.Text(() => Strings.UsersPasswordWalletHint, "hint");
        wallet.FontSize = 12;
        View = new DialogCard
        {
            Name = "PasswordDialog",
            Icon = "key",
            Header = Strings.UsersPasswordTitle,
            Content = new StackPanel { Spacing = 10, Children = { _present, _next, _again, _problem, wallet } },
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _cancel, _set } },
        };
        View.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Close());
        // However it goes away, nothing typed stays.
        View.DetachedFromVisualTree += (_, _) => Wipe();
        _present.Loaded += (_, _) => _present.Focus();
        Show();
    }

    public DialogCard View { get; }

    PasswordField Field(string name, Func<string> label)
    {
        var field = new PasswordField { Name = name };
        field.Bind(PasswordField.PlaceholderProperty, L.Observe(label));
        AutomationProperties.SetName(field, label());
        field.Edited += (_, _) => Show();
        field.CapsLockChanged += (_, _) => Show();
        return field;
    }

    void Show()
    {
        _present.IsEnabled = _next.IsEnabled = _again.IsEnabled = _cancel.IsEnabled = !_busy;
        _set.IsEnabled = !_busy && _present.Length > 0 && _next.Length > 0 && _again.Length > 0;
        // Something is typed again: what was wrong is no more, but Caps Lock may be on.
        var caps = new[] { _present, _next, _again }.Any(f => f is { IsFocused: true, CapsLock: true, Length: > 0 });
        Say(caps ? Strings.UsersPasswordCapsLock : null);
    }

    void Say(string? problem)
    {
        _problem.Text = problem;
        _problem.IsVisible = problem is not null;
    }

    void Wrong(PasswordField field, string problem)
    {
        field.Invalid = true;
        field.Focus();
        Say(problem);
    }

    async void Change()
    {
        if (!_set.IsEnabled)
            return;
        if (!_next.Matches(_again))
        {
            _again.Clear();
            Wrong(_again, Strings.UsersPasswordDiffer);
            return;
        }
        byte[] present = _present.Read(), next = _next.Read();
        _busy = true;
        Show();
        PasswordOutcome outcome;
        try
        {
            outcome = await _context.ChangePassword(present, next);
        }
        catch (Exception e)
        {
            outcome = new(PasswordResult.Failed, e.Message);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(present);
            CryptographicOperations.ZeroMemory(next);
        }
        _busy = false;
        Log.Write($"page users: password: {outcome.Result}");
        Show();
        switch (outcome.Result)
        {
            case PasswordResult.Done:
                Wipe();
                await DoneAsync();
                break;
            case PasswordResult.WrongPassword:
                _present.Clear();
                Wrong(_present, Strings.UsersPasswordWrong);
                break;
            case PasswordResult.Refused:
                _next.Clear();
                _again.Clear();
                Wrong(_next, outcome.Reason is { } why ? Strings.UsersPasswordRefusedWhy(why) : Strings.UsersPasswordRefused);
                break;
            default:
                Say(outcome.Reason is { } reason ? Strings.UsersPasswordFailedWhy(reason) : Strings.UsersPasswordFailed);
                break;
        }
    }

    async Task DoneAsync()
    {
        var wallet = _context.Wallet is { } w && await w.IsRunningAsync() ? w : null;
        var close = new Button { Name = "ClosePassword", Classes = { "primary" } };
        close.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersPasswordClose));
        close.Click += (_, _) => Close();
        var text = Ui.Text(() => Strings.UsersPasswordDone);
        text.Name = "PasswordDone";
        var said = new StackPanel { Spacing = 10, Children = { text } };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (wallet is not null)
        {
            said.Children.Add(Ui.Text(() => Strings.UsersPasswordWallet, "muted"));
            var open = new Button { Name = "WalletPassword" };
            open.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersPasswordWalletOpen));
            open.Click += async (_, _) =>
            {
                open.IsEnabled = false;
                if (!await wallet.OpenDialogAsync())
                    said.Children.Add(Ui.Text(() => Strings.UsersPasswordWalletFailed, "muted"));
                open.IsEnabled = true;
            };
            actions.Children.Add(open);
        }
        actions.Children.Add(close);
        View.Content = said;
        View.Actions = actions;
        close.Focus();
    }

    void Wipe()
    {
        _present.Clear();
        _next.Clear();
        _again.Clear();
    }

    void Close()
    {
        // While passwd works, it cannot be called back.
        if (_busy)
            return;
        Wipe();
        _close();
    }
}

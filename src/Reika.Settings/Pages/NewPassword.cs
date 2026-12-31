// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Automation;
using Avalonia.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>A new password for another user, typed twice.</summary>
sealed class NewPassword : StackPanel
{
    readonly PasswordField _next, _again;

    public NewPassword()
    {
        Spacing = 10;
        _next = Field("NewPassword", () => Strings.UsersPasswordNew);
        _again = Field("NewPasswordAgain", () => Strings.UsersPasswordAgain);
        _next.Submitted += (_, _) => _again.Focus();
        _again.Submitted += (_, _) => Submitted?.Invoke(this, EventArgs.Empty);
        Children.AddRange([_next, _again]);
        // However it goes away, nothing typed stays.
        DetachedFromVisualTree += (_, _) => Clear();
    }

    /// <summary>Where typing begins.</summary>
    public Control First => _next;

    /// <summary>Something is typed in both.</summary>
    public bool IsFilled => _next.Length > 0 && _again.Length > 0;

    public bool CapsLock => new[] { _next, _again }.Any(f => f is { IsFocused: true, CapsLock: true, Length: > 0 });

    /// <summary>Something was typed or removed, or Caps Lock changed.</summary>
    public event EventHandler? Edited;

    /// <summary>Enter in the second field.</summary>
    public event EventHandler? Submitted;

    PasswordField Field(string name, Func<string> label)
    {
        var field = new PasswordField { Name = name };
        field.Bind(PasswordField.PlaceholderProperty, L.Observe(label));
        AutomationProperties.SetName(field, label());
        field.Edited += (_, _) => Edited?.Invoke(this, EventArgs.Empty);
        field.CapsLockChanged += (_, _) => Edited?.Invoke(this, EventArgs.Empty);
        return field;
    }

    /// <summary>What is typed, for the caller to wipe; null when it is not the same twice, and the second is to be typed again.</summary>
    public byte[]? Read()
    {
        if (_next.Matches(_again))
            return _next.Read();
        _again.Clear();
        _again.Invalid = true;
        _again.Focus();
        return null;
    }

    public void Clear()
    {
        _next.Clear();
        _again.Clear();
    }
}

// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Reika.Settings;

/// <summary>
/// A password field, as the lock screen's (a copy of reika-shell's): what
/// is typed stays in a pinned buffer of its own, never in a string or a
/// TextBox's undo history, and is wiped when it is cleared. It shows one dot
/// per character. Enter submits; Ctrl+U and Ctrl+Backspace clear. A key
/// pressed with Ctrl, Alt, or Meta types nothing. The field also guesses
/// Caps Lock from the letters typed (the toolkit does not tell its state).
/// </summary>
sealed class PasswordField : Control
{
    /// <summary>The most characters kept.</summary>
    public const int Capacity = 512;

    readonly char[] _buffer = GC.AllocateArray<char>(Capacity, pinned: true);
    int _length;
    bool _shift;
    bool _shortcut;
    bool? _capsLock;
    bool _invalid;

    public static readonly StyledProperty<string> PlaceholderProperty =
        AvaloniaProperty.Register<PasswordField, string>(nameof(Placeholder), "");

    static PasswordField()
    {
        FocusableProperty.OverrideDefaultValue<PasswordField>(true);
        AffectsRender<PasswordField>(PlaceholderProperty, IsFocusedProperty, IsEnabledProperty);
    }

    public PasswordField()
    {
        Height = 36;
        Cursor = new Cursor(StandardCursorType.Ibeam);
    }

    public string Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    /// <summary>How many characters are typed.</summary>
    public int Length => _length;

    /// <summary>The red edge of a wrong password, until something is typed.</summary>
    public bool Invalid
    {
        get => _invalid;
        set
        {
            _invalid = value;
            InvalidateVisual();
        }
    }

    /// <summary>Whether Caps Lock seems on; null until a letter told.</summary>
    public bool? CapsLock => _capsLock;

    /// <summary>Enter was pressed.</summary>
    public event EventHandler? Submitted;

    /// <summary>Something was typed or removed.</summary>
    public event EventHandler? Edited;

    /// <summary>The Caps Lock guess changed.</summary>
    public event EventHandler? CapsLockChanged;

    /// <summary>
    /// What is typed as UTF-8 in a pinned array, which the caller wipes
    /// (<see cref="CryptographicOperations.ZeroMemory"/>). The field keeps it.
    /// </summary>
    public byte[] Read()
    {
        var chars = Typed;
        var bytes = GC.AllocateArray<byte>(Encoding.UTF8.GetByteCount(chars), pinned: true);
        Encoding.UTF8.GetBytes(chars, bytes);
        return bytes;
    }

    /// <summary>Whether the same is typed in both.</summary>
    public bool Matches(PasswordField other) => Typed.SequenceEqual(other.Typed);

    ReadOnlySpan<char> Typed => new(_buffer, 0, _length);

    /// <summary>Wipes what is typed.</summary>
    public void Clear()
    {
        var had = _length > 0;
        Array.Clear(_buffer);
        _length = 0;
        if (had)
            Edited?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (!IsEnabled || e.Text is not { Length: > 0 } text)
            return;
        e.Handled = true;
        // The toolkit makes text of a key with Alt or Meta as well.
        if (_shortcut)
            return;
        var added = false;
        foreach (var c in text)
        {
            if (char.IsControl(c) || _length >= Capacity)
                continue;
            _buffer[_length++] = c;
            added = true;
            if (char.IsLetter(c) && char.ToUpperInvariant(c) != char.ToLowerInvariant(c))
                SetCapsLock(char.IsUpper(c) != _shift);
        }
        if (added)
            Changed();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        _shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        // AltGr is none of these, so its characters are typed.
        _shortcut = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0;
        if (e.Key == Key.CapsLock && _capsLock is { } caps)
            SetCapsLock(!caps);
        if (!IsEnabled)
        {
            base.OnKeyDown(e);
            return;
        }
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                Submitted?.Invoke(this, EventArgs.Empty);
                return;
            case Key.U when ctrl:
            case Key.Back when ctrl:
                e.Handled = true;
                Clear();
                return;
            case Key.Back:
                e.Handled = true;
                if (_length > 0)
                {
                    var remove = _length > 1 && char.IsLowSurrogate(_buffer[_length - 1]) && char.IsHighSurrogate(_buffer[_length - 2]) ? 2 : 1;
                    _length -= remove;
                    _buffer.AsSpan(_length, remove).Clear();
                    Changed();
                }
                return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        base.OnKeyUp(e);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        e.Handled = true;
    }

    void Changed()
    {
        _invalid = false;
        Edited?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    void SetCapsLock(bool on)
    {
        if (_capsLock == on)
            return;
        _capsLock = on;
        CapsLockChanged?.Invoke(this, EventArgs.Empty);
    }

    T? Find<T>(string key) => this.TryFindResource(key, out var value) && value is T t ? t : default;

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        var focused = IsFocused && IsEnabled;
        var edge = Find<IBrush>(_invalid ? "Reika.Brush.Danger" : focused ? "Reika.Brush.Cyan" : "Reika.Brush.LineStrong");
        if (focused && !_invalid && Find<BoxShadows>("Reika.Shadow.FieldGlow") is { } glow)
            context.DrawRectangle(Find<IBrush>("Reika.Brush.Surface300"), null, new RoundedRect(bounds), glow);
        else
            context.FillRectangle(Find<IBrush>("Reika.Brush.Surface300") ?? Brushes.Black, bounds);
        if (edge is not null)
            context.DrawRectangle(null, new Pen(edge, 1), bounds.Deflate(0.5));

        double end = 12;
        if (_length == 0)
        {
            var family = Find<FontFamily>("Reika.Font.Ui") ?? FontFamily.Default;
            var muted = Find<IBrush>("Reika.Brush.InkMuted") ?? Brushes.Gray;
            var formatted = new FormattedText(Placeholder, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(family), 13, muted)
            { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, MaxTextWidth = Math.Max(1, bounds.Width - 24) };
            context.DrawText(formatted, new Point(12, (bounds.Height - formatted.Height) / 2));
        }
        else
        {
            // A square dot per character, 12 px apart, as many as fit.
            var ink = Find<IBrush>("Reika.Brush.Ink") ?? Brushes.White;
            var dots = Math.Min(CountText(), Math.Max(0, (int)((bounds.Width - 24) / 12)));
            var top = Math.Round(bounds.Height / 2 - 3);
            for (var i = 0; i < dots; i++)
                context.FillRectangle(ink, new Rect(14 + i * 12, top, 6, 6));
            end = 14 + dots * 12;
        }
        if (focused)
        {
            var x = _length == 0 ? 12 : end - 2;
            context.FillRectangle(Find<IBrush>("Reika.Brush.Cyan") ?? Brushes.Cyan, new Rect(Math.Round(x), Math.Round(bounds.Height / 2 - 9), 1, 18));
        }
    }

    /// <summary>The characters typed, a surrogate pair counted once.</summary>
    int CountText()
    {
        var count = 0;
        for (var i = 0; i < _length; i++)
        {
            if (!char.IsLowSurrogate(_buffer[i]))
                count++;
        }
        return count;
    }
}

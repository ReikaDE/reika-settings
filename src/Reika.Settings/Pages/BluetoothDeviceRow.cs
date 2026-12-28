// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Bluetooth;
using Reika.UI;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>Pairing or connecting a device did not work.</summary>
/// <param name="Result">How it ended.</param>
/// <param name="Pairing">While pairing, not while connecting a paired one.</param>
readonly record struct BluetoothTrouble(BluetoothResult Result, bool Pairing);

/// <summary>What the user does in a row.</summary>
enum BluetoothAction
{
    Pair,
    Connect,
    Disconnect,
    Forget,
    /// <summary>Yes, to a pairing's question.</summary>
    Accept,
    /// <summary>No to a question, or giving up what is being done.</summary>
    Cancel,
    /// <summary>Takes note of what did not work.</summary>
    Dismiss,
}

/// <summary>
/// A device on the Bluetooth page (the design's <c>rk-slist-row</c>): what
/// it is, its name, state, and battery, and buttons for what can be done with
/// it. Below, what a pairing asks, or what did not work.
/// </summary>
sealed class BluetoothDeviceRow : ChamferBorder
{
    /// <summary>Below this many percent, a battery is low.</summary>
    const int Low = 20;

    readonly Icon _kind = new() { Size = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _name = new TextBlock { Name = "DeviceName", FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.AsData();
    readonly TextBlock _state = new() { Name = "DeviceState", FontSize = 12, TextWrapping = TextWrapping.Wrap };
    readonly Icon _battery = new() { Glyph = "battery", Size = 14, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _level = new() { Name = "Battery", FontSize = 12, Classes = { "mono" }, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _charge;
    readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _below = new() { Name = "Below", Spacing = 8, Margin = new Thickness(44, 8, 0, 4) };
    // What the buttons and the lower part were made for; they are made anew when that changes.
    (BluetoothDevice, PairingRequest?, BluetoothTrouble?, string)? _made;

    public BluetoothDeviceRow()
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _name, _state } };
        Grid.SetColumn(text, 1);
        _charge = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _battery, _level } };
        Grid.SetColumn(_charge, 2);
        Grid.SetColumn(_buttons, 3);
        Chamfer = 0;
        AccentThickness = 2;
        this.Res(AccentBrushProperty, "Reika.Brush.Cyan");
        var kind = new Border { Width = 32, Height = 32, Child = _kind }.Res(Border.BackgroundProperty, "Reika.Brush.Surface300");
        var content = new StackPanel
        {
            Margin = new Thickness(8),
            Children =
            {
                new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 12, Children = { kind, text, _charge, _buttons } },
                _below,
            },
        };
        Child = new Panel
        {
            Children = { content, new PixelLine { VerticalAlignment = VerticalAlignment.Bottom }.Res(PixelLine.BrushProperty, "Reika.Brush.Line") },
        };
    }

    /// <summary>It asks or says something, or something is being done with it.</summary>
    public bool Speaks { get; private set; }

    /// <summary>The user wants something done.</summary>
    public event EventHandler<BluetoothAction>? Asked;

    /// <summary>Puts the keyboard on its first button.</summary>
    public void FocusFirst(NavigationMethod how = NavigationMethod.Tab) => (Buttons(_buttons) ?? Buttons(_below))?.Focus(how);

    static Button? Buttons(StackPanel part) => part.Children.OfType<Button>().FirstOrDefault()
        ?? part.Children.OfType<WrapPanel>().SelectMany(w => w.Children.OfType<Button>()).FirstOrDefault();

    /// <returns>Whether it asks or says something new, and should be in view.</returns>
    public bool Set(BluetoothDevice device, PairingRequest? request, BluetoothTrouble? trouble)
    {
        _kind.Glyph = GlyphOf(device.Kind);
        _kind.Res(Icon.ForegroundProperty, device.Connected ? "Reika.Brush.Cyan" : "Reika.Brush.InkMuted");
        _name.Text = device.Name;
        // What failed is not shown over a new try.
        if (device.Work != BluetoothWork.None)
            trouble = null;
        _state.Text = Words(device, trouble);
        _state.Res(TextBlock.ForegroundProperty, trouble is not null ? "Reika.Brush.Danger"
            : device is { Connected: true, Work: BluetoothWork.None } ? "Reika.Brush.Phosphor" : "Reika.Brush.InkMuted");
        _charge.IsVisible = device is { Connected: true, Battery: not null };
        if (device.Battery is { } percent)
        {
            var color = percent < Low ? "Reika.Brush.Amber" : "Reika.Brush.InkMuted";
            _level.Text = percent < Low ? Strings.BluetoothBatteryLow(percent) : Strings.BluetoothBattery(percent);
            _level.Res(TextBlock.ForegroundProperty, color);
            _battery.Res(Icon.ForegroundProperty, color);
        }

        // Digits typed and the battery do not change it.
        var made = (device with { Battery = null }, request is null ? null : request with { Typed = 0 }, trouble, L.Language);
        if (_made == made)
            return false;
        var spoke = _made is { } last ? (last.Item2, last.Item3) : default;
        _made = made;
        // The button that had the keyboard goes: the row keeps it.
        var focused = IsKeyboardFocusWithin;
        _buttons.Children.Clear();
        _below.Children.Clear();
        Speaks = request is not null || trouble is not null || device.Work != BluetoothWork.None;
        if (request is not null)
            Question(request);
        else if (trouble is { } what)
            Trouble(device, what);
        else
            Actions(device);
        _below.IsVisible = _below.Children.Count > 0;
        AccentSide = _below.IsVisible ? AccentSide.Left : AccentSide.None;
        if (focused)
            FocusFirst();
        return (request is not null || trouble is not null) && spoke != (made.Item2, trouble);
    }

    static string GlyphOf(BluetoothDeviceKind kind) => kind switch
    {
        BluetoothDeviceKind.Mouse => "mouse",
        BluetoothDeviceKind.Keyboard => "keyboard",
        BluetoothDeviceKind.Headphones => "headphones",
        BluetoothDeviceKind.Speaker => "speaker",
        BluetoothDeviceKind.Phone => "phone",
        BluetoothDeviceKind.Computer => "display",
        BluetoothDeviceKind.Gamepad => "gamepad",
        _ => "bluetooth",
    };

    static string Words(BluetoothDevice device, BluetoothTrouble? trouble) => device.Work switch
    {
        BluetoothWork.Pairing => Strings.BluetoothPairing,
        BluetoothWork.Connecting => Strings.BluetoothConnecting,
        BluetoothWork.Disconnecting => Strings.BluetoothDisconnecting,
        _ when trouble is { } what => what.Pairing ? Strings.BluetoothPairFailed : Strings.BluetoothConnectFailed,
        _ when device.Connected => Strings.BluetoothConnected,
        _ when device.Paired => Strings.BluetoothNotConnected,
        _ => device.Kind switch
        {
            BluetoothDeviceKind.Mouse => Strings.BluetoothKindMouse,
            BluetoothDeviceKind.Keyboard => Strings.BluetoothKindKeyboard,
            BluetoothDeviceKind.Headphones => Strings.BluetoothKindHeadphones,
            BluetoothDeviceKind.Speaker => Strings.BluetoothKindSpeaker,
            BluetoothDeviceKind.Phone => Strings.BluetoothKindPhone,
            BluetoothDeviceKind.Computer => Strings.BluetoothKindComputer,
            BluetoothDeviceKind.Gamepad => Strings.BluetoothKindGamepad,
            BluetoothDeviceKind.Tablet => Strings.BluetoothKindTablet,
            _ => Strings.BluetoothKindOther,
        },
    };

    void Actions(BluetoothDevice device)
    {
        switch (device)
        {
            case { Work: BluetoothWork.Pairing or BluetoothWork.Connecting }:
                Add(Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Cancel);
                break;
            case { Work: BluetoothWork.Disconnecting }:
                break;
            case { Paired: false }:
                Add(Strings.BluetoothPair, "Pair", "secondary", BluetoothAction.Pair);
                break;
            default:
                if (device.Connected)
                    Add(Strings.BluetoothDisconnect, "Disconnect", "secondary", BluetoothAction.Disconnect);
                else
                    Add(Strings.BluetoothConnect, "Connect", "secondary", BluetoothAction.Connect);
                Add(Strings.BluetoothForget, "Forget", "ghost", BluetoothAction.Forget);
                break;
        }

        void Add(string text, string name, string style, BluetoothAction action)
        {
            var button = Button(text, name, style, action);
            // The same words are in every row.
            AutomationProperties.SetName(button, Strings.BluetoothAction(text, device.Name));
            _buttons.Children.Add(button);
        }
    }

    Button Button(string text, string name, string style, BluetoothAction action)
    {
        var button = new Button { Name = name, Content = text, Classes = { "small", style } };
        button.Click += (_, _) => Asked?.Invoke(this, action);
        return button;
    }

    // ---- The lower part ----

    void Say(string text, string? color = null)
    {
        var line = new TextBlock { Name = "Says", Text = text, TextWrapping = TextWrapping.Wrap };
        if (color is not null)
            line.Res(TextBlock.ForegroundProperty, color);
        // Read out as it appears.
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        _below.Children.Add(line);
    }

    void Answers(params (string Text, string Name, string Class, BluetoothAction Action)[] buttons)
    {
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        foreach (var (text, name, style, action) in buttons)
            row.Children.Add(Button(text, name, style, action));
        _below.Children.Add(row);
    }

    void Code(string code)
    {
        var digits = new TextBlock
        {
            Name = "Code",
            // In two halves, as devices show it.
            Text = code.Length == 6 ? code[..3] + " " + code[3..] : code,
            Classes = { "mono" },
            FontSize = 26,
            LineHeight = 32,
            FontWeight = FontWeight.Medium,
            LetterSpacing = 3,
        }.AsData();
        // One by one for screen readers, not as a number.
        AutomationProperties.SetName(digits, Strings.BluetoothCode(string.Join(' ', code.AsEnumerable())));
        var box = new ChamferBorder
        {
            Padding = new Thickness(12, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            AccentSide = AccentSide.Top,
            AccentThickness = 2,
            Child = digits,
        };
        box.Res(AccentBrushProperty, "Reika.Brush.Cyan");
        box.Res(BackgroundProperty, "Reika.Brush.Surface200");
        _below.Children.Add(box);
    }

    void Question(PairingRequest request)
    {
        switch (request.Step)
        {
            case PairingStep.CompareCode:
                Say(request.Incoming ? Strings.BluetoothAskedCompare(request.Name) : Strings.BluetoothCompare(request.Name));
                Code(request.Code);
                Answers((Strings.BluetoothCodesMatch, "Accept", "primary", BluetoothAction.Accept), (Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Cancel));
                break;
            case PairingStep.TypeCode:
                Say(Strings.BluetoothType(request.Name));
                Code(request.Code);
                Say(request.Kind == BluetoothDeviceKind.Keyboard ? Strings.BluetoothWaitingKeyboard : Strings.BluetoothWaitingDevice, "Reika.Brush.InkMuted");
                Answers((Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Cancel));
                break;
            case PairingStep.Allow:
                Say(Strings.BluetoothAsked(request.Name));
                Answers((Strings.BluetoothAllow, "Accept", "primary", BluetoothAction.Accept), (Strings.BluetoothRefuse, "Cancel", "ghost", BluetoothAction.Cancel));
                break;
        }
    }

    void Trouble(BluetoothDevice device, BluetoothTrouble trouble)
    {
        Say((trouble.Pairing, trouble.Result) switch
        {
            (true, BluetoothResult.Refused) => Strings.BluetoothPairRefused(device.Name),
            (true, BluetoothResult.NotSupported) => Strings.BluetoothPairPin(device.Name),
            (true, _) => Strings.BluetoothPairTryAgain(device.Name),
            (false, BluetoothResult.Forgotten) => Strings.BluetoothConnectForgotten(device.Name),
            (false, BluetoothResult.NotSupported) => Strings.BluetoothConnectNothing(device.Name),
            (false, _) => Strings.BluetoothConnectTryAgain(device.Name),
        }, "Reika.Brush.Danger");
        var dismiss = (Strings.BluetoothCancel, "Cancel", "ghost", BluetoothAction.Dismiss);
        switch (trouble)
        {
            case { Pairing: false, Result: BluetoothResult.Forgotten }:
                Answers((Strings.BluetoothForget, "Forget", "primary", BluetoothAction.Forget), dismiss);
                break;
            case { Result: BluetoothResult.NotSupported }:
                Answers((Strings.BluetoothClose, "Cancel", "ghost", BluetoothAction.Dismiss));
                break;
            default:
                Answers((Strings.BluetoothTryAgain, "TryAgain", "primary", trouble.Pairing ? BluetoothAction.Pair : BluetoothAction.Connect), dismiss);
                break;
        }
    }
}

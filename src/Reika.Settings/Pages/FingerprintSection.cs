// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Reika.Services.Fingerprints;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Your fingers that the fingerprint reader knows, on the Users page: adding
/// one and deleting one. Hidden on a computer without a reader. fprintd
/// announces no changes, so it is asked each time the page is opened. Which
/// finger it is, is never logged.
/// </summary>
sealed class FingerprintSection
{
    readonly SettingsContext _context;
    readonly FingerprintService _service;
    readonly StackPanel _list = new() { Name = "Fingers", Width = 380, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock _none = Ui.Text(() => Strings.UsersFingersNone, "muted");
    readonly TextBlock _problem = new() { Name = "FingerProblem", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    readonly Button _add = new() { Name = "AddFinger", HorizontalAlignment = HorizontalAlignment.Left };
    readonly CancellationTokenSource _closing = new();
    Task<bool>? _started;
    Func<string>? _said;
    // What the rows were made for.
    (FingerprintState State, string Language, bool Busy)? _made;
    bool _busy;
    bool _focusAdd;

    public FingerprintSection(SettingsContext context)
    {
        _context = context;
        _service = context.Fingerprints();
        _service.Changed += (_, _) => Refresh();
        _service.Diagnostic += (_, what) => Log.Write($"page users: {what}");
        _none.Name = "NoFingers";
        _none.Margin = new Thickness(0, 6, 0, 0);
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        _add.Bind(ContentControl.ContentProperty, L.Observe(() => Strings.UsersFingersAdd));
        _add.Click += (_, _) => Add();
        Field = Ui.Field(() => Strings.UsersFingers, new StackPanel { Spacing = 10, Children = { _none, _list, _problem, _add } });
        View = Ui.Section(() => Strings.UsersFingerprints, Field);
        View.Name = "Fingerprints";
        View.IsVisible = false;
    }

    public Control View { get; }

    /// <summary>What search finds.</summary>
    public Control Field { get; }

    /// <summary>There is a reader, for the first time.</summary>
    public event EventHandler? Found;

    /// <summary>Asks the reader again.</summary>
    public async void Read()
    {
        if (_started is null)
        {
            _started = _service.StartAsync();
            await _started;
            Log.Write($"page users: {(_service.State.HasReader ? "a fingerprint reader" : "no fingerprint reader")}");
        }
        else if (await _started && !_busy)
            await _service.ReadAsync();
    }

    public void Refresh()
    {
        if (_closing.IsCancellationRequested)
            return;
        var state = _service.State;
        if (state.HasReader && !View.IsVisible)
        {
            Found?.Invoke(this, EventArgs.Empty);
            Found = null;
        }
        View.IsVisible = state.HasReader;
        _problem.Text = _said?.Invoke();
        _problem.IsVisible = _said is not null;
        _none.IsVisible = state.Fingers.Count == 0;
        _list.IsVisible = !_none.IsVisible;
        _add.IsVisible = state.Fingers.Count < FingerNames.All.Count;
        _add.IsEnabled = !_busy;
        var now = (state, L.Language, _busy);
        if (_made != now)
        {
            _made = now;
            _list.Children.Clear();
            foreach (var finger in state.Fingers)
                _list.Children.Add(Row(finger));
        }
        if (_focusAdd && !_busy)
        {
            _focusAdd = false;
            Dispatcher.UIThread.Post(() =>
            {
                // Not away from where the user went meanwhile.
                if (TopLevel.GetTopLevel(_add) is { FocusManager: { } focus } top
                    && (focus.GetFocusedElement() is var element && (element is null || element == top || element is Control { IsEffectivelyVisible: false } or Control { IsEffectivelyEnabled: false })))
                    _add.Focus();
            }, DispatcherPriority.Loaded);
        }
    }

    Panel Row(Finger finger)
    {
        var name = FingerNames.Of(finger);
        var delete = new Button { Name = "DeleteFinger", Classes = { "ghost" }, Content = Strings.UsersFingersDelete, IsEnabled = !_busy };
        AutomationProperties.SetName(delete, Strings.UsersFingersDeleteName(name));
        delete.Click += (_, _) => Delete(finger, delete);
        var row = new DockPanel
        {
            Margin = new Thickness(0, 4),
            Children =
            {
                new Icon { Glyph = "fingerprint", Size = 18, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }.Docked(Dock.Left),
                delete.Docked(Dock.Right),
                new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        return new Panel { Children = { row, new PixelLine { VerticalAlignment = VerticalAlignment.Bottom }.Res(PixelLine.BrushProperty, "Reika.Brush.Line") } };
    }

    void Add()
    {
        if (_context.ShowDialog is not { } show || _busy)
            return;
        _said = null;
        Refresh();
        var dialog = new FingerDialog(_service.State, () => _service.State.Fingers, EnrollAsync, () =>
        {
            show(null);
            _focusAdd = true;
            Refresh();
        });
        show(dialog.View);
    }

    async Task<FingerprintResult> EnrollAsync(Finger finger, Action<EnrollProgress> progress, CancellationToken cancel)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancel, _closing.Token);
        return await UseAsync("add a finger", () => _service.EnrollAsync(finger, progress, either.Token));
    }

    async Task<FingerprintResult> UseAsync(string what, Func<Task<FingerprintResult>> use)
    {
        _busy = true;
        Refresh();
        var result = await use();
        _busy = false;
        Log.Write($"page users: {what}: {result}");
        Refresh();
        return result;
    }

    void Delete(Finger finger, Button from)
    {
        if (_context.ShowDialog is not { } show || _busy)
            return;
        var delete = new Button { Name = "Confirm", Classes = { "primary" }, Content = Strings.UsersFingersDelete };
        var keep = new Button { Name = "Keep", Content = Strings.UsersFingerCancel };
        var card = new DialogCard
        {
            Name = "DeleteFingerDialog",
            Tone = DialogTone.Attention,
            Header = Strings.UsersFingersDeleteTitle,
            Content = new StackPanel
            {
                Spacing = 8,
                MaxWidth = 380,
                Children =
                {
                    new TextBlock { Text = FingerNames.Of(finger), FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = Strings.UsersFingersDeleteText, TextWrapping = TextWrapping.Wrap },
                },
            },
            Actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { keep, delete } },
        };
        void Close()
        {
            show(null);
            from.Focus();
        }
        card.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Close());
        keep.Click += (_, _) => Close();
        delete.Click += async (_, _) =>
        {
            show(null);
            _said = null;
            _focusAdd = true;
            var result = await UseAsync("delete a finger", () => _service.DeleteAsync(finger));
            _said = result switch
            {
                FingerprintResult.Done or FingerprintResult.Canceled => null,
                FingerprintResult.NotAllowed => () => Strings.UsersFingersDeleteNotAllowed,
                FingerprintResult.InUse => () => Strings.UsersFingerInUse,
                _ => () => Strings.UsersFingersDeleteFailed,
            };
            Refresh();
        };
        // The answer that changes nothing.
        keep.Loaded += (_, _) => keep.Focus();
        show(card);
    }

    /// <summary>The window closes: a finger that is being added is not kept.</summary>
    public void Close()
    {
        _closing.Cancel();
        _ = _service.DisposeAsync();
    }
}

/// <summary>The fingers' names in the current language.</summary>
static class FingerNames
{
    public static IReadOnlyList<Finger> All { get; } = Enum.GetValues<Finger>();

    public static string Of(Finger finger) => finger switch
    {
        Finger.LeftThumb => Strings.UsersFingerLeftThumb,
        Finger.LeftIndex => Strings.UsersFingerLeftIndex,
        Finger.LeftMiddle => Strings.UsersFingerLeftMiddle,
        Finger.LeftRing => Strings.UsersFingerLeftRing,
        Finger.LeftLittle => Strings.UsersFingerLeftLittle,
        Finger.RightThumb => Strings.UsersFingerRightThumb,
        Finger.RightIndex => Strings.UsersFingerRightIndex,
        Finger.RightMiddle => Strings.UsersFingerRightMiddle,
        Finger.RightRing => Strings.UsersFingerRightRing,
        _ => Strings.UsersFingerRightLittle,
    };
}

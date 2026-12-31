// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Fingerprints;
using Reika.UI.Controls;

namespace Reika.Settings.Pages;

/// <summary>
/// Adds a finger: which one, then one touch of the reader after the other,
/// until the reader knows it. Closing it earlier keeps nothing.
/// </summary>
sealed class FingerDialog
{
    /// <summary>With more touches than this, their number alone is shown.</summary>
    const int MostSteps = 30;

    readonly ComboBox _finger = new() { Name = "Finger", HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly TextBlock _problem = new() { Name = "AddFingerProblem", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    readonly Icon _icon = new() { Glyph = "fingerprint", Size = 72, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 4) };
    readonly TextBlock _name = new() { Name = "FingerName", FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    // Two lines high, so that nothing moves from one touch to the next.
    readonly TextBlock _step = new() { Name = "FingerStep", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MinHeight = 40 };
    readonly Grid _bar = new() { Name = "FingerBar", Height = 4, ColumnSpacing = 3 };
    readonly TextBlock _count = new() { Name = "FingerCount", Classes = { "mono", "muted" }, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Func<IReadOnlyList<Finger>> _known;
    readonly Func<Finger, Action<EnrollProgress>, CancellationToken, Task<FingerprintResult>> _enroll;
    readonly Action _close;
    readonly bool _swipe;
    CancellationTokenSource? _adding;
    bool _closed;

    /// <param name="reader">The reader.</param>
    /// <param name="known">The fingers it knows at the moment; one at least is not among them.</param>
    /// <param name="enroll">Has the reader learn a finger.</param>
    /// <param name="close">Closes the dialog; called once.</param>
    public FingerDialog(FingerprintState reader, Func<IReadOnlyList<Finger>> known, Func<Finger, Action<EnrollProgress>, CancellationToken, Task<FingerprintResult>> enroll, Action close)
    {
        _swipe = reader.Swipe;
        _known = known;
        _enroll = enroll;
        _close = close;
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Amber");
        _icon.Res(Icon.ForegroundProperty, "Reika.Brush.Cyan");
        AutomationProperties.SetName(_finger, Strings.UsersFingerWhich);
        AutomationProperties.SetLiveSetting(_step, AutomationLiveSetting.Polite);
        View = new DialogCard { Name = "FingerDialog", Icon = "fingerprint", Header = Strings.UsersFingerTitle };
        View.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Close());
        Choose(null);
    }

    public DialogCard View { get; }

    static Button Answer(string name, string text, Action act, bool primary = false)
    {
        var button = new Button { Name = name, Content = text };
        button.Classes.Set("primary", primary);
        button.Click += (_, _) => act();
        return button;
    }

    void Show(Control focus, Control[] content, params Button[] answers)
    {
        // A control has one place at a time.
        (View.Content as Panel)?.Children.Clear();
        var body = new StackPanel { Spacing = 10, Width = 340 };
        body.Children.AddRange(content);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.AddRange(answers);
        View.Content = body;
        View.Actions = actions;
        if (focus.IsLoaded)
            focus.Focus();
        else
            focus.Loaded += Once;

        void Once(object? sender, EventArgs e)
        {
            focus.Loaded -= Once;
            focus.Focus();
        }
    }

    /// <summary>Which finger; and what went wrong with the last one.</summary>
    void Choose(string? problem, Finger? again = null)
    {
        var free = FingerNames.All.Except(_known()).ToList();
        // The index fingers are the usual ones.
        var first = again is { } a && free.Contains(a) ? a : new[] { Finger.RightIndex, Finger.LeftIndex }.Concat(free).First(free.Contains);
        Ui.Choices(_finger, [.. free.Select(f => new ComboBoxItem { Content = FingerNames.Of(f), Tag = f })], first);
        _problem.Text = problem;
        _problem.IsVisible = problem is not null;
        var hint = Ui.Text(() => _swipe ? Strings.UsersFingerHintSwipe : Strings.UsersFingerHint, "hint");
        hint.FontSize = 12;
        Show(_finger, [Ui.Text(() => Strings.UsersFingerWhich), _finger, _problem, hint],
            Answer("CancelFinger", Strings.UsersFingerCancel, Close),
            Answer("StartFinger", Strings.UsersFingerStart, Start, primary: true));
    }

    async void Start()
    {
        if (_adding is not null || (_finger.SelectedItem as ComboBoxItem)?.Tag is not Finger finger)
            return;
        using var adding = _adding = new CancellationTokenSource();
        _name.Text = FingerNames.Of(finger);
        _step.Text = Strings.UsersFingerWaiting;
        Bar(0, 0);
        var cancel = Answer("CancelFinger", Strings.UsersFingerCancel, Close);
        Show(cancel, [_icon, _name, _step, _bar, _count], cancel);
        FingerprintResult result;
        try
        {
            result = await _enroll(finger, Tell, adding.Token);
        }
        finally
        {
            _adding = null;
        }
        if (_closed)
            return;
        if (result == FingerprintResult.Done)
            Done(finger);
        else if (result == FingerprintResult.NoReader)
        {
            _problem.Text = Strings.UsersFingerNoReader;
            _problem.IsVisible = true;
            var close = Answer("CloseFinger", Strings.UsersFingerClose, Close, primary: true);
            Show(close, [_problem], close);
        }
        else
            Choose(result switch
            {
                FingerprintResult.NotAllowed => Strings.UsersFingerNotAllowed,
                FingerprintResult.InUse => Strings.UsersFingerInUse,
                FingerprintResult.Duplicate => Strings.UsersFingerDuplicate,
                FingerprintResult.Full => Strings.UsersFingerFull,
                _ => Strings.UsersFingerFailed,
            }, finger);
    }

    void Tell(EnrollProgress progress)
    {
        if (_closed || _adding is null)
            return;
        _step.Text = (progress.Step, _swipe) switch
        {
            (EnrollStep.Ready, false) => Strings.UsersFingerReady,
            (EnrollStep.Ready, true) => Strings.UsersFingerReadySwipe,
            (EnrollStep.Passed, false) => Strings.UsersFingerPassed,
            (EnrollStep.Passed, true) => Strings.UsersFingerPassedSwipe,
            (EnrollStep.TooShort, false) => Strings.UsersFingerTooShort,
            (EnrollStep.TooShort, true) => Strings.UsersFingerTooShortSwipe,
            (EnrollStep.NotCentered, _) => Strings.UsersFingerNotCentered,
            (EnrollStep.Lift, _) => Strings.UsersFingerLift,
            _ => Strings.UsersFingerAgain,
        };
        _step.Res(TextBlock.ForegroundProperty, progress.Step is EnrollStep.Ready or EnrollStep.Passed ? "Reika.Brush.Ink" : "Reika.Brush.Amber");
        Bar(progress.Passed, progress.Needed);
    }

    /// <summary>One piece for each touch it takes; a reader may take more than it said.</summary>
    void Bar(int passed, int needed)
    {
        _count.Text = needed > 0 ? Strings.UsersFingerCount(Math.Min(passed, needed), needed) : passed > 0 ? Strings.UsersFingerCountOnly(passed) : "";
        _bar.Opacity = needed is > 0 and <= MostSteps ? 1 : 0;
        _bar.ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", Math.Clamp(needed, 1, MostSteps))));
        _bar.Children.Clear();
        for (var i = 0; i < _bar.ColumnDefinitions.Count; i++)
        {
            var piece = new Border().Res(Border.BackgroundProperty, i < passed ? "Reika.Brush.Cyan" : "Reika.Brush.LineStrong");
            Grid.SetColumn(piece, i);
            _bar.Children.Add(piece);
        }
    }

    void Done(Finger finger)
    {
        var text = new TextBlock { Name = "FingerDone", Text = Strings.UsersFingerDone, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        var close = Answer("CloseFinger", Strings.UsersFingerClose, Close, primary: true);
        Button[] answers = _known().Count < FingerNames.All.Count ? [Answer("AnotherFinger", Strings.UsersFingerAnother, () => Choose(null)), close] : [close];
        Show(close, [_icon, _name, text], answers);
    }

    void Close()
    {
        if (_closed)
            return;
        _closed = true;
        _adding?.Cancel();
        _close();
    }
}

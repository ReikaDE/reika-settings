// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Layout;
using Reika.UI.Controls;

namespace Reika.Settings.Pages;

/// <summary>A dialog that shows one thing after another in the same card.</summary>
abstract class StepDialog
{
    readonly Action _close;

    /// <param name="name">The card's name.</param>
    /// <param name="glyph">Its icon.</param>
    /// <param name="header">Its title.</param>
    /// <param name="close">Takes the dialog away; called once.</param>
    protected StepDialog(string name, string glyph, string header, Action close)
    {
        _close = close;
        View = new DialogCard { Name = name, Icon = glyph, Header = header };
        View.AddHandler(DialogCard.CloseRequestedEvent, (_, _) => Close());
    }

    public DialogCard View { get; }

    /// <summary>The dialog is gone; what it waited for may still come.</summary>
    protected bool IsClosed { get; private set; }

    /// <summary>Whether it may be closed at the moment.</summary>
    protected virtual bool CanClose => true;

    protected static Button Answer(string name, string text, Action act, bool primary = false)
    {
        var button = new Button { Name = name, Content = text };
        button.Classes.Set("primary", primary);
        button.Click += (_, _) => act();
        return button;
    }

    protected void Show(Control focus, Control[] content, params Button[] answers)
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

    public void Close()
    {
        if (IsClosed || !CanClose)
            return;
        IsClosed = true;
        Closing();
        _close();
    }

    /// <summary>Cleans up, before the dialog goes.</summary>
    protected virtual void Closing()
    {
    }
}

// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings;

/// <summary>Small helpers for controls built in code, and the guide's page parts.</summary>
static class Ui
{
    /// <summary>The label column of a field (the guide's 168 px).</summary>
    public const double LabelWidth = 168;

    /// <summary>Binds a property to a theme resource, so it follows theme switches.</summary>
    public static T Res<T>(this T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    /// <summary>Sets where a control goes in a <see cref="DockPanel"/>.</summary>
    public static T Docked<T>(this T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    /// <summary>Text that follows the language.</summary>
    public static TextBlock Text(Func<string> text, params string[] classes)
    {
        var block = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        block.Classes.AddRange(classes);
        block.Bind(TextBlock.TextProperty, L.Observe(text));
        return block;
    }

    /// <summary>
    /// Shows these choices with the one tagged <paramref name="selected"/>
    /// chosen. The items are replaced only when their tags differ: a page
    /// refreshes from inside a box's own selection change, where replacing
    /// them breaks the box.
    /// </summary>
    public static void Choices(ComboBox box, IReadOnlyList<ComboBoxItem> items, object? selected)
    {
        var current = box.Items.OfType<ComboBoxItem>().Select(i => i.Tag);
        if (!current.SequenceEqual(items.Select(i => i.Tag)))
        {
            box.Items.Clear();
            foreach (var item in items)
                box.Items.Add(item);
        }
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => Equals(i.Tag, selected));
    }

    /// <summary>A section: a heading with a line under it, then its fields.</summary>
    public static StackPanel Section(Func<string> heading, params Control[] fields) => Section(Text(heading, "heading"), fields);

    /// <summary>A section whose heading the page sets (a display's name).</summary>
    public static StackPanel Section(TextBlock title, params Control[] fields)
    {
        var section = new StackPanel { Spacing = 14, Margin = new Thickness(0, 0, 0, 28) };
        section.Children.Add(new StackPanel
        {
            Spacing = 8,
            Children = { title, new PixelLine().Res(PixelLine.BrushProperty, "Reika.Brush.Line") },
        });
        section.Children.AddRange(fields);
        return section;
    }

    /// <summary>
    /// A field: its label in the left column (ink-muted), the control on the
    /// right, and a hint under the control, never under the label. A field
    /// reads as a sentence: "Turn off the screen · 5 minutes".
    /// </summary>
    public static Grid Field(Func<string> label, Control control, Func<string>? hint = null)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{LabelWidth},*") };
        var name = Text(label, "muted");
        name.VerticalAlignment = VerticalAlignment.Top;
        name.Margin = new Thickness(0, 6, 16, 0);
        grid.Children.Add(name);
        var right = new StackPanel { Spacing = 6 };
        control.HorizontalAlignment = control.HorizontalAlignment == HorizontalAlignment.Stretch ? HorizontalAlignment.Left : control.HorizontalAlignment;
        right.Children.Add(control);
        if (hint is not null)
        {
            var under = Text(hint, "hint");
            under.FontSize = 12;
            right.Children.Add(under);
        }
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        Avalonia.Automation.AutomationProperties.SetLabeledBy(control, name);
        return grid;
    }
}

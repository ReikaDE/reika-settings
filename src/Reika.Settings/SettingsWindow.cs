// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Reika.Settings.Pages;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings;

/// <summary>
/// The guide's <c>SettingsApp</c>: a searchable sidebar of pages in four
/// groups (only the groups that have pages), the page with its sections,
/// and a footer that says how the page's changes take effect. A file with
/// a mistake shows above the page, whose settings from that file are then
/// read-only. Logs <c>page ID</c> when a page opens and <c>search: N
/// results</c>, for tests.
/// </summary>
sealed class SettingsWindow : Window
{
    readonly SettingsContext _context;
    readonly IReadOnlyList<SettingsPage> _pages;
    readonly Dictionary<SettingsPage, Button> _rows = [];
    readonly Dictionary<SettingsPage, Control> _marks = [];
    readonly TextBox _search;
    readonly ContentControl _body = new();
    readonly ScrollViewer _scroll;
    readonly StackPanel _mistakes = new() { Spacing = 8 };
    readonly TextBlock _problem;
    readonly TextBlock _pageTitle;
    readonly Border _footer;
    readonly Panel _dialog;
    readonly Control _under;
    readonly List<Button> _results = [];
    SettingsPage _page;

    public SettingsWindow(SettingsContext context, IReadOnlyList<SettingsPage> pages, string? first)
    {
        _context = context;
        _pages = pages;
        _page = pages.FirstOrDefault(p => p.Id == first) ?? pages[0];
        Width = 900;
        Height = 640;
        MinWidth = 660;
        MinHeight = 468;

        _search = new TextBox { Name = "Search", Classes = { "search" }, Padding = new Thickness(10, 6), FontSize = 13 };
        _search.Bind(TextBox.PlaceholderTextProperty, L.Observe(() => Strings.SettingsSearch));
        _search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                ShowBody();
        };
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _results.Count > 0)
            {
                _results[0].Command?.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && !string.IsNullOrEmpty(_search.Text))
            {
                _search.Text = "";
                e.Handled = true;
            }
        };

        var sidebar = new StackPanel { Spacing = 2, Margin = new Thickness(10, 12) };
        sidebar.Children.Add(_search);
        foreach (var group in Enum.GetValues<PageGroup>())
        {
            var inGroup = pages.Where(p => p.Group == group).ToList();
            if (inGroup.Count == 0)
                continue;
            var label = Ui.Text(() => GroupName(group).ToUpper(L.Culture), "label");
            label.Margin = new Thickness(8, 16, 8, 6);
            sidebar.Children.Add(label);
            foreach (var page in inGroup)
            {
                var row = Row(page.Glyph, () => page.Title, null);
                row.Name = "Page-" + page.Id;
                row.Click += (_, _) => Open(page);
                _rows[page] = row;
                // The guide's 6 px amber square: changes only previewed.
                var mark = new Border { Name = "Previewing-" + page.Id, Width = 6, Height = 6, IsVisible = page.Previewing, VerticalAlignment = VerticalAlignment.Center };
                mark.Res(Border.BackgroundProperty, "Reika.Brush.Amber");
                ((DockPanel)row.Content!).Children.Insert(0, mark.Docked(Dock.Right));
                _marks[page] = mark;
                page.StateChanged += (_, _) =>
                {
                    mark.IsVisible = page.Previewing;
                    if (page == _page && string.IsNullOrEmpty(_search.Text))
                        ShowFooter();
                };
                sidebar.Children.Add(row);
            }
        }
        var side = new Border { Width = 200, Child = new ScrollViewer { Content = sidebar } }.Docked(Dock.Left);
        side.Res(Border.BackgroundProperty, "Reika.Brush.Surface100");

        _pageTitle = new TextBlock { Classes = { "title" }, Margin = new Thickness(0, 0, 0, 20) };
        _problem = new TextBlock { Name = "Problem", Classes = { "hint" }, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(0, 0, 0, 12) };
        _problem.Res(TextBlock.ForegroundProperty, "Reika.Brush.Danger");
        _scroll = new ScrollViewer
        {
            Content = new StackPanel { Margin = new Thickness(32, 24, 32, 32), Children = { _pageTitle, _mistakes, _problem, _body } },
        };

        _footer = new Border { Padding = new Thickness(32, 10) }.Docked(Dock.Bottom);
        _footer.Res(Border.BackgroundProperty, "Reika.Brush.Surface100");

        var main = new DockPanel { LastChildFill = true };
        main.Children.Add(_footer);
        main.Children.Add(new PixelLine().Res(PixelLine.BrushProperty, "Reika.Brush.Line").Docked(Dock.Bottom));
        main.Children.Add(_scroll);
        main.Res(Panel.BackgroundProperty, "Reika.Brush.Surface200");

        var root = new DockPanel();
        root.Children.Add(side);
        root.Children.Add(new PixelLine { Orientation = Orientation.Vertical }.Res(PixelLine.BrushProperty, "Reika.Brush.Line").Docked(Dock.Left));
        root.Children.Add(main);
        // A dialog covers the window: a scrim, and the card in the middle.
        _dialog = new Panel { Name = "Dialog", IsVisible = false };
        _dialog.Res(Panel.BackgroundProperty, "Reika.Brush.Scrim");
        // Tab goes around in the dialog, and never to the page under it.
        KeyboardNavigation.SetTabNavigation(_dialog, KeyboardNavigationMode.Cycle);
        _under = root;
        Content = new Panel { Children = { root, _dialog } };
        _context.ShowDialog = ShowDialog;
        _context.OpenPage = Open;

        _context.Problem += (_, problem) =>
        {
            _problem.Text = problem is null ? null : Strings.SettingsNotSaved(problem);
            _problem.IsVisible = problem is not null;
        };
        foreach (var source in _context.All)
        {
            source.Changed += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                Log.Write($"files: {source.Component} changed");
                if (!string.IsNullOrEmpty(_search.Text))
                    return;
                _page.Refresh();
                ShowMistakes();
                ShowFooter();
            });
            source.Watch();
        }
        L.LanguageChanged += (_, _) => Dispatcher.UIThread.Post(ShowBody);
        Closing += (_, _) =>
        {
            foreach (var page in _pages)
                page.Closing();
        };
        ShowBody();
    }

    /// <summary>The page now shown.</summary>
    public SettingsPage Current => _page;

    /// <summary>Opens a page by its ID; an unknown or empty ID keeps the current one.</summary>
    public void Open(string id)
    {
        if (_pages.FirstOrDefault(p => p.Id == id) is { } page)
            Open(page);
        else if (id.Length > 0)
            Log.Write($"no page {id}");
    }

    void Open(SettingsPage page, Control? target = null)
    {
        if (page != _page && !_page.TryLeave(() => Open(page, target)))
            return;
        _page.Flush();
        _page = page;
        _search.Text = "";
        ShowBody();
        if (target is not null)
            Dispatcher.UIThread.Post(() => target.BringIntoView(), DispatcherPriority.Loaded);
    }

    /// <summary>The page, or the search's results while there is a search.</summary>
    void ShowBody()
    {
        var query = _search.Text?.Trim() ?? "";
        foreach (var (page, row) in _rows)
            row.Classes.Set("current", query.Length == 0 && page == _page);
        if (query.Length > 0)
        {
            Title = $"{Strings.SettingsTitle} — {Strings.SettingsResults}";
            _pageTitle.Text = Strings.SettingsResults;
            _mistakes.Children.Clear();
            _body.Content = Results(query);
            _footer.IsVisible = false;
            return;
        }
        // Built (and read) the first time; read again every other time.
        var view = _page.View;
        _page.Refresh();
        Title = $"{Strings.SettingsTitle} — {_page.Title}";
        _pageTitle.Text = _page.Title;
        _body.Content = view;
        ShowMistakes();
        ShowFooter();
        _scroll.Offset = default;
        Log.Write($"page {_page.Id}");
    }

    Control Results(string query)
    {
        _results.Clear();
        var list = new StackPanel { Spacing = 2 };
        foreach (var page in _pages)
        {
            // A page names its settings when it is built: the first search builds the rest.
            _ = page.View;
            var matches = page.Settings.Where(s => s.Name().Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (page.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) && matches.Count == 0)
                matches.Add(new SettingEntry(() => page.Title, page.View));
            foreach (var match in matches)
            {
                var row = Row(page.Glyph, match.Name, () => page.Title);
                row.Classes.Add("result");
                row.Classes.Set("first", _results.Count == 0);
                var (p, target) = (page, match.Target);
                row.Command = new Command(() => Open(p, target));
                _results.Add(row);
                list.Children.Add(row);
            }
        }
        Log.Write($"search: {_results.Count} results");
        if (_results.Count == 0)
            list.Children.Add(Ui.Text(() => Strings.SettingsNoResults(query), "muted"));
        return list;
    }

    /// <summary>A sidebar or result row: the page's glyph, the name, and a line under it for results.</summary>
    static Button Row(string glyph, Func<string> name, Func<string>? under)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var main = Ui.Text(name);
        main.FontSize = 13;
        if (under is not null)
        {
            main.FontWeight = Avalonia.Media.FontWeight.SemiBold;
            text.Children.Add(main);
            var line = Ui.Text(under, "muted");
            line.FontSize = 12;
            text.Children.Add(line);
        }
        else
            text.Children.Add(main);
        var row = new Button
        {
            Content = new DockPanel { Children = { new Icon { Glyph = glyph, Size = 16, Margin = new Thickness(0, 0, 10, 0) }.Docked(Dock.Left), text } },
        };
        row.Res(ThemeProperty, "Reika.Settings.Row");
        return row;
    }

    /// <summary>A bar for each file with a mistake that the page reads.</summary>
    void ShowMistakes()
    {
        _mistakes.Children.Clear();
        foreach (var source in _page.Sources.Where(s => s.Mistake is not null))
        {
            var mistake = source.Mistake!;
            var where = mistake.Line is { } line ? Strings.SettingsMistakeAt(source.FileName, line) : source.FileName;
            var text = new TextBlock
            {
                Text = Strings.SettingsMistake(where, mistake.Reason),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var icon = new Icon { Glyph = "warning", Size = 16, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
            icon.Res(Reika.UI.Controls.Icon.ForegroundProperty, "Reika.Brush.Amber");
            var bar = new ChamferBorder
            {
                Name = "Mistake-" + source.Component,
                Chamfer = 0,
                AccentSide = AccentSide.Left,
                AccentThickness = 2,
                Padding = new Thickness(12, 10),
                Margin = new Thickness(0, 0, 0, 12),
                Child = new DockPanel { Children = { icon.Docked(Dock.Left), text } },
            };
            icon.Margin = new Thickness(0, 1, 10, 0);
            bar.Res(ChamferBorder.BackgroundProperty, "Reika.Brush.Surface300");
            bar.Res(ChamferBorder.AccentBrushProperty, "Reika.Brush.Amber");
            _mistakes.Children.Add(bar);
            Log.Write($"mistake: {mistake.Message}");
        }
    }

    void ShowDialog(Control? dialog)
    {
        _dialog.Children.Clear();
        if (dialog is not null)
        {
            dialog.HorizontalAlignment = HorizontalAlignment.Center;
            dialog.VerticalAlignment = VerticalAlignment.Center;
            // It takes the keyboard for Escape, but there is nothing to do on the card itself.
            KeyboardNavigation.SetIsTabStop(dialog, false);
            _dialog.Children.Add(dialog);
        }
        _dialog.IsVisible = dialog is not null;
        KeyboardNavigation.SetTabNavigation(_under, dialog is null ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.None);
        // At once: what is typed before the dialog puts it somewhere is not for the page.
        dialog?.Focus();
        Log.Write(dialog is null ? "dialog closed" : $"dialog {dialog.Name}");
    }

    void ShowFooter()
    {
        if (!_page.HasFooter)
        {
            _footer.IsVisible = false;
            return;
        }
        if (_page.Footer is { } own)
        {
            if (own.Parent is Border parent && parent != _footer)
                parent.Child = null;
            _footer.Child = own;
            _footer.IsVisible = true;
            return;
        }
        var defaults = new Button { Name = "Defaults" };
        defaults.Bind(ContentProperty, L.Observe(() => Strings.SettingsDefaults));
        defaults.IsEnabled = _page.Sources.All(s => s.Writable);
        defaults.Click += (_, _) => _page.Defaults();
        var note = Ui.Text(() => Strings.SettingsRightAway, "muted");
        note.VerticalAlignment = VerticalAlignment.Center;
        _footer.Child = new DockPanel { Children = { defaults.Docked(Dock.Right), note } };
        _footer.IsVisible = true;
    }

    static string GroupName(PageGroup group) => group switch
    {
        PageGroup.Personalization => Strings.GroupPersonalization,
        PageGroup.Hardware => Strings.GroupHardware,
        PageGroup.Connections => Strings.GroupConnections,
        _ => Strings.GroupSystem,
    };

    /// <summary>A command for a result, which Enter in the search field runs.</summary>
    sealed class Command(Action run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run();
    }
}

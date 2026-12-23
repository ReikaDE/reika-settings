// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Reika.Settings.Files;

namespace Reika.Settings.Pages;

/// <summary>The sidebar's groups, in the guide's order.</summary>
enum PageGroup
{
    Personalization,
    Hardware,
    Connections,
    System,
}

/// <summary>How a page's changes take effect, which its footer says.</summary>
enum PageApply
{
    /// <summary>At once; the footer offers Defaults.</summary>
    RightAway,

    /// <summary>On the page's own Apply, in its own footer (Displays).</summary>
    OnApply,

    /// <summary>Shown at once, kept on Apply, put back otherwise (Panel &amp; taskbar).</summary>
    Preview,
}

/// <summary>A setting's name, for search, and the control it is about.</summary>
/// <param name="Name">The name in the current language.</param>
/// <param name="Target">What to bring into view when the result is opened.</param>
sealed record SettingEntry(Func<string> Name, Control Target);

/// <summary>
/// One page of the app. It reads its values from the components' files,
/// writes a change into the user's file at once, and reads them again when
/// a file changes, from here or elsewhere. Only settings that work are on a
/// page (M6 decision 4).
/// </summary>
abstract class SettingsPage
{
    protected SettingsPage(SettingsContext context) => Context = context;

    protected SettingsContext Context { get; }

    /// <summary>The page's ID, as <c>--page</c> takes it.</summary>
    public abstract string Id { get; }

    public abstract PageGroup Group { get; }

    /// <summary>A glyph of <see cref="Reika.UI.Controls.IconGlyphs"/>.</summary>
    public abstract string Glyph { get; }

    /// <summary>The page's name in the current language.</summary>
    public abstract string Title { get; }

    public virtual PageApply Apply => PageApply.RightAway;

    /// <summary>The footer of a page that does not apply right away.</summary>
    public virtual Control? Footer => null;

    /// <summary>Whether the page has a footer; not where there is nothing to say or reset.</summary>
    public virtual bool HasFooter => true;

    /// <summary>The files the page writes.</summary>
    public abstract IReadOnlyList<SettingsSource> Sources { get; }

    /// <summary>The page's settings, for search.</summary>
    public IReadOnlyList<SettingEntry> Settings => _settings;

    readonly List<SettingEntry> _settings = [];

    Control? _view;

    /// <summary>The page's sections, built once.</summary>
    public Control View
    {
        get
        {
            if (_view is null)
            {
                _view = Build();
                Refresh();
            }
            return _view;
        }
    }

    /// <summary>Builds the sections; <see cref="Setting"/> registers each setting for search.</summary>
    protected abstract Control Build();

    /// <summary>Shows the values in effect again, and whether they can be changed.</summary>
    public abstract void Refresh();

    /// <summary>Removes the page's keys from the user's files, so the built-in values apply.</summary>
    public abstract void Defaults();

    /// <summary>Writes changes that wait (a slider at rest for a moment); before the page is left or the window closes.</summary>
    public virtual void Flush()
    {
    }

    /// <summary>Whether the page shows changes that are not kept yet (the sidebar marks it).</summary>
    public virtual bool Previewing => false;

    /// <summary>
    /// Whether the page can be left now. A page that cannot asks first, and
    /// calls <paramref name="leave"/> once it may be left.
    /// </summary>
    public virtual bool TryLeave(Action leave) => true;

    /// <summary>The window closes: put back what is not kept.</summary>
    public virtual void Closing() => Flush();

    /// <summary>The page's state changed: what <see cref="Previewing"/> says, or its footer.</summary>
    public event EventHandler? StateChanged;

    protected void OnStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Registers a setting for search.</summary>
    protected T Setting<T>(Func<string> name, T target) where T : Control
    {
        _settings.Add(new SettingEntry(name, target));
        return target;
    }

    /// <summary>
    /// Writes a change. A file that cannot be written (a mistake in it, no
    /// folder, no space) is reported in the window, and the page shows the
    /// values in effect again.
    /// </summary>
    protected void Change(string what, Action write)
    {
        try
        {
            write();
            Log.Write($"page {Id}: {what}");
            Context.Report(null);
        }
        catch (Exception e) when (e is Reika.Config.ConfigException or IOException or UnauthorizedAccessException)
        {
            Log.Write($"page {Id}: {what}: not saved: {e.Message}");
            Context.Report(e.Message);
        }
        Refresh();
    }
}

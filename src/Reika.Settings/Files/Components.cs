// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;

namespace Reika.Settings.Files;

/// <summary>
/// The components whose files the app edits, with their built-in defaults
/// for the keys it shows. <c>ComponentDefaultsTests</c> holds these to the
/// components' own files when their checkouts are beside this one.
/// </summary>
static class Components
{
    /// <summary>The compositor's keys that the pages show (<c>reika-comp/resources/config.toml</c>).</summary>
    public const string CompDefaults = """
        version = 1

        [appearance]
        theme = "night"
        han = "ja"

        [cursor]
        theme = ""
        size = 0

        [windows]
        gaps = 8
        animations = true
        tearing = true

        [switcher]
        minimized = true

        [night-light]
        enabled = false
        temperature = 4000
        schedule = "sun"
        from = "20:00"
        to = "07:00"

        [keyboard]
        layout = ""
        variant = ""
        model = ""
        options = ""
        repeat-delay = 600
        repeat-rate = 25

        [mouse]
        speed = 0.0
        acceleration = "adaptive"
        natural-scroll = false
        left-handed = false

        [touchpad]
        speed = 0.0
        acceleration = "adaptive"
        natural-scroll = false
        left-handed = false
        tap = true
        disable-while-typing = true
        scroll = "two-finger"
        click = "default"

        [gestures]
        desktop-swipe = 4

        [desktops]
        count = 4
        names = []
        """;

    /// <summary>The shell's keys that the pages show (<c>reika-shell/src/Reika.Shell/Resources/shell.toml</c>).</summary>
    public const string ShellDefaults = """
        version = 1

        [panel]
        edge = "bottom"
        thickness = 44
        other-screens = "tasks"
        primary-tasks = "all"
        grouping = "when-full"
        labels = true
        auto-hide = false

        [switcher]
        layout = "thumbnails"

        [desktop]
        wallpaper = ""

        [icons]
        theme = "breeze"

        [titlebar]
        buttons = "minimize,maximize,close"

        [power]
        key = "prompt"

        [clock]
        24-hour = true
        first-day = "auto"
        """;

    /// <summary>The session's keys that the pages show (<c>reika-session/resources/session.toml</c>).</summary>
    public const string SessionDefaults = """
        version = 1

        [idle.plugged]
        dim = 5
        off = 10
        sleep = 15

        [idle.battery]
        dim = 2
        off = 5
        sleep = 10

        [sleep]
        when-idle = "auto"

        [lid]
        closed = "sleep"
        """;

    /// <summary>The compositor's settings, <c>comp/config.toml</c>.</summary>
    public static SettingsSource Comp(ConfigLayers? layers = null) => new("comp", "config.toml", CompDefaults, layers);

    /// <summary>The shell's settings, <c>shell/shell.toml</c>.</summary>
    public static SettingsSource Shell(ConfigLayers? layers = null) => new("shell", "shell.toml", ShellDefaults, layers);

    /// <summary>The session's settings, <c>session/session.toml</c>.</summary>
    public static SettingsSource Session(ConfigLayers? layers = null) => new("session", "session.toml", SessionDefaults, layers);
}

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

        [cursor]
        theme = ""
        size = 0

        [windows]
        animations = true
        """;

    /// <summary>The shell's keys that the pages show (<c>reika-shell/src/Reika.Shell/Resources/shell.toml</c>).</summary>
    public const string ShellDefaults = """
        version = 1

        [desktop]
        wallpaper = ""

        [icons]
        theme = "breeze"
        """;

    /// <summary>The compositor's settings, <c>comp/config.toml</c>.</summary>
    public static SettingsSource Comp(ConfigLayers? layers = null) => new("comp", "config.toml", CompDefaults, layers);

    /// <summary>The shell's settings, <c>shell/shell.toml</c>.</summary>
    public static SettingsSource Shell(ConfigLayers? layers = null) => new("shell", "shell.toml", ShellDefaults, layers);
}

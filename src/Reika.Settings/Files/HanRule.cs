// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;

namespace Reika.Settings.Files;

/// <summary>
/// The forms of Han characters in text without a language tag, for programs
/// other than Reika's (which read <c>[appearance] han</c>): a fontconfig rule
/// in <c>~/.config/fontconfig/conf.d</c>. reika-fonts gives such text the
/// Japanese faces before 50; this rule, at 50, puts the chosen language's
/// faces in their place, and leaves text tagged as Japanese alone. Japanese,
/// the default, needs no rule, so the file is removed.
/// </summary>
static class HanRule
{
    public const string FileName = "50-reika-han.conf";

    /// <summary>The Noto CJK region of each choice of <see cref="Reika.UI.Theme.Appearance.HanForms"/>.</summary>
    static readonly Dictionary<string, string> Regions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zh-CN"] = "SC",
        ["zh-TW"] = "TC",
        ["zh-HK"] = "HK",
        ["ko"] = "KR",
    };

    public static string PathIn(string configHome) => Path.Combine(configHome, "fontconfig", "conf.d", FileName);

    /// <summary>The rule's text for <paramref name="han"/>; null for Japanese, or a value it does not know.</summary>
    public static string? Text(string han)
    {
        if (!Regions.TryGetValue(han, out var region))
            return null;
        var text = new System.Text.StringBuilder("""
            <?xml version="1.0"?>
            <!DOCTYPE fontconfig SYSTEM "urn:fontconfig:fonts.dtd">
            <!-- Written by Reika's settings (Region & language > Han characters). -->
            <fontconfig>

            """);
        foreach (var face in new[] { "Noto Sans CJK", "Noto Sans Mono CJK", "Noto Serif CJK" })
        {
            text.Append($"""
                  <match target="pattern">
                    <test qual="all" name="lang" compare="not_contains"><string>ja</string></test>
                    <test name="family"><string>{face} JP</string></test>
                    <edit name="family" mode="assign" binding="same"><string>{face} {region}</string></edit>
                  </match>

                """);
        }
        return text.Append("</fontconfig>\n").ToString();
    }

    /// <summary>Writes the rule for <paramref name="han"/>, or removes it.</summary>
    public static void Write(string configHome, string han)
    {
        var path = PathIn(configHome);
        if (Text(han) is { } text)
            ConfigFiles.WriteAtomic(path, text);
        else if (File.Exists(path))
            File.Delete(path);
    }
}

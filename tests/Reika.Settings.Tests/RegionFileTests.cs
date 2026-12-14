// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using Reika.Settings.Files;
using Reika.Settings.Pages;

namespace Reika.Settings.Tests;

/// <summary>The user's locale.conf and the fontconfig rule for Han characters.</summary>
public sealed class RegionFileTests : IDisposable
{
    readonly Folder _folder = new();

    public void Dispose() => _folder.Dispose();

    string Conf => Path.Combine(_folder.Root, "locale.conf");

    [Fact]
    public void ANewFileHasItsHeaderAndTheValue()
    {
        var file = new LocaleFile(Conf);
        Assert.Empty(file.Read());
        file.Set(new Dictionary<string, string?> { ["LANG"] = "ja_JP.UTF-8" });
        var text = File.ReadAllText(Conf);
        Assert.StartsWith("# The language of Reika's session", text, StringComparison.Ordinal);
        Assert.EndsWith("\nLANG=ja_JP.UTF-8\n", text, StringComparison.Ordinal);
        Assert.Equal("ja_JP.UTF-8", file.Read()["LANG"]);
    }

    [Fact]
    public void OtherLinesStayAndQuotedValuesAreRead()
    {
        _folder.Write(Conf, "# mine\nexport LANG=\"en_US.UTF-8\"\nLC_COLLATE=C\nLC_TIME='de_DE.UTF-8'\nLC_TIME=fr_FR.UTF-8");
        var file = new LocaleFile(Conf);
        Assert.Equal("en_US.UTF-8", file.Read()["LANG"]);
        Assert.Equal("fr_FR.UTF-8", file.Read()["LC_TIME"]);
        file.Set(new Dictionary<string, string?> { ["LANG"] = "ja_JP.UTF-8", ["LC_TIME"] = "en_GB.UTF-8", ["LC_PAPER"] = "en_GB.UTF-8" });
        Assert.Equal("# mine\nLANG=ja_JP.UTF-8\nLC_COLLATE=C\nLC_TIME=en_GB.UTF-8\nLC_PAPER=en_GB.UTF-8\n", File.ReadAllText(Conf));
    }

    /// <summary>An empty file would unset the language at the next login: a file left without values goes.</summary>
    [Fact]
    public void AFileWithoutValuesIsRemoved()
    {
        _folder.Write(Conf, "# mine\nLANG=ja_JP.UTF-8\nLC_TIME=en_US.UTF-8\n");
        var file = new LocaleFile(Conf);
        file.Set(new Dictionary<string, string?> { ["LC_TIME"] = null });
        Assert.Equal("# mine\nLANG=ja_JP.UTF-8\n", File.ReadAllText(Conf));
        file.Set(new Dictionary<string, string?> { ["LANG"] = null });
        Assert.False(File.Exists(Conf));
        file.Set(new Dictionary<string, string?> { ["LANG"] = null });
        Assert.False(File.Exists(Conf));
    }

    [Theory]
    [InlineData("ja_JP.utf8", "ja_JP.UTF-8", true)]
    [InlineData("en_US.UTF-8", "en_US.UTF-8", true)]
    [InlineData("sr_RS.utf8@latin", "sr_RS.UTF-8@latin", true)]
    [InlineData("C.utf8", "C.UTF-8", false)]
    [InlineData("POSIX", "POSIX", false)]
    [InlineData("de_DE.iso88591", "de_DE.iso88591", false)]
    public void InstalledLocalesAreNamedAsTheFileHasThem(string installed, string value, bool offered)
    {
        Assert.Equal(value, RegionPage.Normalize(installed));
        Assert.Equal(offered, RegionPage.IsLanguage(value));
    }

    [Fact]
    public void ALocaleIsNamedInItsOwnLanguage()
    {
        Assert.Equal("日本語 (日本) · ja_JP.UTF-8", RegionPage.NameOf("ja_JP.UTF-8"));
        Assert.Equal("xx_YY.UTF-8", RegionPage.NameOf("xx_YY.UTF-8"));
    }

    [Fact]
    public void TheHanRuleIsWrittenForChineseAndKoreanAndRemovedForJapanese()
    {
        var path = HanRule.PathIn(_folder.Root);
        HanRule.Write(_folder.Root, "zh-TW");
        var text = File.ReadAllText(path);
        Assert.Contains("<string>Noto Serif CJK TC</string>", text, StringComparison.Ordinal);
        Assert.Equal(3, text.Split("<match").Length - 1);
        HanRule.Write(_folder.Root, "ja");
        Assert.False(File.Exists(path));
        HanRule.Write(_folder.Root, "klingon");
        Assert.False(File.Exists(path));
    }

    static string Siblings => Path.GetFullPath(typeof(RegionFileTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Siblings").Value!);

    /// <summary>
    /// The written rule with reika-fonts' rule (when its checkout is beside
    /// this one) in a private fontconfig: untagged Han text takes the chosen
    /// forms, tagged text its own, and Latin text is unchanged.
    /// </summary>
    [Fact]
    public void TheHanRuleWorksWithReikaFontsRule()
    {
        var rule = Path.Combine(Siblings, "reika-fonts", "fontconfig", "reika-han.conf");
        Assert.SkipWhen(!File.Exists(rule), "No reika-fonts beside this checkout.");
        Assert.SkipWhen(FindProgram("fc-match") is null, "No fc-match.");
        Assert.SkipWhen(!Match("Noto Sans CJK SC", null).StartsWith("Noto Sans CJK SC", StringComparison.Ordinal), "No Noto Sans CJK.");

        var conf = Path.Combine(_folder.Root, "conf.d");
        Directory.CreateDirectory(conf);
        foreach (var file in Directory.EnumerateFiles("/etc/fonts/conf.d", "*.conf"))
            File.CreateSymbolicLink(Path.Combine(conf, Path.GetFileName(file)), Path.GetFullPath(new FileInfo(file).ResolveLinkTarget(true)?.FullName ?? file));
        var ours = Path.Combine(conf, "42-reika-han.conf");
        File.Delete(ours);
        File.CreateSymbolicLink(ours, rule);
        var fonts = Path.Combine(_folder.Root, "fonts.conf");
        File.WriteAllText(fonts, $"""
            <?xml version="1.0"?>
            <!DOCTYPE fontconfig SYSTEM "urn:fontconfig:fonts.dtd">
            <fontconfig>
              <dir>/usr/share/fonts</dir>
              <cachedir>{_folder.Root}/cache</cachedir>
              <include ignore_missing="yes">{conf}</include>
            </fontconfig>
            """);
        var home = Path.Combine(_folder.Root, "home");
        HanRule.Write(home, "zh-CN");
        string Han(string pattern) => Match(pattern, (fonts, home));
        Assert.Equal("Noto Sans CJK SC", Han("sans\\-serif:lang=en:charset=76f4"));
        Assert.Equal("Noto Sans Mono CJK SC", Han("monospace:lang=en:charset=76f4"));
        Assert.Equal("Noto Sans CJK JP", Han("sans\\-serif:lang=ja:charset=76f4"));
        Assert.Equal("Noto Sans CJK KR", Han("sans\\-serif:lang=ko:charset=76f4"));
        Assert.Equal("Noto Sans", Han("sans\\-serif:lang=en"));
        HanRule.Write(home, "ja");
        Assert.Equal("Noto Sans CJK JP", Han("sans\\-serif:lang=en:charset=76f4"));
    }

    /// <summary>fontconfig's first family; its cache is the test's, never the user's.</summary>
    string Match(string pattern, (string Fonts, string Home)? config)
    {
        var start = new ProcessStartInfo("fc-match", ["-f", "%{family[0]}", pattern]) { RedirectStandardOutput = true };
        start.Environment["LC_ALL"] = "C.UTF-8";
        start.Environment["XDG_CACHE_HOME"] = Path.Combine(_folder.Root, "cache");
        start.Environment["XDG_CONFIG_HOME"] = Path.Combine(_folder.Root, "no-config");
        if (config is { } c)
        {
            start.Environment["FONTCONFIG_FILE"] = c.Fonts;
            start.Environment["XDG_CONFIG_HOME"] = c.Home;
        }
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return output.Trim();
    }

    static string? FindProgram(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
}

// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using Reika.Settings.Files;

namespace Reika.Settings.Tests;

/// <summary>xkb's list of layouts, the compositor's keyboard keys, and the system's keyboard.</summary>
public sealed class KeyboardTests
{
    const string Sample = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE xkbConfigRegistry SYSTEM "xkb.dtd">
        <xkbConfigRegistry version="1.1">
          <layoutList>
            <layout>
              <configItem><name>us</name><shortDescription>en</shortDescription><description>English (US)</description></configItem>
              <variantList>
                <variant><configItem><name>intl</name><description>English (US, intl., with dead keys)</description></configItem></variant>
              </variantList>
            </layout>
            <layout>
              <configItem><name>jp</name><shortDescription>ja</shortDescription><description>Japanese</description></configItem>
              <variantList>
                <variant><configItem><name>kana</name><description>Japanese (Kana)</description></configItem></variant>
              </variantList>
            </layout>
          </layoutList>
          <optionList>
            <group allowMultipleSelection="true">
              <configItem><name>grp</name><description>Switching to another layout</description></configItem>
              <option><configItem><name>grp:win_space_toggle</name><description>Win+Space</description></configItem></option>
              <option><configItem><name>grp:menu_toggle</name><description>Menu</description></configItem></option>
            </group>
            <group allowMultipleSelection="true">
              <configItem><name>caps</name><description>Caps Lock behavior</description></configItem>
              <option><configItem><name>caps:none</name><description>Caps Lock is disabled</description></configItem></option>
            </group>
          </optionList>
        </xkbConfigRegistry>
        """;

    /// <summary>The sample, with a few of xkb's Japanese names; never this machine's catalog.</summary>
    internal static XkbCatalog SampleCatalog()
    {
        var xkb = XkbCatalog.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Sample)));
        xkb.Translations = language => language.StartsWith("ja", StringComparison.Ordinal)
            ? new Dictionary<string, string> { ["English (US)"] = "英語 (US)", ["Japanese"] = "日本語", ["Japanese (Kana)"] = "日本語 (かな)", ["Menu"] = "メニュー" }
            : new Dictionary<string, string>();
        return xkb;
    }

    /// <summary>
    /// A <c>.mo</c> file as msgfmt writes it (without the hash table, which
    /// readers may ignore), in either byte order.
    /// </summary>
    internal static byte[] MoFile(IEnumerable<(string Id, string Text)> messages, bool bigEndian = false)
    {
        var list = messages.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
        var ids = list.Select(m => Encoding.UTF8.GetBytes(m.Id)).ToList();
        var texts = list.Select(m => Encoding.UTF8.GetBytes(m.Text)).ToList();
        const int header = 28;
        var originals = header;
        var translations = originals + list.Count * 8;
        var strings = translations + list.Count * 8;
        using var stream = new MemoryStream();
        void U32(uint value)
        {
            Span<byte> b = stackalloc byte[4];
            if (bigEndian)
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(b, value);
            else
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b, value);
            stream.Write(b);
        }
        U32(0x950412de);
        U32(0);
        U32((uint)list.Count);
        U32((uint)originals);
        U32((uint)translations);
        U32(0);
        U32((uint)strings);
        var at = strings;
        List<(int Length, int Offset)> idPlaces = [], textPlaces = [];
        foreach (var id in ids)
        {
            idPlaces.Add((id.Length, at));
            at += id.Length + 1;
        }
        foreach (var text in texts)
        {
            textPlaces.Add((text.Length, at));
            at += text.Length + 1;
        }
        foreach (var (length, offset) in idPlaces.Concat(textPlaces))
        {
            U32((uint)length);
            U32((uint)offset);
        }
        foreach (var bytes in ids.Concat(texts))
        {
            stream.Write(bytes);
            stream.WriteByte(0);
        }
        return stream.ToArray();
    }

    static readonly (string, string)[] MoSample =
    [
        ("", "Content-Type: text/plain; charset=UTF-8\n"),
        ("Japanese (Kana)", "日本語 (かな)"),
        ("German", ""),
        ("layout\u0004Menu", "メニュー (文脈)"),
        ("One key\0Many keys", "キー"),
        ("English (US)", "英語 (US)"),
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMessageCatalogGivesItsPlainMessages(bool bigEndian)
    {
        var messages = MessageCatalog.Parse(MoFile(MoSample, bigEndian));
        Assert.Equal(2, messages.Count);
        Assert.Equal("日本語 (かな)", messages["Japanese (Kana)"]);
        Assert.Equal("英語 (US)", messages["English (US)"]);
    }

    [Fact]
    public void ABrokenMessageCatalogIsRefused()
    {
        Assert.Throws<FormatException>(() => MessageCatalog.Parse(Encoding.UTF8.GetBytes("not a catalog at all")));
        var file = MoFile(MoSample);
        Assert.Throws<FormatException>(() => MessageCatalog.Parse(file[..40]));
        // A table that points past the end.
        file[12] = 0xff;
        file[13] = 0xff;
        Assert.Throws<FormatException>(() => MessageCatalog.Parse(file));
    }

    [Theory]
    [InlineData("ja-JP", new[] { "ja_JP", "ja" })]
    [InlineData("ja", new[] { "ja" })]
    [InlineData("pt-BR", new[] { "pt_BR", "pt" })]
    [InlineData("zh-Hant-TW", new[] { "zh_TW", "zh" })]
    [InlineData("es-419", new[] { "es_419", "es" })]
    [InlineData("", new string[0])]
    public void ALanguageLooksInItsFolders(string language, string[] folders) =>
        Assert.Equal(folders, MessageCatalog.Folders(language));

    [Fact]
    public void ACatalogIsFoundByRegionThenLanguage()
    {
        var root = Directory.CreateTempSubdirectory("reika-settings-mo-");
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "ja", "LC_MESSAGES"));
            File.WriteAllBytes(Path.Combine(folder.FullName, "xkeyboard-config-2.mo"), MoFile(MoSample));
            Assert.Equal("日本語 (かな)", MessageCatalog.Load("xkeyboard-config-2", "ja-JP", root.FullName)["Japanese (Kana)"]);
            Assert.Empty(MessageCatalog.Load("xkeyboard-config-2", "de-DE", root.FullName));
            File.WriteAllText(Path.Combine(folder.FullName, "broken.mo"), "broken");
            Assert.Empty(MessageCatalog.Load("broken", "ja-JP", root.FullName));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void XkbNamesAreInTheLanguageWhereXkbHasThem()
    {
        var xkb = SampleCatalog();
        Assert.Equal("日本語 (かな)", xkb.Describe(new KeyboardLayout("jp", "kana"), "ja-JP"));
        Assert.Equal("英語 (US)", xkb.Describe(new KeyboardLayout("us", ""), "ja-JP"));
        // No translation: English, as in GNOME and KDE.
        Assert.Equal("English (US, intl., with dead keys)", xkb.Describe(new KeyboardLayout("us", "intl"), "ja-JP"));
        Assert.Equal("de(neo)", xkb.Describe(new KeyboardLayout("de", "neo"), "ja-JP"));
        // English, the pseudo-locale, and no language read no catalog.
        Assert.Equal("Japanese (Kana)", xkb.Describe(new KeyboardLayout("jp", "kana"), "en-US"));
        Assert.Equal("Japanese (Kana)", xkb.Describe(new KeyboardLayout("jp", "kana"), "qps-ploc"));
        Assert.Equal("Japanese (Kana)", xkb.Describe(new KeyboardLayout("jp", "kana")));
        Assert.Equal("メニュー", xkb.Name("Menu", "ja-JP"));
    }

    [Fact]
    public void TheInstalledCatalogNamesLayoutsInJapanese()
    {
        Assert.SkipWhen(!File.Exists(XkbCatalog.DefaultPath), "xkeyboard-config is not installed.");
        Assert.SkipWhen(MessageCatalog.Load(XkbCatalog.Domain, "ja-JP").Count == 0, "xkeyboard-config's Japanese catalog is not installed.");
        var xkb = XkbCatalog.Load();
        Assert.Equal("日本語 (かな)", xkb.Describe(new KeyboardLayout("jp", "kana"), "ja-JP"));
        Assert.Equal("英語 (US)", xkb.Describe(new KeyboardLayout("us", ""), "ja-JP"));
    }

    [Fact]
    public void TheCatalogListsLayoutsVariantsAndSwitchKeys()
    {
        var xkb = SampleCatalog();
        Assert.Equal(["us", "us(intl)", "jp", "jp(kana)"], xkb.Entries.Select(e => e.Layout.ToString()));
        Assert.Equal("Japanese (Kana)", xkb.Describe(new KeyboardLayout("jp", "kana")));
        Assert.Equal("JA", xkb.Short(new KeyboardLayout("jp", "kana")));
        Assert.Equal("de(neo)", xkb.Describe(new KeyboardLayout("de", "neo")));
        Assert.Equal("DE", xkb.Short(new KeyboardLayout("de", "neo")));
        Assert.Equal(["grp:win_space_toggle", "grp:menu_toggle"], xkb.Switches.Keys);
    }

    [Fact]
    public void TheInstalledCatalogReads()
    {
        Assert.SkipWhen(!File.Exists(XkbCatalog.DefaultPath), "xkeyboard-config is not installed.");
        var xkb = XkbCatalog.Load();
        Assert.Equal("English (US)", xkb.Describe(new KeyboardLayout("us", "")));
        Assert.Equal("Japanese (Kana)", xkb.Describe(new KeyboardLayout("jp", "kana")));
        Assert.Contains("grp:win_space_toggle", xkb.Switches.Keys);
        Assert.Contains("grp:alt_shift_toggle", xkb.Switches.Keys);
    }

    [Fact]
    public void AMissingCatalogIsEmpty() => Assert.Empty(XkbCatalog.Load("/nonexistent/evdev.xml").Entries);

    [Fact]
    public void LayoutsPairWithTheirVariants()
    {
        var keyboard = new KeyboardSetting("us, jp", ",kana", "", "");
        Assert.Equal([new KeyboardLayout("us", ""), new KeyboardLayout("jp", "kana")], keyboard.Layouts);
        Assert.Equal(("us,jp", ",kana"), KeyboardSetting.Join(keyboard.Layouts));
        Assert.Equal(("us,jp", ""), KeyboardSetting.Join([new("us", ""), new("jp", "")]));
        Assert.Equal([new KeyboardLayout("de", ""), new KeyboardLayout("fr", "")], new KeyboardSetting("de,fr", "", "", "").Layouts);
        Assert.Empty(new KeyboardSetting("", "", "", "").Layouts);
    }

    [Fact]
    public void TheSwitchKeyReplacesOnlyLayoutSwitchOptions()
    {
        var keyboard = new KeyboardSetting("us,jp", "", "", "caps:none, grp:alt_shift_toggle,compose:ralt");
        Assert.Equal("grp:alt_shift_toggle", keyboard.Switch);
        Assert.Equal("caps:none,compose:ralt,grp:win_space_toggle", KeyboardSetting.WithSwitch(keyboard.Options, "grp:win_space_toggle"));
        Assert.Equal("caps:none,compose:ralt", KeyboardSetting.WithSwitch(keyboard.Options, null));
        Assert.Equal("grp:caps_toggle", KeyboardSetting.WithSwitch("", "grp:caps_toggle"));
    }

    [Fact]
    public void TheSystemKeyboardComesFromLocaledsFiles()
    {
        Dictionary<string, string> files = new()
        {
            ["/etc/vconsole.conf"] = "KEYMAP=jp106\nXKBLAYOUT=\"jp\"\nXKBMODEL=jp106\n",
        };
        Assert.Equal(new KeyboardSetting("jp", "", "jp106", ""), KeyboardSetting.System(files.GetValueOrDefault));

        files["/etc/vconsole.conf"] = "KEYMAP=jp106\n";
        files["/etc/X11/xorg.conf.d/00-keyboard.conf"] =
            "Section \"InputClass\"\n  Identifier \"system-keyboard\"\n  Option \"XkbLayout\" \"us,jp\"\n  Option \"XkbOptions\" \"grp:alt_shift_toggle\"\nEndSection\n";
        Assert.Equal(new KeyboardSetting("us,jp", "", "", "grp:alt_shift_toggle"), KeyboardSetting.System(files.GetValueOrDefault));

        files.Remove("/etc/X11/xorg.conf.d/00-keyboard.conf");
        files["/usr/share/systemd/kbd-model-map"] = "# keymap\txlayout\txmodel\txvariant\txoptions\nus\tus\tpc105+inet\t-\tterminate:ctrl_alt_bksp\njp106\tjp\tjp106\t-\tterminate:ctrl_alt_bksp\n";
        Assert.Equal(new KeyboardSetting("jp", "", "jp106", "terminate:ctrl_alt_bksp"), KeyboardSetting.System(files.GetValueOrDefault));

        Assert.Null(KeyboardSetting.System(_ => null));
    }

    [Fact]
    public void XkbDefaultVariablesComeBeforeTheSystem()
    {
        Dictionary<string, string> env = new() { ["XKB_DEFAULT_LAYOUT"] = "de" };
        string? Files(string path) => path == "/etc/vconsole.conf" ? "XKBLAYOUT=jp\n" : null;
        Assert.Equal(new KeyboardSetting("de", "", "", ""), KeyboardSetting.Fallback(env.GetValueOrDefault, Files));
        Assert.Equal(new KeyboardSetting("jp", "", "", ""), KeyboardSetting.Fallback(_ => null, Files));
        Assert.Equal(new KeyboardSetting("us", "", "", ""), KeyboardSetting.Fallback(_ => null, _ => null));
    }
}

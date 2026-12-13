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

    internal static XkbCatalog SampleCatalog() => XkbCatalog.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Sample)));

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

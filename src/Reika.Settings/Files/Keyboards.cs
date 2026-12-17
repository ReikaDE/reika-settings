// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Xml;

namespace Reika.Settings.Files;

/// <summary>One xkb layout with its variant: <c>us</c>, or <c>jp</c> with <c>kana</c>.</summary>
readonly record struct KeyboardLayout(string Layout, string Variant)
{
    public override string ToString() => Variant.Length == 0 ? Layout : $"{Layout}({Variant})";
}

/// <summary>A layout or variant that xkb knows, by its English name (<see cref="XkbCatalog.Name"/> gives it in a language).</summary>
/// <param name="Layout">The layout and variant.</param>
/// <param name="Short">Two or three letters for the chip: <c>en</c>, <c>ja</c>.</param>
/// <param name="Description">"English (US)", "Japanese (Kana)".</param>
sealed record XkbEntry(KeyboardLayout Layout, string Short, string Description);

/// <summary>The layouts, variants, and layout switch keys in xkb's <c>evdev.xml</c>.</summary>
sealed class XkbCatalog
{
    /// <summary>Where xkeyboard-config keeps its list.</summary>
    public const string DefaultPath = "/usr/share/X11/xkb/rules/evdev.xml";

    /// <summary>xkeyboard-config's gettext domain, for its names in other languages.</summary>
    public const string Domain = "xkeyboard-config-2";

    XkbCatalog(IReadOnlyList<XkbEntry> entries, IReadOnlyDictionary<string, string> switches)
    {
        Entries = entries;
        Switches = switches;
        _byLayout = entries.ToDictionary(e => e.Layout);
    }

    readonly Dictionary<KeyboardLayout, XkbEntry> _byLayout;
    readonly Dictionary<string, IReadOnlyDictionary<string, string>> _translations = [];

    /// <summary>
    /// Reads xkb's names in a language (BCP 47): by default
    /// xkeyboard-config's own catalog, which names most layouts and fewer
    /// variants.
    /// </summary>
    public Func<string, IReadOnlyDictionary<string, string>> Translations { get; set; } =
        language => MessageCatalog.Load(Domain, language);

    /// <summary>Every layout, each followed by its variants, in the file's order.</summary>
    public IReadOnlyList<XkbEntry> Entries { get; }

    /// <summary>The <c>grp:</c> options (keys that switch layouts), with their descriptions.</summary>
    public IReadOnlyDictionary<string, string> Switches { get; }

    /// <summary>An empty catalog: layouts are then shown by their xkb names.</summary>
    public static XkbCatalog Empty { get; } = new([], new Dictionary<string, string>());

    /// <summary>Reads the file; an empty catalog when it is missing or broken.</summary>
    public static XkbCatalog Load(string path = DefaultPath)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Parse(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
        {
            Log.Write($"xkb: no layouts from {path}: {e.Message}");
            return Empty;
        }
    }

    /// <summary>Reads an <c>evdev.xml</c>.</summary>
    /// <exception cref="XmlException">It is not XML.</exception>
    public static XkbCatalog Parse(Stream stream)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true };
        var document = new XmlDocument { XmlResolver = null };
        using (var reader = XmlReader.Create(stream, settings))
            document.Load(reader);
        List<XkbEntry> entries = [];
        foreach (XmlElement layout in document.SelectNodes("/xkbConfigRegistry/layoutList/layout")!)
        {
            var (name, shortName, description) = Item(layout);
            if (name.Length == 0)
                continue;
            entries.Add(new XkbEntry(new KeyboardLayout(name, ""), shortName, description));
            foreach (XmlElement variant in layout.SelectNodes("variantList/variant")!)
            {
                var (v, vShort, vDescription) = Item(variant);
                if (v.Length > 0)
                    entries.Add(new XkbEntry(new KeyboardLayout(name, v), vShort.Length > 0 ? vShort : shortName, vDescription));
            }
        }
        Dictionary<string, string> switches = [];
        foreach (XmlElement option in document.SelectNodes("/xkbConfigRegistry/optionList/group[configItem/name='grp']/option")!)
        {
            var (name, _, description) = Item(option);
            if (name.StartsWith("grp:", StringComparison.Ordinal))
                switches.TryAdd(name, description);
        }
        return new XkbCatalog(entries, switches);
    }

    static (string Name, string Short, string Description) Item(XmlElement element)
    {
        var item = element["configItem"];
        var name = item?["name"]?.InnerText.Trim() ?? "";
        return (name, item?["shortDescription"]?.InnerText.Trim() ?? "", item?["description"]?.InnerText.Trim() ?? name);
    }

    /// <summary>The entry for a layout, if xkb knows it.</summary>
    public XkbEntry? Find(KeyboardLayout layout) => _byLayout.GetValueOrDefault(layout);

    /// <summary>
    /// An English name of xkb's in <paramref name="language"/>: itself in
    /// English, in the pseudo-locale, and where xkb has no translation.
    /// </summary>
    public string Name(string english, string language)
    {
        if (language.Length == 0 || language == Reika.Localization.Localization.PseudoLanguage
            || language.StartsWith("en", StringComparison.OrdinalIgnoreCase) && (language.Length == 2 || language[2] == '-'))
            return english;
        if (!_translations.TryGetValue(language, out var messages))
            _translations[language] = messages = Translations(language);
        return messages.GetValueOrDefault(english, english);
    }

    /// <summary>The layout's name in <paramref name="language"/> (English when null), or its xkb name when xkb does not know it.</summary>
    public string Describe(KeyboardLayout layout, string? language = null) =>
        Find(layout) is { } entry ? Name(entry.Description, language ?? "") : layout.ToString();

    /// <summary>The chip's letters: <c>EN</c>, <c>JA</c>.</summary>
    public string Short(KeyboardLayout layout)
    {
        var letters = Find(layout)?.Short is { Length: > 0 } s ? s : Find(layout with { Variant = "" })?.Short ?? layout.Layout;
        return letters.ToUpperInvariant();
    }
}

/// <summary>The compositor's <c>[keyboard]</c> keys as one value, and the parts of them the page changes.</summary>
sealed record KeyboardSetting(string Layout, string Variant, string Model, string Options)
{
    /// <summary>The layouts, in order: <c>layout = "us,jp"</c> with <c>variant = ",kana"</c>.</summary>
    public IReadOnlyList<KeyboardLayout> Layouts
    {
        get
        {
            if (Layout.Trim().Length == 0)
                return [];
            var layouts = Layout.Split(',');
            var variants = Variant.Split(',');
            return [.. layouts.Select((l, i) => new KeyboardLayout(l.Trim(), i < variants.Length ? variants[i].Trim() : ""))];
        }
    }

    /// <summary>The <c>layout</c> and <c>variant</c> values for these layouts (variant empty when none has one).</summary>
    public static (string Layout, string Variant) Join(IReadOnlyList<KeyboardLayout> layouts)
    {
        var layout = string.Join(',', layouts.Select(l => l.Layout));
        var variant = layouts.Any(l => l.Variant.Length > 0) ? string.Join(',', layouts.Select(l => l.Variant)) : "";
        return (layout, variant);
    }

    /// <summary>The options, one by one.</summary>
    public static IReadOnlyList<string> SplitOptions(string options) =>
        [.. options.Split(',').Select(o => o.Trim()).Where(o => o.Length > 0)];

    /// <summary>The key that switches layouts: the first <c>grp:</c> option, or null.</summary>
    public string? Switch => SplitOptions(Options).FirstOrDefault(o => o.StartsWith("grp:", StringComparison.Ordinal));

    /// <summary>The options with every <c>grp:</c> option replaced by <paramref name="switchOption"/> (none when null); the others stay in their order.</summary>
    public static string WithSwitch(string options, string? switchOption)
    {
        var kept = SplitOptions(options).Where(o => !o.StartsWith("grp:", StringComparison.Ordinal)).ToList();
        if (switchOption is not null)
            kept.Add(switchOption);
        return string.Join(',', kept);
    }

    /// <summary>
    /// The keyboard the compositor uses when its file sets no layout, as it
    /// finds it (<c>Reika::keyboard_setting</c>): <c>XKB_DEFAULT_*</c> when
    /// one is set, else the system's (systemd-localed's files), else US.
    /// </summary>
    public static KeyboardSetting Fallback(Func<string, string?> environment, Func<string, string?> readFile)
    {
        string Env(string name) => environment(name) ?? "";
        if (Env("XKB_DEFAULT_LAYOUT").Length > 0 || Env("XKB_DEFAULT_MODEL").Length > 0
            || Env("XKB_DEFAULT_VARIANT").Length > 0 || Env("XKB_DEFAULT_OPTIONS").Length > 0)
        {
            var layout = Env("XKB_DEFAULT_LAYOUT");
            return new KeyboardSetting(layout.Length > 0 ? layout : "us", Env("XKB_DEFAULT_VARIANT"), Env("XKB_DEFAULT_MODEL"), Env("XKB_DEFAULT_OPTIONS"));
        }
        return System(readFile) ?? new KeyboardSetting("us", "", "", "");
    }

    /// <summary>
    /// The system keyboard as systemd-localed keeps it: <c>XKB*</c> in
    /// <c>/etc/vconsole.conf</c>, else <c>/etc/X11/xorg.conf.d/00-keyboard.conf</c>,
    /// else the console keymap through systemd's <c>kbd-model-map</c>.
    /// </summary>
    public static KeyboardSetting? System(Func<string, string?> readFile)
    {
        var vconsole = readFile("/etc/vconsole.conf");
        if (vconsole is not null && FromVconsole(vconsole) is { } fromVconsole)
            return fromVconsole;
        if (readFile("/etc/X11/xorg.conf.d/00-keyboard.conf") is { } xorg && FromXorg(xorg) is { } fromXorg)
            return fromXorg;
        if (vconsole is not null && ShellVar(vconsole, "KEYMAP") is { Length: > 0 } keymap
            && readFile("/usr/share/systemd/kbd-model-map") is { } map)
            return FromModelMap(map, keymap);
        return null;
    }

    /// <summary><c>XKBLAYOUT=</c> and the others in <c>vconsole.conf</c>.</summary>
    public static KeyboardSetting? FromVconsole(string text)
    {
        var layout = ShellVar(text, "XKBLAYOUT") ?? "";
        return layout.Length == 0 ? null
            : new KeyboardSetting(layout, ShellVar(text, "XKBVARIANT") ?? "", ShellVar(text, "XKBMODEL") ?? "", ShellVar(text, "XKBOPTIONS") ?? "");
    }

    /// <summary><c>Option "XkbLayout" "us,jp"</c> and the others in <c>00-keyboard.conf</c>.</summary>
    public static KeyboardSetting? FromXorg(string text)
    {
        string Option(string name)
        {
            foreach (var line in text.Split('\n'))
            {
                var parts = line.Trim().Split('"');
                // Option "Name" "value": parts are [Option , Name, " ", value, ""].
                if (parts.Length >= 4 && parts[0].Trim() == "Option" && parts[1] == name)
                    return parts[3];
            }
            return "";
        }
        var layout = Option("XkbLayout");
        return layout.Length == 0 ? null : new KeyboardSetting(layout, Option("XkbVariant"), Option("XkbModel"), Option("XkbOptions"));
    }

    /// <summary>A console keymap's line in <c>kbd-model-map</c>: keymap, layout, model, variant, options.</summary>
    public static KeyboardSetting? FromModelMap(string map, string keymap)
    {
        foreach (var line in map.Split('\n'))
        {
            var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length >= 5 && !fields[0].StartsWith('#') && fields[0] == keymap)
            {
                string Field(int i) => fields[i] == "-" ? "" : fields[i];
                return new KeyboardSetting(Field(1), Field(3), Field(2), Field(4));
            }
        }
        return null;
    }

    /// <summary><c>NAME=value</c> or <c>NAME="value"</c> in a shell-style file.</summary>
    static string? ShellVar(string text, string name)
    {
        foreach (var line in text.Split('\n'))
        {
            var at = line.IndexOf('=', StringComparison.Ordinal);
            if (at > 0 && line[..at].Trim() == name)
                return line[(at + 1)..].Trim().Trim('"').Trim('\'');
        }
        return null;
    }
}

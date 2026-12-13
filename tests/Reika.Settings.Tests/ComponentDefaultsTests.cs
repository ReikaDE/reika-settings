// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using Reika.Config;
using Reika.Settings.Files;
using Tomlyn.Model;

namespace Reika.Settings.Tests;

/// <summary>The app's copy of each component's defaults matches the component's own file, when its checkout is beside this one.</summary>
public sealed class ComponentDefaultsTests
{
    static string Siblings => Path.GetFullPath(typeof(ComponentDefaultsTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "Siblings").Value!);

    [Theory]
    [InlineData("reika-comp/resources/config.toml", "comp")]
    [InlineData("reika-shell/src/Reika.Shell/Resources/shell.toml", "shell")]
    [InlineData("reika-session/resources/session.toml", "session")]
    public void TheDefaultsAreTheComponentsOwn(string file, string component)
    {
        var path = Path.Combine(Siblings, file);
        Assert.SkipWhen(!File.Exists(path), $"No {file} beside this checkout.");
        var theirs = ConfigLoader.ReadFile(path);
        var ours = ConfigLoader.ParseText(component, component switch
        {
            "comp" => Components.CompDefaults,
            "shell" => Components.ShellDefaults,
            _ => Components.SessionDefaults,
        });
        foreach (var (key, value) in Flatten(ours, ""))
        {
            Assert.True(TryGet(theirs, key, out var their), $"{file} has no {key}");
            Assert.Equal(their, value);
        }
    }

    static IEnumerable<(string Key, object Value)> Flatten(TomlTable table, string prefix)
    {
        foreach (var (key, value) in table)
        {
            var full = prefix.Length == 0 ? key : $"{prefix}.{key}";
            if (value is TomlTable inner)
            {
                foreach (var item in Flatten(inner, full))
                    yield return item;
            }
            else
                yield return (full, value);
        }
    }

    static bool TryGet(TomlTable root, string dotted, out object? value)
    {
        object? current = root;
        foreach (var part in dotted.Split('.'))
        {
            if (current is not TomlTable t || !t.TryGetValue(part, out current))
            {
                value = null;
                return false;
            }
        }
        value = current;
        return true;
    }
}

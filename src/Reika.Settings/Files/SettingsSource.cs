// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;
using Tomlyn.Model;

namespace Reika.Settings.Files;

/// <summary>
/// One component's settings: the layers it reads (the system's, then the
/// user's), and the user's file, the only one the app writes. The app keeps
/// no settings of its own: it reads them here, and the component applies a
/// change when its file is saved, as it does for a change by hand.
/// </summary>
sealed class SettingsSource : IDisposable
{
    readonly ConfigSchema _schema;
    ConfigWatcher? _watcher;

    /// <param name="component">The component's folder, as <c>comp</c>.</param>
    /// <param name="file">Its file, as <c>config.toml</c>.</param>
    /// <param name="defaults">
    /// The component's built-in defaults for the keys the app shows, as TOML.
    /// A test holds them to the component's own.
    /// </param>
    /// <param name="layers">The layers; <see cref="ConfigLayers.Standard"/> when null.</param>
    public SettingsSource(string component, string file, string defaults, ConfigLayers? layers = null)
    {
        Component = component;
        FileName = file;
        _schema = new ConfigSchema(defaults, 1, []);
        Layers = layers ?? ConfigLayers.Standard(component, file);
        Reload();
    }

    /// <summary>The component's folder name.</summary>
    public string Component { get; }

    /// <summary>The file's name, as people see it in messages.</summary>
    public string FileName { get; }

    /// <summary>The files, lowest layer first.</summary>
    public ConfigLayers Layers { get; }

    /// <summary>The user's file; null when there is no user folder.</summary>
    public string? UserPath => Layers.Paths.Count >= 2 ? Layers.Paths[^1] : null;

    /// <summary>A mistake in a file, which the component does not use either: nothing can be changed until it is fixed.</summary>
    public ConfigException? Mistake { get; private set; }

    /// <summary>Whether the app may write: a user folder, and no mistake.</summary>
    public bool Writable => UserPath is not null && Mistake is null;

    TomlTable _merged = [];
    TomlTable _user = [];

    /// <summary>The files changed (by the app, a person, or a component), and were read again. Raised on a thread-pool thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Reads every layer again.</summary>
    public void Reload()
    {
        try
        {
            _merged = ConfigLoader.Load(_schema, Layers).Table;
            _user = UserPath is { } user && File.Exists(user) ? ConfigLoader.ReadFile(user) : [];
            Mistake = null;
        }
        catch (ConfigException e)
        {
            Mistake = e;
            try
            {
                _merged = ConfigLoader.Load(_schema, ConfigLayers.None).Table;
            }
            catch (ConfigException)
            {
                _merged = [];
            }
            _user = [];
        }
    }

    /// <summary>Follows changes to the files: <see cref="Changed"/> after each.</summary>
    public void Watch()
    {
        if (_watcher is not null)
            return;
        _watcher = new ConfigWatcher(Layers);
        _watcher.Changed += (_, _) =>
        {
            Reload();
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>The value in effect: the user's, the system's, or the built-in default.</summary>
    public T Get<T>(string dotted, T fallback) => TryGet(_merged, dotted, out T value) ? value : fallback;

    /// <summary>Whether the user's file sets the key.</summary>
    public bool IsSet(string dotted) => TryGet(_user, dotted, out object _);

    /// <summary>Sets the key in the user's file.</summary>
    /// <exception cref="ConfigException">A file has a mistake, or the key cannot be changed here.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void Set(string table, string key, string value)
    {
        Write(path => ConfigEditor.Set(path, table, key, value));
    }

    /// <summary>Sets several keys in one write, so the component never reads half of a change.</summary>
    /// <inheritdoc cref="Set"/>
    public void Set(params (string Table, string Key, string Value)[] values)
    {
        Write(path => ConfigEditor.Edit(path, text =>
        {
            foreach (var (table, key, value) in values)
                text = ConfigEditor.With(text, table, key, value, path);
            return text;
        }));
    }

    /// <summary>Removes keys from the user's file, so the system's or the built-in values apply.</summary>
    /// <inheritdoc cref="Set"/>
    public void Remove(params (string Table, string Key)[] keys)
    {
        Write(path => ConfigEditor.Edit(path, text =>
        {
            foreach (var (table, key) in keys)
                text = ConfigEditor.Without(text, table, key, path);
            return text;
        }));
    }

    /// <summary>Sets keys (a value) and removes keys (null) in one write.</summary>
    /// <inheritdoc cref="Set"/>
    public void Edit(IEnumerable<(string Table, string Key, string? Value)> edits)
    {
        var all = edits.ToList();
        Write(path => ConfigEditor.Edit(path, text =>
        {
            foreach (var (table, key, value) in all)
                text = value is null ? ConfigEditor.Without(text, table, key, path) : ConfigEditor.With(text, table, key, value, path);
            return text;
        }));
    }

    void Write(Action<string> write)
    {
        if (UserPath is not { } path)
            throw new IOException("no folder for your settings (HOME is not set)");
        if (Mistake is { } mistake)
            throw mistake;
        write(path);
        Reload();
    }

    static bool TryGet<T>(TomlTable root, string dotted, out T value)
    {
        object? current = root;
        foreach (var part in dotted.Split('.'))
        {
            if (current is not TomlTable table || !table.TryGetValue(part, out current))
            {
                value = default!;
                return false;
            }
        }
        switch (current)
        {
            case T t:
                value = t;
                return true;
            case long l when typeof(T) == typeof(double):
                value = (T)(object)(double)l;
                return true;
            default:
                value = default!;
                return false;
        }
    }

    public void Dispose() => _watcher?.Dispose();
}

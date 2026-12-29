// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine;

/// <summary>
/// What a game keeps between visits: <c>Save.Set("best", 120)</c> and later <c>Save.Get("best", 0)</c>. The same on every
/// system, in a browser too. Changes are written by themselves within a second and when the game closes; <see cref="Flush"/>
/// writes at once. These are the main slot's values; <see cref="Slot"/> gives others, for several saved games.
/// </summary>
/// <remarks>Without a host folder (tests, tools) everything stays in memory.</remarks>
public static class Save
{
    private const string MainSlot = "main";
    private static readonly TimeSpan WriteEvery = TimeSpan.FromSeconds(0.5);
    private static readonly Dictionary<string, SaveSlot> Loaded = new(StringComparer.OrdinalIgnoreCase);
    private static long _lastWrite;

    private static bool _hostPersists = true;

    /// <summary>
    /// Whether what is kept now will be there next time. False when the last write failed (a full disk), and in a browser that stores nothing or
    /// has no room for it: a game can tell its player. True in tests and tools, where nobody expects a file.
    /// </summary>
    public static bool Persists => _hostPersists && !Loaded.Values.Any(s => s.Failed);

    internal static GameLog Log { get; } = GameLog.For(typeof(Save));

    internal static string? Folder { get; private set; }

    /// <summary>Kept by the engine beside the game's: the controls the player chose. No game can have a slot of this name.</summary>
    internal static SaveSlot Engine
    {
        get
        {
            const string Name = "~engine";
            return Loaded.TryGetValue(Name, out var slot) ? slot : Loaded[Name] = new SaveSlot(Name);
        }
    }

    /// <summary>Keeps a number, a text, a list or an object of your own class with public fields or properties; null removes it.</summary>
    public static void Set<T>(string key, T value) => Main.Set(key, value);

    /// <summary>The kept value, or <paramref name="fallback"/> when there is none or it is of another kind.</summary>
    public static T Get<T>(string key, T fallback) => Main.Get(key, fallback);

    public static bool Has(string key) => Main.Has(key);

    public static void Remove(string key) => Main.Remove(key);

    /// <summary>Another saved game by name: letters, digits, spaces, - and _, at most 64.</summary>
    /// <exception cref="ArgumentException">The name cannot be a file's.</exception>
    public static SaveSlot Slot(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 64 || name != name.Trim() || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_'))
        {
            throw new ArgumentException($"A slot's name has letters, digits, spaces, - and _ only, at most 64: '{name}'.", nameof(name));
        }

        if (!Loaded.TryGetValue(name, out var slot))
        {
            Loaded[name] = slot = new SaveSlot(name);
        }

        return slot;
    }

    /// <summary>The slots that hold something, by name, without the main one.</summary>
    public static IReadOnlyList<string> Slots
    {
        get
        {
            var files = Folder is { } folder && Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*" + SaveSlot.Extension).Select(f => Path.GetFileName(f)[..^SaveSlot.Extension.Length]) : [];
            return [.. files.Concat(Loaded.Values.Select(s => s.Name)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(n => !n.Equals(MainSlot, StringComparison.OrdinalIgnoreCase) && IsName(n) && Slot(n).Exists).Order(StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>Writes what has changed now, for a moment that must not be lost.</summary>
    public static void Flush()
    {
        _lastWrite = Environment.TickCount64;
        foreach (var slot in Loaded.Values)
        {
            slot.Write();
        }
    }

    /// <summary>For the host: where this game's files are; null when the game ends. What was not written yet is written first.</summary>
    public static void SetFolder(string? folder)
    {
        Flush();
        Loaded.Clear();
        Folder = folder;
    }

    /// <summary>For a host that copies the files on (a browser's page): whether it could.</summary>
    public static void SetPersists(bool persists) => _hostPersists = persists;

    /// <summary>For the host, once a frame: writes changes, not more often than twice a second.</summary>
    public static void Tick()
    {
        if (Environment.TickCount64 - _lastWrite >= WriteEvery.TotalMilliseconds)
        {
            Flush();
        }
    }

    private static SaveSlot Main => Slot(MainSlot);

    private static bool IsName(string name) => name.Length is > 0 and <= 64 && name == name.Trim() && name.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_');
}

/// <summary>One saved game (<see cref="Save.Slot"/>). Its file is replaced as a whole, and the one before is kept beside it in case it breaks.</summary>
public sealed class SaveSlot
{
    internal const string Extension = ".save.json";
    private const int CurrentVersion = 1;
    private JObject _values = [];
    private bool _changed;

    internal SaveSlot(string name)
    {
        Name = name;
        if (FilePath is { } path && (File.Exists(path) || File.Exists(path + ".bak")))
        {
            Read(path);
        }
    }

    public string Name { get; }

    /// <summary>The last change could not be written.</summary>
    internal bool Failed { get; private set; }

    /// <summary>Something is kept in it.</summary>
    public bool Exists => _values.Count > 0;

    /// <summary>When it last changed; null for an empty one.</summary>
    public DateTimeOffset? SavedAt { get; private set; }

    private string? FilePath => Save.Folder is { } folder ? Path.Combine(folder, Name + Extension) : null;

    /// <inheritdoc cref="Save.Set{T}"/>
    public void Set<T>(string key, T value)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (value is null)
        {
            Remove(key);
            return;
        }

        var token = JToken.FromObject(value, BrlsJson.CreateSerializer());
        if (!JToken.DeepEquals(_values[key], token))
        {
            _values[key] = token;
            Changed();
        }
    }

    /// <inheritdoc cref="Save.Get{T}"/>
    public T Get<T>(string key, T fallback)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (_values[key] is not { } token)
        {
            return fallback;
        }

        try
        {
            return token.ToObject<T>(BrlsJson.CreateSerializer()) ?? fallback;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or OverflowException or ArgumentException or InvalidCastException)
        {
            Save.Log.Warn($"Saved value '{key}' is not a {typeof(T).Name}: {ex.Message}");
            return fallback;
        }
    }

    public bool Has(string key) => _values.ContainsKey(key);

    public void Remove(string key)
    {
        if (_values.Remove(key))
        {
            Changed();
        }
    }

    /// <summary>Forgets everything in it.</summary>
    public void Clear()
    {
        if (Exists)
        {
            _values = [];
            Changed();
        }
    }

    internal void Write()
    {
        if (!_changed || FilePath is not { } path)
        {
            return;
        }

        _changed = false; // also when it fails: a full disk is reported once, not twice a second
        Failed = false;
        try
        {
            if (!Exists)
            {
                File.Delete(path);
                File.Delete(path + ".bak");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var document = new JObject { ["schemaVersion"] = CurrentVersion, ["savedAt"] = SavedAt?.ToString("O", CultureInfo.InvariantCulture), ["values"] = _values };
            File.WriteAllText(path + ".tmp", document.ToString(Formatting.None));
            if (File.Exists(path))
            {
                File.Move(path, path + ".bak", overwrite: true);
            }

            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Failed = true;
            Save.Log.Error($"The game could not be saved in '{path}'.", ex);
        }
    }

    private void Changed() => (_changed, SavedAt) = (true, DateTimeOffset.Now);

    private void Read(string path)
    {
        foreach (var file in new[] { path, path + ".bak" }.Where(File.Exists))
        {
            try
            {
                using var reader = new JsonTextReader(new StringReader(File.ReadAllText(file))) { DateParseHandling = DateParseHandling.None };
                var document = JObject.Load(reader);
                if (document.Value<int?>("schemaVersion") is not { } version || version > CurrentVersion || document["values"] is not JObject values)
                {
                    throw new JsonException("not a saved game this version knows");
                }

                _values = values;
                SavedAt = DateTimeOffset.TryParse(document.Value<string>("savedAt"), CultureInfo.InvariantCulture, out var at) ? at : null;
                return;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidCastException or FormatException)
            {
                Save.Log.Error($"The saved game '{file}' cannot be read.", ex);
                if (file == path && ex is not (IOException or UnauthorizedAccessException))
                {
                    TryKeep(file);
                }
            }
        }
    }

    /// <summary>A broken file is put aside, not written over: somebody may be able to mend it.</summary>
    private static void TryKeep(string file)
    {
        try
        {
            File.Move(file, file + ".broken", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Save.Log.Error($"The broken saved game '{file}' could not be put aside.", ex);
        }
    }
}

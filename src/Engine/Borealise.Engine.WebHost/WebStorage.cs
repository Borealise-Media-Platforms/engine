// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Runtime.InteropServices.JavaScript;

namespace Borealise.Engine.WebHost;

/// <summary>
/// Keeps the game's local application data (saved settings, accounts) across visits. A browser's file system lives in
/// memory, so the files of the data folder are copied into the page's localStorage every few seconds and written back
/// before the game starts; when the page is hidden or left too, which on a phone may be the last it hears. The browser's <see cref="Environment.SpecialFolder.LocalApplicationData"/> is empty, so a game
/// that combines it with a name writes relative to the current directory: the data folder is made current. Files over <see cref="MaxFileBytes"/> (caches)
/// stay in memory only. When the origin's quota is full a small file (settings, accounts) pushes the largest stored
/// ones out, and a large one is skipped.
/// </summary>
internal static partial class WebStorage
{
    private const int MaxFileBytes = 256 * 1024;

    /// <summary>A file up to this size is the player's own data rather than a cached download.</summary>
    private const int SmallFileBytes = 32 * 1024;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private static readonly Dictionary<string, string> Stored = new(StringComparer.Ordinal);

    /// <summary>Each file as it was last looked at: unchanged ones are not read again, every two seconds, on the page's one thread.</summary>
    private static readonly Dictionary<string, (DateTime Written, long Length)> Seen = new(StringComparer.Ordinal);
    private static string _folder = "";
    private static string _prefix = "";
    private static Timer? Saver { get; set; }

    /// <summary>Writes the stored files back, then saves changes periodically. <paramref name="site"/> separates games on one origin.</summary>
    public static void Start(string site)
    {
        _folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } folder ? folder
            : Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "/home/web_user", ".local", "share");
        Directory.CreateDirectory(_folder);
        Directory.SetCurrentDirectory(_folder);
        _prefix = "brls:" + site + ":";
        foreach (var key in StorageKeys(_prefix))
        {
            var relative = key[_prefix.Length..];
            var path = Path.GetFullPath(Path.Combine(_folder, relative));
            if (!path.StartsWith(Path.GetFullPath(_folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }

            var value = StorageGet(key);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, Convert.FromBase64String(value));
                Stored[relative] = value;
            }
            catch (FormatException)
            {
                StorageRemove(key);
            }
        }

        Saver = new Timer(_ => Save(), null, Interval, Interval);
        StorageOnLeave(Save);
    }

    private static void Save()
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories))
        {
            var info = new FileInfo(file);
            if (info.Length > MaxFileBytes || file.EndsWith(".tmp", StringComparison.Ordinal))
            {
                continue;
            }

            var relative = Path.GetRelativePath(_folder, file).Replace('\\', '/');
            present.Add(relative);
            if (Seen.TryGetValue(relative, out var seen) && seen == (info.LastWriteTimeUtc, info.Length))
            {
                continue;
            }

            string value;
            try
            {
                value = Convert.ToBase64String(File.ReadAllBytes(file));
            }
            catch (IOException)
            {
                continue;
            }

            if ((!Stored.TryGetValue(relative, out var stored) || stored != value) && Store(relative, value))
            {
                Stored[relative] = value;
            }

            Seen[relative] = (info.LastWriteTimeUtc, info.Length); // what did not fit now is tried again when it changes
        }

        foreach (var gone in Stored.Keys.Where(k => !present.Contains(k)).ToList())
        {
            StorageRemove(_prefix + gone);
            Stored.Remove(gone);
            Seen.Remove(gone);
        }
    }

    private static bool Store(string relative, string value)
    {
        while (!StorageSet(_prefix + relative, value))
        {
            if (value.Length > SmallFileBytes || Stored.Where(s => s.Value.Length > SmallFileBytes).MaxBy(s => s.Value.Length).Key is not { } largest)
            {
                return false;
            }

            StorageRemove(_prefix + largest);
            Stored.Remove(largest);
        }

        return true;
    }

    [JSImport("host.showAddress", "brls-host")]
    public static partial void ShowAddress(string address);

    [JSImport("host.storageOnLeave", "brls-host")]
    private static partial void StorageOnLeave([JSMarshalAs<JSType.Function>] Action save);

    [JSImport("host.storageKeys", "brls-host")]
    private static partial string[] StorageKeys(string prefix);

    [JSImport("host.storageGet", "brls-host")]
    private static partial string StorageGet(string key);

    [JSImport("host.storageSet", "brls-host")]
    private static partial bool StorageSet(string key, string value);

    [JSImport("host.storageRemove", "brls-host")]
    private static partial void StorageRemove(string key);
}

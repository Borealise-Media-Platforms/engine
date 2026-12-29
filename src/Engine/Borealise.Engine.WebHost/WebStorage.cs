// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.InteropServices.JavaScript;
using Borealise.Engine.Core.Logging;

namespace Borealise.Engine.WebHost;

/// <summary>
/// Keeps the game's local application data (saved settings, accounts) across visits. A browser's file system lives in
/// memory, so the files of the data folder are copied into the page's localStorage every few seconds and written back
/// before the game starts; when the page is hidden or left too, which on a phone may be the last it hears. The browser's <see cref="Environment.SpecialFolder.LocalApplicationData"/> is empty, so a game
/// that combines it with a name writes relative to the current directory: the data folder is made current. Which files are kept, and what happens to
/// those that do not fit, is up to <see cref="StoredFiles"/>; the log and <see cref="Save.Persists"/> tell the game.
/// </summary>
internal static partial class WebStorage
{
    private const string Probe = "~probe";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private static readonly GameLog Log = GameLog.For(typeof(WebStorage));
    private static StoredFiles? _files;
    private static string _prefix = "";
    private static bool _available;
    private static Timer? Saver { get; set; }

    /// <summary>Writes the stored files back, then saves changes periodically. <paramref name="site"/> separates games on one origin.</summary>
    public static void Start(string site)
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } folder ? folder
            : Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "/home/web_user", ".local", "share");
        Directory.CreateDirectory(data);
        Directory.SetCurrentDirectory(data);
        _prefix = "brls:" + site + ":";
        _files = new StoredFiles(data, (file, value) => StorageSet(_prefix + file, value), file => StorageRemove(_prefix + file), message => Log.Warn(message));
        var keys = StorageKeys(_prefix);
        foreach (var key in keys)
        {
            var relative = key[_prefix.Length..];
            var path = Path.GetFullPath(Path.Combine(data, relative));
            if (!path.StartsWith(Path.GetFullPath(data) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }

            var value = StorageGet(key);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, Convert.FromBase64String(value));
                _files.Restored(relative, value);
            }
            catch (FormatException)
            {
                StorageRemove(key);
            }
        }

        _available = StorageSet(_prefix + Probe, "1") || keys.Length > 0; // else cookies blocked, private browsing: the game plays on, and can know
        StorageRemove(_prefix + Probe);
        if (!_available)
        {
            Log.Warn("The browser stores nothing for this page: what the player saves is gone at the next visit.");
        }

        Saver = new Timer(_ => Store(), null, Interval, Interval);
        StorageOnLeave(Store);
        Save.SetPersists(_available);
    }

    private static void Store()
    {
        _files!.Save();
        Save.SetPersists(_available && _files.KeepsSaves);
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

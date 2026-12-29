// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.WebHost;

/// <summary>
/// Which files of a folder are copied to the page's storage, and when. What is stored of a file is only ever replaced by a newer copy of it, or
/// removed with it: one that has grown too large, or does not fit, keeps its last copy, and none makes room by pushing out another.
/// </summary>
internal sealed class StoredFiles(string folder, Func<string, string, bool> set, Action<string> remove, Action<string> warn)
{
    /// <summary>Larger files (caches) stay in memory only.</summary>
    public const int MaxFileBytes = 256 * 1024;

    /// <summary>A file that did not fit is tried again after so many passes, or as soon as there is room: another tab may have made some.</summary>
    public const int PassesBeforeRetry = 15;

    private readonly Dictionary<string, string> _stored = new(StringComparer.Ordinal);

    /// <summary>Each file as it was last looked at: unchanged ones are not read again, every two seconds, on the page's one thread.</summary>
    private readonly Dictionary<string, (DateTime Written, long Length)> _seen = new(StringComparer.Ordinal);

    /// <summary>Files whose newest content is not stored, though the player would want it to be.</summary>
    private readonly HashSet<string> _left = new(StringComparer.Ordinal);
    private int _passes;

    /// <summary>Whether what the game keeps with <c>Save</c> will be there at the next visit.</summary>
    public bool KeepsSaves => !_left.Any(IsSave);

    /// <summary>A file was written back from the storage.</summary>
    public void Restored(string relative, string value) => _stored[relative] = value;

    /// <summary>Stores what has changed since the last time.</summary>
    public void Save()
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        var retry = ++_passes % PassesBeforeRetry == 0;
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".tmp", StringComparison.Ordinal)))
        {
            var info = new FileInfo(file);
            var relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
            present.Add(relative);
            if (_seen.TryGetValue(relative, out var seen) && seen == (info.LastWriteTimeUtc, info.Length) && !(retry && _left.Contains(relative)))
            {
                continue;
            }

            if (info.Length > MaxFileBytes)
            {
                if (IsSave(relative) || _stored.ContainsKey(relative))
                {
                    Leave(relative, $"has {info.Length / 1024} KB, and a browser keeps files up to {MaxFileBytes / 1024} KB");
                }

                _seen[relative] = (info.LastWriteTimeUtc, info.Length);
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

            if ((_stored.TryGetValue(relative, out var stored) && stored == value) || set(relative, value))
            {
                _stored[relative] = value;
                _left.Remove(relative);
            }
            else
            {
                Leave(relative, "does not fit in the browser's storage for this page, or the browser keeps nothing");
            }

            _seen[relative] = (info.LastWriteTimeUtc, info.Length);
        }

        foreach (var gone in _seen.Keys.Concat(_stored.Keys).Where(k => !present.Contains(k)).Distinct().ToList())
        {
            if (_stored.Remove(gone))
            {
                remove(gone);
                _passes = PassesBeforeRetry - 1; // there is room now
            }

            _left.Remove(gone);
            _seen.Remove(gone);
        }
    }

    private static bool IsSave(string relative) => relative.EndsWith(".save.json", StringComparison.Ordinal);

    private void Leave(string relative, string why)
    {
        if (_left.Add(relative)) // told once
        {
            warn($"'{relative}' {why}: {(_stored.ContainsKey(relative) ? "the next visit finds it as it was before" : "it is gone at the next visit")}.");
        }
    }
}

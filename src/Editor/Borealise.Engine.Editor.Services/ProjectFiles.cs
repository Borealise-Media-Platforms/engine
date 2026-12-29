// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>Copies and moves of files in a project, with the metadata beside them that holds their identity. Paths are full ones.</summary>
public static class ProjectFiles
{
    /// <summary>The file or folder itself while nothing is there, else its name with the next free number: "coin.png", "coin 1.png", "coin 2.png".</summary>
    /// <param name="folder">It is a folder: a dot in its name starts no extension.</param>
    /// <param name="taken">Places that are promised to others already.</param>
    public static string Free(string path, bool folder = false, IReadOnlySet<string>? taken = null)
    {
        bool Used(string p) => File.Exists(p) || Directory.Exists(p) || File.Exists(p + AssetDatabase.MetaExtension) || taken?.Contains(p) == true;
        if (!Used(path))
        {
            return path;
        }

        var directory = Path.GetDirectoryName(path)!;
        var extension = folder || Path.GetExtension(path).Contains(' ') ? "" : Path.GetExtension(path); // "v1.2 notes" has none
        var stem = Path.GetFileName(path)[..^extension.Length];
        var number = 1;
        if (stem.LastIndexOf(' ') is > 0 and var space && int.TryParse(stem[(space + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var last) && last < 100_000)
        {
            (stem, number) = (stem[..space], last + 1); // a copy of "coin 1" is "coin 2"
        }

        string free;
        do
        {
            free = Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"{stem} {number++}{extension}"));
        }
        while (Used(free));
        return free;
    }

    /// <summary>Puts a copy beside a file or a folder, with the same import settings and an identity of its own. Returns the copy's path.</summary>
    /// <exception cref="IOException">It could not be copied; nothing of the copy is left.</exception>
    public static string Duplicate(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var folder = Directory.Exists(path);
        var copy = Free(path, folder);
        try
        {
            if (folder)
            {
                CopyFolder(path, copy);
            }
            else
            {
                CopyFile(path, copy);
            }
        }
        catch
        {
            if (folder && Directory.Exists(copy))
            {
                Directory.Delete(copy, recursive: true);
            }

            File.Delete(copy);
            File.Delete(copy + AssetDatabase.MetaExtension);
            throw;
        }

        return copy;
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from).Where(f => !IsMeta(f) && !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
        {
            CopyFile(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (var folder in Directory.EnumerateDirectories(from))
        {
            CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
        }
    }

    private static void CopyFile(string from, string to)
    {
        File.Copy(from, to);
        CopyMeta(from, to, keepIdentity: static _ => false);
    }

    /// <summary>
    /// Copies the import settings beside a file. Two files must not have one identity: the database would give one of them a new one, and
    /// it could be the one that others refer to.
    /// </summary>
    /// <param name="keepIdentity">Whether the copy may have this identity.</param>
    internal static void CopyMeta(string from, string to, Func<Guid, bool> keepIdentity)
    {
        var meta = from + AssetDatabase.MetaExtension;
        if (!File.Exists(meta))
        {
            return;
        }

        JObject document;
        try
        {
            document = BrlsJson.Parse(File.ReadAllText(meta));
        }
        catch (JsonException)
        {
            return; // no settings worth keeping: the copy gets fresh ones
        }

        if (!Guid.TryParse(document["guid"]?.ToString(), out var identity) || identity == Guid.Empty || !keepIdentity(identity))
        {
            document["guid"] = Guid.NewGuid().ToString();
        }

        File.WriteAllText(to + AssetDatabase.MetaExtension, BrlsJson.ToText(document) + "\n");
    }

    /// <summary>
    /// Moves files and folders into <paramref name="folder"/>, each with its metadata. Nothing is ever written over: what cannot go there
    /// stays where it is and is told in <c>Problems</c>.
    /// </summary>
    public static (IReadOnlyList<(string From, string To)> Moved, IReadOnlyList<string> Problems) Move(IEnumerable<string> paths, string folder)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var (moved, problems) = (new List<(string, string)>(), new List<string>());
        foreach (var path in Topmost(paths))
        {
            var name = Path.GetFileName(path);
            var target = Path.Combine(folder, name);
            if (AssetPaths.Comparer.Equals(Path.GetFullPath(target), Path.GetFullPath(path)))
            {
                continue; // it is there already
            }

            if (IsInside(folder, path))
            {
                problems.Add($"'{name}' cannot go into itself.");
            }
            else if (File.Exists(target) || Directory.Exists(target) || File.Exists(target + AssetDatabase.MetaExtension))
            {
                problems.Add($"There is a '{name}' in '{Path.GetFileName(folder)}' already.");
            }
            else
            {
                try
                {
                    MoveOne(path, target);
                    moved.Add((path, target));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problems.Add($"'{name}' stayed where it was: {ex.Message}");
                }
            }
        }

        return (moved, problems);
    }

    private static void MoveOne(string path, string target)
    {
        var (meta, targetMeta) = (path + AssetDatabase.MetaExtension, target + AssetDatabase.MetaExtension);
        if (Directory.Exists(path))
        {
            Directory.Move(path, target);
            return;
        }

        File.Move(path, target);
        try
        {
            if (File.Exists(meta))
            {
                File.Move(meta, targetMeta);
            }
        }
        catch
        {
            File.Move(target, path); // apart they would be a new asset, which nothing refers to
            throw;
        }
    }

    /// <summary>The paths without those that lie in another one of them.</summary>
    public static IReadOnlyList<string> Topmost(IEnumerable<string> paths)
    {
        string[] all = [.. paths.Distinct(AssetPaths.Comparer)];
        return [.. all.Where(p => !all.Any(other => !AssetPaths.Comparer.Equals(other, p) && IsInside(p, other)))];
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or lies in it.</summary>
    public static bool IsInside(string path, string folder)
    {
        static string Plain(string p) => p.Replace('\\', '/').TrimEnd('/') + "/";
        return Plain(path).StartsWith(Plain(folder), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    internal static bool IsMeta(string file) => file.EndsWith(AssetDatabase.MetaExtension, StringComparison.OrdinalIgnoreCase);
}

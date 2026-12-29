// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build;

/// <summary>
/// The sums by which an import tells a file somebody changed from one that is as the package brought it. What changes by itself is left out: line
/// ends (git), and in a <c>.meta</c> the default settings the editor writes there.
/// </summary>
internal sealed class PackageSums
{
    private readonly IReadOnlyList<IAssetImporter> _importers = EngineImporters.All();

    /// <param name="path">Tells a <c>.meta</c> from other files, and which asset it is of.</param>
    /// <param name="content">The file.</param>
    public string Of(string path, byte[] content)
    {
        if (path.EndsWith(AssetDatabase.MetaExtension, StringComparison.OrdinalIgnoreCase) && Meta(path, content) is { } meta)
        {
            content = Encoding.UTF8.GetBytes(meta);
        }
        else if (!content.Contains((byte)0)) // text
        {
            content = [.. content.Where((b, i) => b != '\r' || i + 1 == content.Length || content[i + 1] != '\n')];
        }

        return Convert.ToHexStringLower(SHA256.HashData(content));
    }

    private string? Meta(string path, byte[] content)
    {
        try
        {
            var meta = BrlsJson.Parse(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'));
            meta.Remove("schemaVersion");
            if (meta["settings"] is JObject settings)
            {
                var extension = Path.GetExtension(path[..^AssetDatabase.MetaExtension.Length]);
                var defaults = _importers.FirstOrDefault(i => i.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))?.NormalizeSettings([], []) ?? [];
                foreach (var usual in settings.Properties().Where(p => JToken.DeepEquals(p.Value, defaults[p.Name])).ToList())
                {
                    usual.Remove();
                }

                if (settings.Count == 0)
                {
                    meta.Remove("settings");
                }
            }

            return Sorted(meta).ToString(Formatting.None);
        }
        catch (JsonException)
        {
            return null; // compared as any text; the asset database reports it
        }
    }

    private static JToken Sorted(JToken token) => token switch
    {
        JObject o => new JObject(o.Properties().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => new JProperty(p.Name, Sorted(p.Value)))),
        JArray a => new JArray(a.Select(Sorted)),
        _ => token.DeepClone(),
    };
}

/// <summary>
/// One import's folder in <c>Library/Recovery/Packages</c>: the new files wait there until all of them are written, then they are swapped in and what
/// they replace stays in the folder. Until the import is finished a list says what it does, so one cut short (an error, no power) is taken back.
/// </summary>
internal sealed class PackageImportFolder
{
    private const string ListFile = "import.json";
    private const string Waiting = ".new";

    private readonly string _project;
    private readonly string _folder;
    private readonly Dictionary<string, string?> _files; // the sum of what is written; null: removed

    private PackageImportFolder(string project, string folder, string package, Dictionary<string, string?> files)
    {
        (_project, _folder, Package, _files) = (project, folder, package, files);
    }

    public string Package { get; }

    private static string Root(string project) => Path.Combine(project, "Library", "Recovery", "Packages");

    /// <summary>Writes the new files and copies of what they replace; the project itself is not touched yet.</summary>
    /// <param name="files">Paths relative to the project, with what is written there; null removes the file.</param>
    public static PackageImportFolder Prepare(string project, string package, string version, IReadOnlyDictionary<string, Func<byte[]>?> files, PackageSums sums)
    {
        var name = $"{package}-before-{version}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        var folder = Path.Combine(Root(project), name);
        for (var i = 2; Directory.Exists(folder); i++)
        {
            folder = Path.Combine(Root(project), $"{name}-{i}");
        }

        Directory.CreateDirectory(folder);
        try
        {
            var list = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var (file, read) in files)
            {
                var content = read?.Invoke();
                list[file] = content is null ? null : sums.Of(file, content);
                if (content is not null)
                {
                    File.WriteAllBytes(Room(Path.Combine(folder, Waiting, file)), content);
                }

                var there = Path.Combine(project, file);
                if (File.Exists(there))
                {
                    File.Copy(there, Room(Path.Combine(folder, file)));
                }
            }

            File.WriteAllText(Path.Combine(folder, ListFile + ".tmp"), BrlsJson.ToText(new JObject { ["package"] = package, ["files"] = JObject.FromObject(list) }));
            File.Move(Path.Combine(folder, ListFile + ".tmp"), Path.Combine(folder, ListFile));
            return new PackageImportFolder(project, folder, package, list);
        }
        catch
        {
            Directory.Delete(folder, recursive: true);
            throw;
        }
    }

    public void Swap()
    {
        foreach (var (file, sum) in _files)
        {
            var there = Path.Combine(_project, file);
            if (sum is null)
            {
                File.Delete(there);
            }
            else
            {
                File.Move(Path.Combine(_folder, Waiting, file), Room(there), overwrite: true);
            }
        }
    }

    /// <summary>The import is done: only the files it replaced stay.</summary>
    public void Finish()
    {
        File.Delete(Path.Combine(_folder, ListFile));
        if (Directory.Exists(Path.Combine(_folder, Waiting)))
        {
            Directory.Delete(Path.Combine(_folder, Waiting), recursive: true);
        }

        if (!Directory.EnumerateFileSystemEntries(_folder).Any())
        {
            Directory.Delete(_folder);
        }
    }

    /// <summary>Puts back what <see cref="Swap"/> has done so far. A file that is no longer as the import left it was changed since, and stays.</summary>
    public void TakeBack(PackageSums sums)
    {
        foreach (var (file, sum) in _files)
        {
            var (there, before) = (Path.Combine(_project, file), Path.Combine(_folder, file));
            if (File.Exists(there) ? sum is null || sums.Of(file, File.ReadAllBytes(there)) != sum : !File.Exists(before))
            {
                continue;
            }

            if (File.Exists(before))
            {
                File.Copy(before, Room(there), overwrite: true);
                continue;
            }

            File.Delete(there);
            for (var folder = Path.GetDirectoryName(there)!; folder.Length > _project.Length && !Directory.EnumerateFileSystemEntries(folder).Any(); folder = Path.GetDirectoryName(folder)!)
            {
                Directory.Delete(folder);
            }
        }

        Finish();
    }

    /// <summary>Imports into the project that never finished.</summary>
    public static IReadOnlyList<PackageImportFolder> Unfinished(string project)
    {
        var found = new List<PackageImportFolder>();
        foreach (var list in Directory.Exists(Root(project)) ? Directory.GetFiles(Root(project), ListFile, SearchOption.AllDirectories) : [])
        {
            var json = BrlsJson.Parse(File.ReadAllText(list));
            found.Add(new PackageImportFolder(project, Path.GetDirectoryName(list)!, json.Value<string>("package") ?? "?",
                (json["files"] as JObject ?? []).Properties().Where(p => !Path.IsPathRooted(p.Name) && !p.Name.Contains("..", StringComparison.Ordinal))
                    .ToDictionary(p => p.Name, p => p.Value.Value<string?>(), StringComparer.Ordinal)));
        }

        return found;
    }

    private static string Room(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }
}

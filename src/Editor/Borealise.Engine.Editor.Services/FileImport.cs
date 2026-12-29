// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;

namespace Borealise.Engine.Editor.Services;

/// <summary>What to do with files whose place in the project is taken.</summary>
public enum TakenPlaces
{
    /// <summary>The new ones get a number: "coin 1.png".</summary>
    KeepBoth,

    /// <summary>The old ones go to the trash; whatever refers to them shows the new ones.</summary>
    Replace,

    /// <summary>The new ones are left out.</summary>
    Skip,
}

/// <summary>
/// Files and folders from elsewhere, copied into a folder of the project. First a plan, which touches nothing and tells whose places are
/// taken; then <see cref="Run"/>, which may take a while and needs no thread of its own.
/// </summary>
public sealed class FileImport
{
    /// <summary>One file: where it comes from and where it goes.</summary>
    public readonly record struct Item(string Source, string Target);

    private FileImport(IReadOnlyList<Item> items, IReadOnlyList<string> folders, IReadOnlyList<string> problems) => (Items, Folders, Problems) = (items, folders, problems);

    public IReadOnlyList<Item> Items { get; }

    /// <summary>The folders made for them, empty ones too.</summary>
    public IReadOnlyList<string> Folders { get; }

    /// <summary>What cannot be copied, and why.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>The files whose place is taken: the user has to say what happens to them.</summary>
    public IReadOnlyList<Item> Taken => [.. Items.Where(i => File.Exists(i.Target))];

    /// <param name="sources">Full paths of files and folders.</param>
    /// <param name="folder">The folder of the project they go to.</param>
    public static FileImport Plan(IEnumerable<string> sources, string folder)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        var (items, folders, problems) = (new List<Item>(), new List<string>(), new List<string>());
        var promised = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var target = Path.GetFullPath(folder);
        foreach (var source in ProjectFiles.Topmost(sources.Select(s => Path.TrimEndingDirectorySeparator(Path.GetFullPath(s)))))
        {
            var name = Path.GetFileName(source);
            var to = Path.Combine(target, name);
            if (AssetPaths.Comparer.Equals(Path.GetDirectoryName(source), target))
            {
                problems.Add($"'{name}' is in this folder already.");
            }
            else if (Directory.Exists(source))
            {
                if (ProjectFiles.IsInside(target, source))
                {
                    problems.Add($"'{name}' holds the folder it was dropped on.");
                }
                else
                {
                    Walk(source, to);
                }
            }
            else if (File.Exists(source))
            {
                Add(source, to);
            }
            else
            {
                problems.Add($"'{name}' cannot be read.");
            }
        }

        return new FileImport(items, folders, problems);

        void Walk(string from, string to)
        {
            if (File.Exists(to))
            {
                problems.Add($"There is a file where the folder '{Path.GetFileName(to)}' would go.");
                return;
            }

            folders.Add(to);
            try
            {
                foreach (var file in Directory.EnumerateFiles(from).Where(f => !ProjectFiles.IsMeta(f) && !IsLitter(f)).Order(StringComparer.OrdinalIgnoreCase).ToList())
                {
                    Add(file, Path.Combine(to, Path.GetFileName(file)));
                }

                // Links are not followed: they can lead back up.
                foreach (var inner in new DirectoryInfo(from).EnumerateDirectories().Where(d => d.LinkTarget is null && !d.Name.StartsWith('.')).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList())
                {
                    Walk(inner.FullName, Path.Combine(to, inner.Name));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"'{Path.GetFileName(from)}' cannot be read: {ex.Message}");
            }
        }

        void Add(string from, string to)
        {
            if (ProjectFiles.IsMeta(from))
            {
                return; // goes with its file
            }

            if (Directory.Exists(to))
            {
                problems.Add($"There is a folder where the file '{Path.GetFileName(to)}' would go.");
                return;
            }

            if (promised.Contains(to))
            {
                to = ProjectFiles.Free(to, taken: promised); // two files of one name, from two folders
            }

            promised.Add(to);
            items.Add(new Item(from, to));
        }
    }

    /// <summary>
    /// Copies the files, each beside its place first and then swapped in. One that fails is told and the others go on. Returns the files
    /// that are in the project now.
    /// </summary>
    /// <param name="known">Whether an asset of the project has this identity: then a copied file gets another.</param>
    /// <param name="trash">Where replaced files go on a system without a trash.</param>
    public (IReadOnlyList<string> Copied, IReadOnlyList<string> Problems) Run(TakenPlaces answer, Func<Guid, bool> known, string trash)
    {
        ArgumentNullException.ThrowIfNull(known);
        var (copied, problems) = (new List<string>(), new List<string>());
        var promised = new HashSet<string>(Items.Select(i => i.Target), StringComparer.OrdinalIgnoreCase);
        var identities = new HashSet<Guid>();
        foreach (var folder in Folders)
        {
            Try(folder, () => Directory.CreateDirectory(folder));
        }

        foreach (var (source, planned) in Items)
        {
            var target = planned;
            var taken = File.Exists(target);
            if (taken && answer == TakenPlaces.Skip)
            {
                continue;
            }

            if (taken && answer == TakenPlaces.KeepBoth)
            {
                (target, taken) = (ProjectFiles.Free(target, taken: promised), false);
                promised.Add(target);
            }

            Try(source, () =>
            {
                var temp = target + ".tmp"; // the asset database leaves these out
                try
                {
                    File.Copy(source, temp, overwrite: true);
                    File.SetAttributes(temp, FileAttributes.Normal); // from a read-only disk it would stay read-only
                    if (taken)
                    {
                        Trash.Move([target], trash); // its metadata stays: it is the same asset with another content
                    }
                    else if (!File.Exists(target + AssetDatabase.MetaExtension))
                    {
                        ProjectFiles.CopyMeta(source, target, id => !known(id) && identities.Add(id));
                    }

                    File.Move(temp, target);
                    copied.Add(target);
                }
                finally
                {
                    File.Delete(temp);
                }
            });
        }

        return (copied, problems);

        void Try(string what, Action run)
        {
            try
            {
                run();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"'{Path.GetFileName(what)}' was not copied: {ex.Message}");
            }
        }
    }

    /// <summary>What file managers leave in folders.</summary>
    private static bool IsLitter(string file) =>
        Path.GetFileName(file) is var name && (name.StartsWith('.') || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase) || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase));
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.IO.Compression;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// A browser build as the one file a game site takes: <c>index.html</c> at the root of a ZIP, within what itch.io allows
/// (https://itch.io/docs/creators/html5, read on 2026-12-25).
/// </summary>
public static class WebZip
{
    public const int MostFiles = 1000, LongestPath = 240;
    public const long MostBytes = 500L * 1024 * 1024, BiggestFile = 200L * 1024 * 1024;

    /// <summary>The files that go in, by their path in the ZIP. The packed copies beside them (<c>.br</c>, <c>.gz</c>) are for web servers one sets up oneself.</summary>
    public static IReadOnlyList<(string Entry, string File, long Bytes)> Files(string site)
    {
        ArgumentNullException.ThrowIfNull(site);
        return
        [
            .. Directory.EnumerateFiles(site, "*", SearchOption.AllDirectories)
                .Where(f => Path.GetExtension(f) is not (".br" or ".gz") || !File.Exists(f[..^3]))
                .Select(f => (Path.GetRelativePath(site, f).Replace('\\', '/'), f, new FileInfo(f).Length))
                .OrderBy(f => f.Item1, StringComparer.Ordinal),
        ];
    }

    /// <summary>What itch.io would refuse the files for; empty when it takes them.</summary>
    public static IReadOnlyList<string> Problems(IReadOnlyList<(string Entry, string File, long Bytes)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        List<string> problems = [];
        if (!files.Any(f => f.Entry == "index.html"))
        {
            problems.Add("There is no index.html at the top.");
        }

        if (files.Count > MostFiles)
        {
            problems.Add($"It has {files.Count} files; itch.io takes {MostFiles}.");
        }

        if (files.Sum(f => f.Bytes) is var all && all > MostBytes)
        {
            problems.Add($"It is {Megabytes(all)} unpacked; itch.io takes {Megabytes(MostBytes)}.");
        }

        problems.AddRange(files.Where(f => f.Bytes > BiggestFile).Select(f => $"{f.Entry} is {Megabytes(f.Bytes)}; itch.io takes {Megabytes(BiggestFile)} for one file."));
        problems.AddRange(files.Where(f => f.Entry.Length > LongestPath).Select(f => $"The path of {Path.GetFileName(f.File)} is longer than {LongestPath} characters."));
        return problems;
    }

    /// <summary>Writes the ZIP beside its place and swaps it in, so a cancelled one leaves the last whole one.</summary>
    public static void Write(IReadOnlyList<(string Entry, string File, long Bytes)> files, string zip, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(zip);
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        var part = zip + ".part";
        try
        {
            using (var archive = ZipFile.Open(part, ZipArchiveMode.Create)) // names in UTF-8, as itch.io asks
            {
                foreach (var (entry, file, _) in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
                }
            }

            File.Move(part, zip, overwrite: true);
        }
        finally
        {
            File.Delete(part);
        }
    }

    public static string Megabytes(long bytes) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes / 1048576.0:0.#} MB");
}

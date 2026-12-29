// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Build;

/// <summary>
/// Which engine last opened a project: <c>Settings/EngineVersion.txt</c>, for version control, so that everybody who works on it knows. In a file of
/// its own, for the project file is refused by an engine that does not know something in it.
/// </summary>
public static class ProjectVersion
{
    public const string FileName = "Settings/EngineVersion.txt";

    private const string Release = "release";
    private const long LargestCopied = 512 * 1024;
    private static readonly string[] Skipped = ["Library", "Builds", "bin", "obj", "node_modules"];

    /// <summary>The version in the project; null when none has been written yet, or when what is there is not one.</summary>
    public static Version? Of(string projectDirectory) => Read(projectDirectory).Version;

    /// <summary>
    /// The editor opens the project with <paramref name="engine"/>. Unless it is the one that last did, or surely an older one, the project's scenes,
    /// scripts and settings (files under 512 KB) are first copied to <c>Library/Recovery/Engine-&lt;old version&gt;</c>; then it writes itself down.
    /// An older one changes nothing.
    /// </summary>
    /// <param name="channel">The engine's release channel: written down for every one but <c>release</c>.</param>
    /// <returns>What to tell the user, or null.</returns>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">Likewise.</exception>
    public static string? Open(string projectDirectory, Version engine, string channel = Release)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (engine.Revision <= 0)
        {
            return null; // built from the sources: no number to compare
        }

        var file = Path.Combine(projectDirectory, FileName);
        var (last, lastChannel) = Read(projectDirectory);
        if (last == engine && lastChannel == channel)
        {
            return null;
        }

        if (last is not null && IsOlder(engine, channel, last, lastChannel))
        {
            return $"This project was last opened with engine {last}, which is newer than yours, {engine}. What you save may lose what the newer one added: update the engine.";
        }

        string? said = null;
        if (last is not null || File.Exists(file))
        {
            var copy = Path.Combine(projectDirectory, "Library", "Recovery", $"Engine-{last?.ToString() ?? "unknown"}");
            Copy(new DirectoryInfo(projectDirectory), copy);
            said = last is not null
                ? $"This project was last opened with engine {last} and now goes on with {engine}. Its scenes, scripts and settings as they were are in {copy}."
                : $"{FileName} does not say which engine last opened this project (a git conflict in it?). It now goes on with {engine}. Its scenes, scripts and settings as they were are in {copy}.";
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, channel == Release ? $"{engine}\n" : $"{engine} {channel}\n");
        return said;
    }

    /// <summary>
    /// Whether <paramref name="engine"/> is surely older than <paramref name="last"/>. The second number is a day and a month, so it orders nothing.
    /// The last one counts builds and the third one commits, each only within a channel (an own build counts from 1): when they do not agree, nobody
    /// knows, and that is no.
    /// </summary>
    private static bool IsOlder(Version engine, string channel, Version last, string lastChannel) =>
        channel == lastChannel && engine.Major <= last.Major && engine.Build <= last.Build && engine.Revision <= last.Revision;

    private static (Version? Version, string Channel) Read(string projectDirectory)
    {
        var file = Path.Combine(projectDirectory, FileName);
        var parts = File.Exists(file) ? File.ReadAllText(file).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) : [];
        return parts.Length is 1 or 2 && Version.TryParse(parts[0], out var version) ? (version, parts.Length == 2 ? parts[1] : Release) : (null, Release);
    }

    private static void Copy(DirectoryInfo from, string to)
    {
        foreach (var file in from.EnumerateFiles().Where(f => f.Length <= LargestCopied && f.Extension != ".key" && f.LinkTarget is null))
        {
            Directory.CreateDirectory(to);
            file.CopyTo(Path.Combine(to, file.Name), overwrite: true);
        }

        foreach (var folder in from.EnumerateDirectories().Where(d => d.LinkTarget is null && d.Name[0] != '.' && !Skipped.Contains(d.Name)))
        {
            Copy(folder, Path.Combine(to, folder.Name));
        }
    }
}

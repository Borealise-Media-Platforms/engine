// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.Build;

/// <summary>
/// Which engine last opened a project: <c>Settings/EngineVersion.txt</c>, for version control, so that everybody who works on it knows. In a file of
/// its own, for the project file is refused by an engine that does not know something in it.
/// </summary>
public static class ProjectVersion
{
    public const string FileName = "Settings/EngineVersion.txt";

    private const long LargestCopied = 512 * 1024;
    private static readonly string[] Skipped = ["Library", "Builds", "bin", "obj", "node_modules"];

    /// <summary>The version in the project; null when none has been written yet.</summary>
    public static Version? Of(string projectDirectory)
    {
        var file = Path.Combine(projectDirectory, FileName);
        return File.Exists(file) && Version.TryParse(File.ReadAllText(file).Trim(), out var version) ? version : null;
    }

    /// <summary>
    /// The editor opens the project with <paramref name="engine"/>. A newer engine than the last one first copies the project's scenes, scripts and
    /// settings (files under 512 KB) to <c>Library/Recovery/Engine-&lt;old version&gt;</c>, then writes itself down. An older one changes nothing.
    /// </summary>
    /// <returns>What to tell the user, or null.</returns>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">Likewise.</exception>
    public static string? Open(string projectDirectory, Version engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (engine.Revision <= 0)
        {
            return null; // built from the sources: no number to compare
        }

        var last = Of(projectDirectory);
        if (last is not null && last.Revision > engine.Revision)
        {
            return $"This project was last opened with engine {last}, which is newer than yours, {engine}. What you save may lose what the newer one added: update the engine.";
        }

        if (last == engine)
        {
            return null;
        }

        string? said = null;
        if (last is not null)
        {
            var copy = Path.Combine(projectDirectory, "Library", "Recovery", $"Engine-{last}");
            Copy(new DirectoryInfo(projectDirectory), copy);
            said = $"This project was last opened with engine {last} and now goes on with {engine}. Its scenes, scripts and settings as they were are in {copy}.";
        }

        var file = Path.Combine(projectDirectory, FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"{engine}\n");
        return said;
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

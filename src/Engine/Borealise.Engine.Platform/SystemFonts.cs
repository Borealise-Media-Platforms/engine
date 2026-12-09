// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Platform;

/// <summary>
/// The system's fonts for the debug UI and the editor: Segoe UI and Consolas on Windows, otherwise the first of the
/// common Linux families found (DejaVu, Noto, Liberation, Ubuntu, Cantarell). Null when none is installed: the
/// debug UI then uses its built-in font.
/// </summary>
public static class SystemFonts
{
    private static readonly string[] LinuxFolders = ["/usr/share/fonts", "/usr/local/share/fonts", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/fonts")];

    /// <summary>A proportional font for text.</summary>
    public static string? Text { get; } = Find("segoeui.ttf", ["DejaVuSans.ttf", "NotoSans-Regular.ttf", "LiberationSans-Regular.ttf", "Ubuntu-R.ttf", "Cantarell-Regular.ttf"]);

    /// <summary>A monospaced font for code.</summary>
    public static string? Monospace { get; } = Find("consola.ttf", ["DejaVuSansMono.ttf", "NotoSansMono-Regular.ttf", "LiberationMono-Regular.ttf", "UbuntuMono-R.ttf"]);

    /// <summary>The Windows font if on Windows, else the first of <paramref name="linux"/> under the usual font folders.</summary>
    public static string? Find(string windows, IReadOnlyList<string> linux)
    {
        ArgumentNullException.ThrowIfNull(linux);
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), windows);
            return File.Exists(path) ? path : null;
        }

        var folders = LinuxFolders.Where(Directory.Exists).ToArray();
        foreach (var name in linux)
        {
            foreach (var folder in folders)
            {
                // Distributions file fonts in different subfolders (truetype/dejavu, TTF, noto, ...): search them all.
                if (Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories).FirstOrDefault() is { } found)
                {
                    return found;
                }
            }
        }

        return null;
    }
}

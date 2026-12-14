// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// Ships FFmpeg's libraries with a game that enables <c>watch.ffmpeg</c>: they are not in the repository (about 130 MB per
/// platform), so <c>scripts/Fetch-FFmpeg.ps1</c> puts them in the engine's <c>Dependencies/Native/FFmpeg/&lt;target&gt;</c>
/// and this copies that folder into the staged game's <c>Dependencies/Native/FFmpeg</c>, where the backend loads them.
/// </summary>
public static class FfmpegNatives
{
    /// <summary>The module that needs the libraries.</summary>
    public const string Module = "watch.ffmpeg";

    /// <summary>Where the fetched builds live in the engine tree.</summary>
    public const string SourceFolder = "Dependencies/Native/FFmpeg";

    /// <summary>Where the game loads them from (beside itself).</summary>
    public const string GameFolder = GamePackage.NativeFolder + "/FFmpeg";

    /// <summary>A folder of fetched builds to use instead (<c>&lt;folder&gt;/&lt;target&gt;</c>), for a build machine that keeps them outside the checkout.</summary>
    public const string FolderVariable = "BRLS_FFMPEG_LIBS";

    /// <summary>Copies the target's libraries into the staged game; a build of the module without them still runs, silently.</summary>
    public static void Stage(string engineRoot, string target, IEnumerable<string> modules, string packageDirectory, ICollection<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(engineRoot);
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentNullException.ThrowIfNull(packageDirectory);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (!modules.Contains(Module))
        {
            return;
        }

        var root = Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder ? folder : Path.Combine(engineRoot, SourceFolder);
        var source = Path.Combine(root, target);
        if (!Directory.Exists(source))
        {
            diagnostics.Add(BuildDiagnostic.Warning("BRLB410",
                $"The {Module} module is on but FFmpeg's libraries are not in {source}: the game is built without video decoding. Run scripts/Fetch-FFmpeg.ps1 -Target {SourceFolder}, or point {FolderVariable} at the fetched builds.", source));
            return;
        }

        var destination = Path.Combine(packageDirectory, GameFolder);
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }
    }
}

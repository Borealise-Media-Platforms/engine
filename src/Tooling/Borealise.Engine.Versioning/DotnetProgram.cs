// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using System.Globalization;

namespace Borealise.Engine.Versioning;

/// <summary>
/// Where the .NET SDK's <c>dotnet</c> is. A program started from a desktop menu does not have the PATH a terminal has, and
/// Microsoft's install script puts the SDK in the user's folder without touching PATH: so that folder is looked at too, and
/// the first <c>dotnet</c> with a recent enough SDK beside it is taken, not simply the first one.
/// </summary>
public static class DotnetProgram
{
    private const int NeededSdk = 10;

    private static readonly Lazy<string> Found = new(() => Find(Folders(Environment.GetEnvironmentVariable), NeededSdk));

    /// <summary>The program to start; just "dotnet" when there is none, so that starting it says so.</summary>
    public static string Path => Found.Value;

    /// <summary>The first dotnet with an SDK of <paramref name="major"/> or later, else the first dotnet at all.</summary>
    public static string Find(IEnumerable<string> folders, int major)
    {
        ArgumentNullException.ThrowIfNull(folders);
        var name = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        List<string> programs = [.. folders.Where(System.IO.Path.IsPathFullyQualified).Select(f => System.IO.Path.Combine(f, name)).Where(File.Exists)];
        return programs.Find(p => HasSdk(p, major)) ?? programs.FirstOrDefault() ?? "dotnet";
    }

    /// <summary>Where to look, in order: PATH, DOTNET_ROOT, and where installers put it.</summary>
    public static IEnumerable<string> Folders(Func<string, string?> env)
    {
        ArgumentNullException.ThrowIfNull(env);
        foreach (var folder in (env("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return folder.Trim('"');
        }

        if (env("DOTNET_ROOT") is { Length: > 0 } root)
        {
            yield return root;
        }

        if (OperatingSystem.IsWindows())
        {
            yield return System.IO.Path.Combine(env("LOCALAPPDATA") ?? "", "Microsoft", "dotnet");
            yield return System.IO.Path.Combine(env("ProgramFiles") ?? "", "dotnet");
        }
        else
        {
            yield return System.IO.Path.Combine(env("HOME") ?? "", ".dotnet");
            yield return "/usr/share/dotnet";
            yield return "/usr/lib/dotnet";
        }
    }

    private static bool HasSdk(string program, int major)
    {
        try
        {
            var real = File.ResolveLinkTarget(program, returnFinalTarget: true)?.FullName ?? program; // /usr/bin/dotnet is a link
            var sdk = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(real)!, "sdk");
            return Directory.Exists(sdk) && Directory.EnumerateDirectories(sdk).Any(d =>
                int.TryParse(System.IO.Path.GetFileName(d).Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var found) && found >= major);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // a folder that cannot be read has nothing for us
        }
    }
}

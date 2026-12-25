// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Versioning;

namespace Borealise.Engine.Build;

/// <summary>
/// Finds the engine that tooling builds games with: <c>BRLS_ENGINE_ROOT</c>, or the first parent of the running tool
/// that is either the engine's source tree (<c>Borealise.Engine.sln</c>) or an installed engine, a release without sources
/// (<c>Engine/version.json</c>; see <c>scripts/Package-Release.ps1</c> and docs/build-system/building.md). An installed
/// engine builds games from prebuilt parts: the engine as NuGet packages (<c>Engine/Packages</c>), the game host's
/// startup project, and the crash handler and browser host as finished executables.
/// </summary>
public static class EngineLocation
{
    public const string EnvironmentVariable = "BRLS_ENGINE_ROOT";
    private const string SourceMarker = "Borealise.Engine.sln";
    private const string InstalledFolder = "Engine";

    /// <exception cref="DirectoryNotFoundException">No engine was found.</exception>
    public static string FindRoot()
    {
        if (Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } configured)
        {
            return IsEngine(configured)
                ? Path.GetFullPath(configured)
                : throw new DirectoryNotFoundException($"{EnvironmentVariable}='{configured}' contains neither {SourceMarker} nor an installed engine ({InstalledFolder}/{VersionSession.MetadataFile}).");
        }

        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (IsEngine(directory.FullName))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException($"Borealise.Engine not found above '{AppContext.BaseDirectory}'; set {EnvironmentVariable}.");
    }

    private static bool IsEngine(string directory) => File.Exists(Path.Combine(directory, SourceMarker)) || IsInstalled(directory);

    /// <summary>True for an installed engine (prebuilt, no sources); false for the source tree.</summary>
    public static bool IsInstalled(string root) => !File.Exists(Path.Combine(root, SourceMarker)) && File.Exists(Path.Combine(root, InstalledFolder, VersionSession.MetadataFile));

    /// <summary>The version an installed engine was built as (its <c>Engine/version.json</c>); null for the source tree.</summary>
    public static EngineBuildInfo? InstalledVersion(string root) => IsInstalled(root) ? VersionSession.Read(Path.Combine(root, InstalledFolder)) : null;

    public static string GameHostProject(string root) => IsInstalled(root)
        ? Path.Combine(root, InstalledFolder, "GameHost", "Borealise.Engine.GameHost.csproj")
        : Path.Combine(root, "src", "Engine", "Borealise.Engine.GameHost", "Borealise.Engine.GameHost.csproj");

    /// <summary>Windows libraries for exported games that need no C++ runtime of Microsoft's (<c>README.md</c> there).</summary>
    public static string WindowsLibraries(string root) => Path.Combine(Path.GetDirectoryName(GameHostProject(root))!, "Native", "win-x64");

    public static string AndroidHostProject(string root) => IsInstalled(root)
        ? Path.Combine(root, InstalledFolder, "GameHost.Android", "Borealise.Engine.GameHost.Android.csproj")
        : Path.Combine(root, "src", "Engine", "Borealise.Engine.GameHost.Android", "Borealise.Engine.GameHost.Android.csproj");

    public static string WebHostProject(string root) => IsInstalled(root)
        ? Path.Combine(root, InstalledFolder, "WebHost", "Borealise.Engine.WebHost.csproj")
        : Path.Combine(root, "src", "Engine", "Borealise.Engine.WebHost", "Borealise.Engine.WebHost.csproj");

    public static string CrashHandlerProject(string root) => Path.Combine(root, "src", "Engine", "Borealise.Engine.CrashHandler", "Borealise.Engine.CrashHandler.csproj");

    public static string BrowserHostProject(string root) => Path.Combine(root, "src", "Engine", "Borealise.Engine.Browser.Host", "Borealise.Engine.Browser.Host.csproj");

    /// <summary>An installed engine's published crash handler: framework-dependent (JIT games) or ahead-of-time compiled.</summary>
    public static string PrebuiltCrashHandler(string root, bool aot) => Path.Combine(root, InstalledFolder, "CrashHandler", aot ? "aot" : "jit");

    /// <summary>An installed engine's published browser host (with a private runtime for AOT games, which have none).</summary>
    public static string PrebuiltBrowserHost(string root) => Path.Combine(root, InstalledFolder, "BrowserHost");

    public static string EditorProject(string root) => Path.Combine(root, "src", "Editor", "Borealise.Engine.Editor", "Borealise.Engine.Editor.csproj");

    /// <summary>An installed engine's editor executable.</summary>
    public static string EditorExecutable(string root) => Path.Combine(root, "Editor", OperatingSystem.IsWindows() ? "Borealise.Engine.Editor.exe" : "Borealise.Engine.Editor");

    /// <summary>The local NuGet feed of an installed engine (engine packages and Borealise.Engine.Sdk).</summary>
    public static string PackagesDirectory(string root) => Path.Combine(root, InstalledFolder, "Packages");

    public static string TemplatesDirectory(string root) => Path.Combine(root, "templates");
}

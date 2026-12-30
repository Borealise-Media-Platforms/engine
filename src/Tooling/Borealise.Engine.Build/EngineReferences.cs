// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Security;
using System.Text.RegularExpressions;

namespace Borealise.Engine.Build;

/// <summary>
/// Where a game's C# projects find the engine: <c>Library/Engine.props</c>, written on each computer by whatever engine opens or builds the
/// project. The projects themselves say only <c>$(BrlsEngineRoot)</c> and <c>$(BrlsEngineVersion)</c>, so they are the same for everybody
/// and stay right after an engine update. Projects of older engines have the path of one computer in them: they are changed once.
/// </summary>
public static partial class EngineReferences
{
    public const string PropsFile = "Library/Engine.props";

    /// <summary>What editor code is compiled against, next to the engine's sources; <see cref="ExtensionsInstalled"/> with an installed one. A project has both.</summary>
    public const string ExtensionsFromSource = """<ProjectReference Condition="Exists('$(BrlsEngineRoot)/Borealise.Engine.sln')" Include="$(BrlsEngineRoot)/src/Editor/Borealise.Engine.Editor.Extensions/Borealise.Engine.Editor.Extensions.csproj" Private="false" />""";

    /// <summary>The same with an installed engine, whose editor keeps its libraries in a folder of their own.</summary>
    public const string ExtensionsInstalled = """<Reference Condition="!Exists('$(BrlsEngineRoot)/Borealise.Engine.sln')" Include="Borealise.Engine.Editor.Extensions" HintPath="$(BrlsEngineRoot)/Editor/Dependencies/Managed/Borealise.Engine.Editor.Extensions.dll" Private="false" />""";

    /// <summary>Where an installed engine's packages are. Editor code needs it too: it brings along what the game's scripts reference.</summary>
    private const string PackagesSource = """<RestoreAdditionalProjectSources Condition="!Exists('$(BrlsEngineRoot)/Borealise.Engine.sln')">$(BrlsEngineRoot)/Engine/Packages</RestoreAdditionalProjectSources>""";

    /// <summary>
    /// Writes the props and, for projects made by an older engine, puts them in place of the path and version (the old file goes to
    /// <c>Library/Recovery/Before</c>). Does nothing without an engine around, or where files cannot be written: the build then says what is wrong.
    /// </summary>
    public static void Follow(string projectDirectory, params ReadOnlySpan<string> projectFiles)
    {
        try
        {
            var engine = EngineLocation.FindRoot();
            Write(projectDirectory, engine);
            foreach (var file in projectFiles)
            {
                if (File.Exists(file))
                {
                    Change(projectDirectory, file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Includes DirectoryNotFoundException: no engine here.
        }
    }

    /// <summary>
    /// The project takes any version of the engine (<c>1.*</c>) and NuGet still holds the one of before an update. It keeps that until it is told
    /// to look again, and the scripts, compiled for the old engine, would miss its methods in the new one.
    /// </summary>
    /// <param name="version">Of the engine's packages now; null when they are not packages.</param>
    public static bool HoldsAnother(string projectFile, string? version)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectFile);
        var assets = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(projectFile))!, "obj", "project.assets.json");
        return version is { Length: > 0 } && File.Exists(projectFile) && File.Exists(assets) && AnyVersion().IsMatch(File.ReadAllText(projectFile))
            && HeldVersion().Match(File.ReadAllText(assets)) is { Success: true } held && !string.Equals(held.Groups["version"].Value, version, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"Include=""Borealise\.Engine\.Sdk""[^>]*Version=""[^""]*\*")]
    private static partial Regex AnyVersion();

    [GeneratedRegex(@"""Borealise\.Engine\.Sdk/(?<version>[^""]+)""")]
    private static partial Regex HeldVersion();

    /// <exception cref="IOException">The file cannot be written.</exception>
    public static void Write(string projectDirectory, string engineRoot)
    {
        var root = Path.GetFullPath(engineRoot).Replace('\\', '/').TrimEnd('/');
        var text = $"""
            <Project>
              <!-- Written by the engine that last opened or built this project on this computer. Not for version control. -->
              <PropertyGroup>
                <BrlsEngineRoot>{SecurityElement.Escape(root)}</BrlsEngineRoot>
                <BrlsEngineVersion>{EngineLocation.InstalledVersion(engineRoot)?.PackageVersion}</BrlsEngineVersion>
                <!-- NuGet packages the scripts use go beside them, where the engine loads them from. -->
                <CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
              </PropertyGroup>
            </Project>

            """;
        var file = Path.Combine(projectDirectory, PropsFile);
        if (!File.Exists(file) || File.ReadAllText(file) != text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            Swap(file, text);
        }
    }

    private static void Change(string projectDirectory, string file)
    {
        var old = File.ReadAllText(file);
        if (OneWayToExtensions().IsMatch(old) && old.Contains("Engine.props", StringComparison.Ordinal))
        {
            Keep(projectDirectory, file);
            old = BothWays(old);
            Swap(file, old);
        }

        if (old.Contains(ExtensionsInstalled, StringComparison.Ordinal) && !old.Contains("RestoreAdditionalProjectSources", StringComparison.Ordinal))
        {
            Keep(projectDirectory, file);
            old = WithPackages(old);
            Swap(file, old);
        }

        var roots = EngineRoot().Matches(old).Select(m => m.Groups["root"].Value).Where(IsOfOneComputer).Distinct(StringComparer.Ordinal).ToList();
        if (roots.Count == 0)
        {
            return; // it finds the engine in a way of its own: its version is its own matter too
        }

        var text = SdkVersion().Replace(old, "$1$(BrlsEngineVersion)$2");
        foreach (var root in roots)
        {
            text = text.Replace(root, "$(BrlsEngineRoot)", StringComparison.Ordinal);
        }

        if (text.Contains("Engine.props", StringComparison.Ordinal))
        {
            return;
        }

        var props = Path.GetRelativePath(Path.GetDirectoryName(file)!, Path.Combine(projectDirectory, PropsFile)).Replace('\\', '/');
        text = WithPackages(BothWays(text));
        text = ProjectTag().Replace(text, $"$0\n  <Import Project=\"{props}\" Condition=\"Exists('{props}')\" />", 1);
        Keep(projectDirectory, file);
        Swap(file, text);
    }

    /// <summary>
    /// Editor projects of older engines know only the kind of engine they were made with, and look for an installed one's file where it is not. They
    /// get both ways, so they build with either.
    /// </summary>
    private static string BothWays(string text) =>
        OneWayToExtensions().Replace(text, m => m.Groups["indent"].Value + ExtensionsFromSource + "\n" + m.Groups["indent"].Value + ExtensionsInstalled);

    /// <summary>Before the first group of items, so after the import of the props that say where the engine is.</summary>
    private static string WithPackages(string text)
    {
        var at = text.IndexOf("<ItemGroup", StringComparison.Ordinal);
        return at < 0 || !text.Contains(ExtensionsInstalled, StringComparison.Ordinal) || text.Contains("RestoreAdditionalProjectSources", StringComparison.Ordinal)
            ? text
            : text.Insert(at, $"<PropertyGroup>\n    {PackagesSource}\n  </PropertyGroup>\n  ");
    }

    private static void Keep(string projectDirectory, string file)
    {
        var copy = Path.Combine(projectDirectory, "Library", "Recovery", "Before", Path.GetRelativePath(projectDirectory, file));
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(file, copy, overwrite: true);
    }

    private static bool IsOfOneComputer(string root) => root.StartsWith('/') || (root.Length > 1 && root[1] == ':') || root.StartsWith("\\\\", StringComparison.Ordinal);

    private static void Swap(string file, string text)
    {
        File.WriteAllText(file + ".tmp", text);
        File.Move(file + ".tmp", file, overwrite: true);
    }

    [GeneratedRegex("""(?:(?<=>)|(?<=["']))(?<root>[^"'<>$]+?)[/\\](?:Engine/Packages(?=<)|src[/\\]Sdk[/\\]GameplayReferences\.props(?=["'])|(?:src[/\\])?Editor[/\\]Borealise\.Engine\.Editor\.Extensions[^"']*(?=["']))""")]
    private static partial Regex EngineRoot();

    [GeneratedRegex("""(?<indent>[ \t]*)<(?:Project)?Reference\s+Include="\$\(BrlsEngineRoot\)[/\\](?:src[/\\])?Editor[/\\]Borealise\.Engine\.Editor\.Extensions[^">]*"[^>]*/>""")]
    private static partial Regex OneWayToExtensions();

    [GeneratedRegex("""(<PackageReference\s+Include="Borealise\.Engine\.Sdk"\s+Version=")[^"$]*(")""")]
    private static partial Regex SdkVersion();

    [GeneratedRegex("""<Project\b[^>]*>""")]
    private static partial Regex ProjectTag();
}

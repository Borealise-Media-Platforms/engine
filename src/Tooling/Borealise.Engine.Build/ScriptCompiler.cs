// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

public sealed record ScriptBuildResult(bool Succeeded, string? AssemblyPath, IReadOnlyList<ScriptDiagnostic> Diagnostics, string Output, TimeSpan Duration)
{
    public IEnumerable<ScriptDiagnostic> Errors => Diagnostics.Where(d => d.Severity == ScriptDiagnosticSeverity.Error);
}

/// <summary>The game's C# scripts project as configured in the .brlsproj (<c>"scripts": { "project": ... }</c>).</summary>
public sealed partial class ScriptProject
{
    private ScriptProject(string projectFile, string outputDirectory, string? gameProjectFile = null)
    {
        ProjectFile = projectFile;
        OutputDirectory = outputDirectory;
        AssemblyName = ReadAssemblyName(gameProjectFile ?? projectFile);
        if (gameProjectFile is not null)
        {
            EditorAssemblyName = ReadAssemblyName(projectFile);
            SourceDirectories = [SourceDirectory, Path.GetDirectoryName(gameProjectFile)!];
        }
        else
        {
            SourceDirectories = [SourceDirectory];
        }
    }

    public string ProjectFile { get; }

    public string SourceDirectory => Path.GetDirectoryName(ProjectFile)!;

    /// <summary><c>Library/ScriptAssemblies</c>: build output, never committed.</summary>
    public string OutputDirectory { get; }

    /// <summary>The game code's assembly (also for <see cref="ForEditor"/>: the editor extensions build it with theirs).</summary>
    public string AssemblyName { get; }

    public string AssemblyPath => Path.Combine(OutputDirectory, AssemblyName + ".dll");

    /// <summary>The editor extensions' assembly (<see cref="ForEditor"/>), loaded next to the game code; null otherwise.</summary>
    public string? EditorAssemblyName { get; }

    /// <summary>Every folder whose sources go into the build (the editor project's and the game scripts').</summary>
    public IReadOnlyList<string> SourceDirectories { get; }

    private string StampFile => Path.Combine(OutputDirectory, ".sourcestamp");

    /// <summary>
    /// What NuGet looks at before a build, as one text; as long as it stays the same there is no need to ask it again. Null when that cannot be
    /// told from the project's own files: it builds other projects along, such as an engine from its sources.
    /// </summary>
    public string? ComputeRestoreStamp()
    {
        var projects = SourceDirectories.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f).ToUpperInvariant() is ".CSPROJ" or ".PROPS" or ".TARGETS" && !IsUnder(d, f, "bin") && !IsUnder(d, f, "obj"))).Distinct().Order(StringComparer.Ordinal).ToList();
        var files = new List<string>(projects) { Path.Combine(Path.GetDirectoryName(Path.GetFullPath(OutputDirectory))!, "Engine.props") };
        for (var folder = new DirectoryInfo(SourceDirectory); folder is not null; folder = folder.Parent)
        {
            files.AddRange(RestoreFiles.Select(name => Path.Combine(folder.FullName, name)));
        }

        var known = projects.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var builder = new StringBuilder();
        foreach (var file in files.Where(File.Exists))
        {
            var text = File.ReadAllText(file);
            if (text.Contains("Borealise.Engine.sln", StringComparison.Ordinal) && EngineFromSource())
            {
                return null;
            }

            foreach (System.Text.RegularExpressions.Match reference in ReferencedProject().Matches(text))
            {
                var path = reference.Groups["path"].Value;
                if (path.Contains('$') || path.Contains('*') || !known.Contains(Path.GetFullPath(path.Replace('\\', '/'), Path.GetDirectoryName(Path.GetFullPath(file))!)))
                {
                    return null;
                }
            }

            builder.Append(file).Append('\n').Append(text).Append('\n');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static readonly string[] RestoreFiles = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "NuGet.config", "NuGet.Config", "global.json"];

    private string RestoreStampFile => Path.Combine(OutputDirectory, ".restorestamp");

    /// <summary>The last build that worked had these packages, and NuGet's list of them is still there.</summary>
    public bool IsRestored(string? stamp) =>
        stamp is not null && File.Exists(RestoreStampFile) && File.ReadAllText(RestoreStampFile) == stamp
        && SourceDirectories.All(d => File.Exists(Path.Combine(d, "obj", "project.assets.json")));

    internal void WriteRestoreStamp(string? stamp) => File.WriteAllText(RestoreStampFile, stamp ?? "");

    private static bool EngineFromSource()
    {
        try
        {
            return EngineLocation.InstalledVersion(EngineLocation.FindRoot()) is null;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex("""<ProjectReference\s[^>]*Include="(?<path>[^"]*)""")]
    private static partial System.Text.RegularExpressions.Regex ReferencedProject();

    /// <summary>Null when the project has no C# scripts.</summary>
    /// <exception cref="FileNotFoundException">The configured project file does not exist.</exception>
    public static ScriptProject? For(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.Scripts?.Project is not { Length: > 0 } relative)
        {
            return null;
        }

        var file = project.ResolveProjectFile(relative);
        EngineReferences.Follow(project.RootDirectory, file);
        return File.Exists(file)
            ? new ScriptProject(file, Path.Combine(project.RootDirectory, "Library", "ScriptAssemblies"))
            : throw new FileNotFoundException($"Scripts project '{relative}' not found.", file);
    }

    /// <summary>
    /// What the editor builds: the editor extensions' project (<c>scripts.editorProject</c>), which references the game
    /// scripts and so builds both into <c>Library/EditorAssemblies</c>; null when the project has none. Exports and the
    /// Player use <see cref="For"/>, so extensions never ship.
    /// </summary>
    /// <exception cref="FileNotFoundException">A configured project file does not exist.</exception>
    public static ScriptProject? ForEditor(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.Scripts?.EditorProject is not { Length: > 0 } relative || For(project) is not { } game)
        {
            return null;
        }

        var file = project.ResolveProjectFile(relative);
        EngineReferences.Follow(project.RootDirectory, file);
        return File.Exists(file)
            ? new ScriptProject(file, Path.Combine(project.RootDirectory, "Library", "EditorAssemblies"), game.ProjectFile)
            : throw new FileNotFoundException($"Editor project '{relative}' not found.", file);
    }

    /// <summary>The C# project of DLC <paramref name="dlc"/> (<c>content.dlcCode</c>); null when the DLC has no code.</summary>
    /// <exception cref="FileNotFoundException">The configured project file does not exist.</exception>
    public static ScriptProject? ForDlc(GameProject project, string dlc)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.Content.DlcCode.GetValueOrDefault(dlc) is not { Length: > 0 } relative)
        {
            return null;
        }

        var file = project.ResolveProjectFile(relative);
        EngineReferences.Follow(project.RootDirectory, file);
        return File.Exists(file)
            ? new ScriptProject(file, Path.Combine(project.RootDirectory, "Library", "DlcAssemblies", dlc))
            : throw new FileNotFoundException($"Code project '{relative}' of DLC '{dlc}' not found.", file);
    }

    /// <summary>
    /// Fingerprint of every source input (paths, sizes, timestamps of .cs/.csproj/.props/.targets; bin and obj excluded)
    /// and of the engine build the scripts compile against: a script assembly built against an older engine (for example
    /// before a component moved to another assembly) would fail to load.
    /// </summary>
    public string ComputeSourceStamp()
    {
        var builder = new StringBuilder();
        foreach (var engine in EngineAssemblies.Value)
        {
            builder.Append(CultureInfo.InvariantCulture, $"engine:{engine}\n");
        }

        foreach (var directory in SourceDirectories.Where(Directory.Exists))
        {
            var files = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Where(f => Path.GetExtension(f).ToUpperInvariant() is ".CS" or ".CSPROJ" or ".PROPS" or ".TARGETS")
                .Where(f => !IsUnder(directory, f, "bin") && !IsUnder(directory, f, "obj"))
                .Order(StringComparer.Ordinal);
            foreach (var file in files)
            {
                var info = new FileInfo(file);
                if (!info.Exists)
                {
                    continue; // gone since it was listed: git, or an editor that saves through another file
                }

                builder.Append(CultureInfo.InvariantCulture, $"{Path.GetRelativePath(SourceDirectory, file)}|{info.Length}|{info.LastWriteTimeUtc.Ticks}\n");
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    // Module version ids of the engine assemblies next to the host (what scripts compile against), read from the files
    // without loading them: a host of one profile never loads the other profile's assemblies just to check a stamp.
    private static readonly Lazy<IReadOnlyList<string>> EngineAssemblies = new(() =>
    {
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "Borealise.Engine.*.dll").Order(StringComparer.Ordinal))
        {
            using var stream = File.OpenRead(file);
            using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
            if (pe.HasMetadata)
            {
                var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
                found.Add($"{Path.GetFileNameWithoutExtension(file)}:{metadata.GetGuid(metadata.GetModuleDefinition().Mvid)}");
            }
        }

        return found;
    });

    /// <summary>True if the last successful build used exactly the current sources.</summary>
    public bool IsBuildUpToDate() =>
        File.Exists(AssemblyPath) && (EditorAssemblyName is null || File.Exists(Path.Combine(OutputDirectory, EditorAssemblyName + ".dll")))
        && File.Exists(StampFile) && File.ReadAllText(StampFile) == ComputeSourceStamp();

    internal void WriteStamp(string stamp) => File.WriteAllText(StampFile, stamp);

    private static bool IsUnder(string directory, string file, string folder) =>
        Path.GetRelativePath(directory, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Contains(folder, StringComparer.OrdinalIgnoreCase);

    private static string ReadAssemblyName(string projectFile)
    {
        try
        {
            return XDocument.Load(projectFile).Descendants("AssemblyName").Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0)
                ?? Path.GetFileNameWithoutExtension(projectFile);
        }
        catch (System.Xml.XmlException)
        {
            return Path.GetFileNameWithoutExtension(projectFile); // a merge conflict in it, say: the build names the line
        }
    }
}

/// <summary>
/// Compiles game scripts by running <c>dotnet build</c> (requires the .NET SDK, so this is development tooling).
/// Note: building a project runs its MSBuild logic, so opening an untrusted project runs untrusted code, as in any IDE.
/// </summary>
public static partial class ScriptCompiler
{
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Development build (Debug) into <see cref="ScriptProject.OutputDirectory"/>; records the source stamp on success.</summary>
    public static Task<ScriptBuildResult> BuildAsync(ScriptProject project, CancellationToken cancellationToken = default) => BuildAsync(project, afterInterrupted: false, cancellationToken);

    /// <summary>The same, after a build that was perhaps stopped halfway.</summary>
    /// <param name="afterInterrupted">It was: what it left behind is not taken for finished.</param>
    public static Task<ScriptBuildResult> BuildAsync(ScriptProject project, bool afterInterrupted, CancellationToken cancellationToken = default) =>
        BuildAsync(project, "Debug", project?.OutputDirectory!, target: null, afterInterrupted, cancellationToken);

    /// <summary>Builds the scripts with <paramref name="configuration"/> into <paramref name="outputDirectory"/>.</summary>
    public static Task<ScriptBuildResult> BuildAsync(ScriptProject project, string configuration, string outputDirectory, CancellationToken cancellationToken = default) =>
        BuildAsync(project, configuration, outputDirectory, target: null, cancellationToken);

    /// <summary>Builds the scripts for an export's <paramref name="target"/>, passed as BrlsTarget as the packager does: code a
    /// project compiles only for some targets is then left out of the build the module check and scene validation read.</summary>
    public static Task<ScriptBuildResult> BuildAsync(ScriptProject project, string configuration, string outputDirectory, string? target, CancellationToken cancellationToken = default) =>
        BuildAsync(project, configuration, outputDirectory, target, afterInterrupted: false, cancellationToken);

    private static async Task<ScriptBuildResult> BuildAsync(ScriptProject project, string configuration, string outputDirectory, string? target, bool afterInterrupted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrEmpty(outputDirectory);
        var development = Path.GetFullPath(outputDirectory) == Path.GetFullPath(project.OutputDirectory);
        var stamp = development ? project.ComputeSourceStamp() : null; // taken before building: edits made during the build trigger another one
        // An export builds into one folder per project and configuration, then copies: -o reaches every referenced
        // project, so a different folder for each build profile changed their references and recompiled the engine
        // each time instead of reusing what the last build compiled.
        var buildDirectory = development ? outputDirectory : SharedOutput(project, configuration, target);
        Directory.CreateDirectory(outputDirectory);
        Directory.CreateDirectory(buildDirectory);

        string[] arguments = ["build", project.ProjectFile, "-c", configuration, "-o", buildDirectory, "-nologo", "-v:q", "-clp:NoSummary;ForceNoAlign", "-p:GenerateFullPaths=true"];
        if (EngineReferences.HoldsAnother(project.ProjectFile, InstalledPackages()))
        {
            arguments = [.. arguments, "--force"];
        }

        if (afterInterrupted)
        {
            arguments = [.. arguments, "--no-incremental"];
        }

        if (target is { Length: > 0 })
        {
            arguments = [.. arguments, $"-p:BrlsTarget={target}"];
        }

        // Asking NuGet takes a third of a build in which one line has changed.
        var restore = development ? project.ComputeRestoreStamp() : null;
        var restored = project.IsRestored(restore) && !arguments.Contains("--force");
        var result = await DotnetCli.RunAsync(restored ? [.. arguments, "--no-restore"] : arguments, project.SourceDirectory, Timeout, cancellationToken).ConfigureAwait(false);
        if (restored && result.ExitCode != 0 && !ParseDiagnostics(result.Output).Any(d => d.Severity == ScriptDiagnosticSeverity.Error && d.Code.StartsWith("CS", StringComparison.Ordinal)))
        {
            // Not the scripts' fault: a package was deleted, or the SDK is another one. Forced, or NuGet too says that nothing has changed.
            var spent = result.Duration;
            result = await DotnetCli.RunAsync([.. arguments, "--force"], project.SourceDirectory, Timeout, cancellationToken).ConfigureAwait(false);
            result = result with { Duration = result.Duration + spent };
        }
        if (result.StartError is { } startError)
        {
            return Failed(startError, result.Duration);
        }

        if (result.ExitCode == 0 && !development)
        {
            CopyTree(buildDirectory, outputDirectory);
        }

        var assemblyPath = Path.Combine(outputDirectory, project.AssemblyName + ".dll");
        var diagnostics = ParseDiagnostics(result.Output);
        var succeeded = result.ExitCode == 0 && File.Exists(assemblyPath)
            && (project.EditorAssemblyName is null || File.Exists(Path.Combine(outputDirectory, project.EditorAssemblyName + ".dll")));
        if (!succeeded && !diagnostics.Any(d => d.Severity == ScriptDiagnosticSeverity.Error))
        {
            diagnostics = [.. diagnostics, new ScriptDiagnostic(ScriptDiagnosticSeverity.Error, "BUILD", $"dotnet build exited with code {result.ExitCode}.\n{result.Output.Trim()}")];
        }

        if (succeeded && stamp is not null)
        {
            project.WriteStamp(stamp);
            project.WriteRestoreStamp(restore);
        }

        return new ScriptBuildResult(succeeded, succeeded ? assemblyPath : null, diagnostics, result.Output, result.Duration);
    }

    private static string? InstalledPackages()
    {
        try
        {
            return EngineLocation.InstalledVersion(EngineLocation.FindRoot())?.PackageVersion;
        }
        catch (DirectoryNotFoundException)
        {
            return null; // no engine here: the build says what is missing
        }
    }

    /// <summary>Where exports build <paramref name="project"/>: <c>Library/ScriptBuilds/&lt;assembly&gt;/&lt;configuration&gt;</c>, with a
    /// folder per <paramref name="target"/> under it, since each target's build can hold other code and references.</summary>
    public static string SharedOutput(ScriptProject project, string configuration, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(project.OutputDirectory))!, "ScriptBuilds", project.AssemblyName, configuration);
        return target is { Length: > 0 } ? Path.Combine(folder, target) : folder;
    }

    private static void CopyTree(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>Parses MSBuild/compiler lines like <c>C:\x\A.cs(12,5): error CS1002: ; expected [C:\x\A.csproj]</c>.</summary>
    public static IReadOnlyList<ScriptDiagnostic> ParseDiagnostics(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var result = new List<ScriptDiagnostic>();
        foreach (var line in output.Split('\n'))
        {
            var match = DiagnosticLine().Match(line.Trim());
            if (!match.Success)
            {
                continue;
            }

            var severity = match.Groups["severity"].Value == "error" ? ScriptDiagnosticSeverity.Error : ScriptDiagnosticSeverity.Warning;
            var hasPosition = match.Groups["line"].Success;
            result.Add(new ScriptDiagnostic(
                severity,
                match.Groups["code"].Value,
                match.Groups["message"].Value.Trim(),
                match.Groups["file"].Value,
                hasPosition ? int.Parse(match.Groups["line"].Value, CultureInfo.InvariantCulture) : 0,
                hasPosition ? int.Parse(match.Groups["column"].Value, CultureInfo.InvariantCulture) : 0));
        }

        return [.. result.Distinct()]; // MSBuild repeats errors at the end of the log
    }

    private static ScriptBuildResult Failed(string message, TimeSpan duration) =>
        new(false, null, [new ScriptDiagnostic(ScriptDiagnosticSeverity.Error, "BUILD", message)], message, duration);

    [GeneratedRegex(@"^(?<file>.+?)(\((?<line>\d+),(?<column>\d+)\))?\s*:\s*(?<severity>error|warning)\s+(?<code>[A-Za-z]+\d+)\s*:\s*(?<message>.*?)(\s+\[[^\]]+\])?$")]
    private static partial Regex DiagnosticLine();
}

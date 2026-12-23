// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Reflection.PortableExecutable;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// Adds native code to a finished desktop game's assemblies (ReadyToRun, as the framework's own are): the runtime then
/// compiles little while the game starts, which on a slow computer is most of the wait for the menu. The assemblies
/// keep their IL, so hot methods are still optimized while playing, and other tools read them as before.
/// It runs last, on the staged game: the game's code is merged into the executable's assembly after publishing, so the
/// SDK's own <c>PublishReadyToRun</c> would miss it.
/// </summary>
public static class ReadyToRunCode
{
    /// <summary>Large libraries a game rarely runs: native code would add megabytes for nothing (it is Galaxy's fallback cipher).</summary>
    private static readonly HashSet<string> LeftAsIs = new(StringComparer.OrdinalIgnoreCase) { "BouncyCastle.Cryptography.dll" };

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    /// <summary>Whether a build gets native code: Release builds on the private .NET runtime, unless the profile says no.</summary>
    public static bool Wanted(BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile is { ReadyToRun: true, Configuration: "Release", ScriptingBackend: "jit" } && profile.Target is GameTargets.Windows or GameTargets.Linux;
    }

    /// <summary>The assemblies to compile: the executable's and Dependencies/Managed, without those that already have native code.</summary>
    public static IReadOnlyList<string> Inputs(string stage, string executableName)
    {
        var managed = Path.Combine(stage, GamePackage.ManagedFolder);
        return [.. (Directory.Exists(managed) ? Directory.EnumerateFiles(managed, "*.dll").Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
            .Prepend(Path.Combine(stage, executableName + ".dll"))
            .Where(f => !LeftAsIs.Contains(Path.GetFileName(f)) && IsPlainIl(f))];
    }

    /// <summary>
    /// Compiles the staged game in place. The compiler comes from NuGet, like the runtime the game ships. Without it the
    /// game works all the same, only starting slower, so a failure is a warning (BRLB415).
    /// </summary>
    public static async Task<IReadOnlyList<BuildDiagnostic>> CompileAsync(string engineRoot, BuildProfile profile, string executableName, string workDirectory, string stage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (GamePackager.FrameworkDirectory(stage) is not { } framework)
        {
            return [];
        }

        var work = Path.Combine(workDirectory, "ReadyToRun");
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }

        Directory.CreateDirectory(work);
        var inputs = Inputs(stage, executableName);
        var arguments = Path.Combine(work, "crossgen.rsp");
        await File.WriteAllLinesAsync(arguments, Arguments(inputs, framework, Path.Combine(stage, GamePackage.ManagedFolder), profile.Target), cancellationToken).ConfigureAwait(false);
        var project = Path.Combine(work, "ReadyToRun.proj");
        await File.WriteAllTextAsync(project, Project(Path.GetFileName(framework), profile.Target, arguments), cancellationToken).ConfigureAwait(false);
        var result = await DotnetCli.RunAsync(
            ["build", project, "-t:BrlsReadyToRun", "-nologo", "-v:m", "-clp:NoSummary",
             "-p:ImportDirectoryBuildProps=false", "-p:ImportDirectoryBuildTargets=false", "-p:ImportDirectoryPackagesProps=false"], // not the game's or the engine's settings
            engineRoot, Timeout, cancellationToken).ConfigureAwait(false);
        var compiled = inputs.ToDictionary(f => f, f => Path.ChangeExtension(f, ".ni.dll"));
        if (!result.Succeeded || !compiled.Values.All(File.Exists))
        {
            foreach (var file in compiled.Values)
            {
                File.Delete(file);
            }

            var lines = (result.StartError ?? result.Output).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var reason = lines.FirstOrDefault(l => l.Contains("error", StringComparison.OrdinalIgnoreCase)) ?? lines.LastOrDefault() ?? "no output";
            return [BuildDiagnostic.Warning("BRLB415", $"The game's code was not compiled ahead of time, it will start slower: {reason}")];
        }

        foreach (var (file, native) in compiled)
        {
            File.Move(native, file, overwrite: true);
        }

        return [];
    }

    /// <summary>The compiler's arguments: every assembly by itself (one can be replaced without the others), against exactly what ships.</summary>
    internal static IEnumerable<string> Arguments(IReadOnlyList<string> inputs, string framework, string managed, string target) =>
    [
        .. inputs,
        "--single-file-compilation",
        "--out-near-input",
        $"-r:{Path.Combine(framework, "*.dll")}",
        $"-r:{Path.Combine(managed, "*.dll")}",
        $"--targetos:{(GameTargets.IsWindows(target) ? "windows" : "linux")}",
        "--targetarch:x64",
        "-O",
    ];

    /// <summary>A project that only fetches the SDK's compiler package and runs it, for the version of the runtime the game ships.</summary>
    private static string Project(string runtimeVersion, string target, string arguments) => $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net{string.Join('.', runtimeVersion.Split('.').Take(2))}</TargetFramework>
            <RuntimeIdentifier>{target}</RuntimeIdentifier>
            <SelfContained>false</SelfContained>
            <PublishReadyToRun>true</PublishReadyToRun>
          </PropertyGroup>
          <Target Name="BrlsReadyToRun" DependsOnTargets="ResolveFrameworkReferences;ResolveReadyToRunCompilers">
            <Error Condition="'@(Crossgen2Tool)' == ''" Text="error: the SDK found no ReadyToRun compiler" />
            <PropertyGroup>
              <BrlsCompilerHost>%(Crossgen2Tool.DotNetHostPath)</BrlsCompilerHost>
              <BrlsCompiler Condition="'$(BrlsCompilerHost)' != ''">"$(BrlsCompilerHost)" "@(Crossgen2Tool)"</BrlsCompiler>
              <BrlsCompiler Condition="'$(BrlsCompilerHost)' == ''">"@(Crossgen2Tool)"</BrlsCompiler>
            </PropertyGroup>
            <Exec Command="$(BrlsCompiler) &quot;@{System.Security.SecurityElement.Escape(arguments)}&quot;" StandardOutputImportance="low" />
          </Target>
        </Project>
        """;

    private static bool IsPlainIl(string file)
    {
        using var stream = File.OpenRead(file);
        using var reader = new PEReader(stream);
        return reader.HasMetadata && reader.PEHeaders.CorHeader is { } header && header.ManagedNativeHeaderDirectory.Size == 0 && header.Flags.HasFlag(CorFlags.ILOnly);
    }
}

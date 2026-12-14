// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

using Borealise.Engine.IO.Packages;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// Browser builds (target <see cref="Target"/>): Borealise.Engine.WebHost on .NET WebAssembly with WebGL2, the game's code
/// compiled in, plain (unencrypted) packages in <c>&lt;Game&gt;_Data</c> next to <c>index.html</c>. See docs/build-system/web-export.md.
/// </summary>
public static class WebExport
{
    public const string Target = "browser-wasm";

    /// <summary>Modules that cannot run in a browser: 3D rendering, native code (CEF, ImGui).</summary>
    public static IReadOnlyDictionary<string, string> UnsupportedModules { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["world.3d"] = "3D rendering needs the Vulkan backend",
        ["physics.3d"] = "it belongs to 3D games",
        ["particles.3d"] = "3D rendering needs the Vulkan backend",
        ["terrain"] = "3D rendering needs the Vulkan backend",
        ["browser"] = "the embedded browser (CEF) is native code",
        ["browser.audio"] = "the embedded browser (CEF) is native code",
        ["browser.2d"] = "the embedded browser (CEF) is native code",
        ["browser.3d"] = "the embedded browser (CEF) is native code",
        ["devtools"] = "the debug UI (ImGui) is native code",
    };

    /// <summary>Engine assemblies a browser build must not contain (file names in <c>_framework</c> start with them).</summary>
    private static readonly string[] ForbiddenAssemblies =
        ["Borealise.Engine.Graphics.Vulkan", "Borealise.Engine.Graphics.OpenGL", "Borealise.Engine.DebugUI", "Borealise.Engine.Browser", "Borealise.Engine.World3D", "Borealise.Engine.Audio.OpenAL", "Silk.NET.Vulkan", "Silk.NET.OpenGL", "ImGui.NET", "CefSharp"];

    /// <summary>Assemblies of the game's modules that the browser host does not contain, so they are not trimming roots.</summary>
    public static IReadOnlySet<string> DesktopOnlyAssemblies { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "Borealise.Engine.Audio.OpenAL", "Borealise.Engine.Galaxy.Server", "Borealise.Engine.GameAssemblies", "Borealise.Engine.Graphics.Vulkan",
        "Borealise.Engine.Graphics.Vulkan.ShaderCompiler", "Borealise.Engine.Graphics.OpenGL",
        "Borealise.Engine.WatchTogether.FFmpeg", "FFmpeg.AutoGen", "FFmpeg.AutoGen.Bindings.DynamicallyLoaded", // FFmpeg's libraries cannot load in a page
    };

    public static bool IsWeb(BuildProfile profile) => (profile ?? throw new ArgumentNullException(nameof(profile))).Target == Target;

    /// <summary>BRLB125: modules of the game that a browser cannot run.</summary>
    public static IEnumerable<BuildDiagnostic> CheckModules(ModuleResolution resolution) =>
        (resolution ?? throw new ArgumentNullException(nameof(resolution))).Modules.Where(m => UnsupportedModules.ContainsKey(m.Id))
            .Select(m => BuildDiagnostic.Error("BRLB125", $"Module '{m.Id}' is not available in browser builds: {UnsupportedModules[m.Id]}. Turn it off in the project's modules, or build for win-x64."));

    /// <summary>Publishes the browser host (with the game's bootstrap) and copies its site into <paramref name="packageDirectory"/>.</summary>
    public static async Task<IReadOnlyList<BuildDiagnostic>> PublishHostAsync(string engineRoot, BuildProfile profile, string executableName, PackageVerificationKey verificationKey,
        string workDirectory, string packageDirectory, string bootstrap, PipelineVersion? version, CancellationToken cancellationToken, CrashReporting.SentryTarget? sentry = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(verificationKey);
        var hostProject = Path.Combine(engineRoot, "src", "Engine", "Borealise.Engine.WebHost", "Borealise.Engine.WebHost.csproj");
        if (!File.Exists(hostProject))
        {
            return [BuildDiagnostic.Error("BRLB401", $"Browser host project not found (browser builds need the engine's sources): {hostProject}")];
        }

        var publish = Path.Combine(workDirectory, "WebHost");
        if (Directory.Exists(publish))
        {
            Directory.Delete(publish, recursive: true);
        }

        List<string> arguments =
        [
            "publish", hostProject, "-c", profile.Configuration, "-o", publish,
            "--artifacts-path", Path.Combine(workDirectory, "artifacts-web"),
            "-nologo", "-v:q", "-clp:NoSummary;ForceNoAlign", "-p:GenerateFullPaths=true",
            $"-p:BrlsGameName={executableName}",
            $"-p:BrlsVerificationKey={Convert.ToHexString(Convert.FromBase64String(verificationKey.ToBase64()))}",
            $"-p:BrlsBootstrap={bootstrap}",
            "-p:Deterministic=true", "-p:ContinuousIntegrationBuild=true",
        ];
        if (profile.Configuration == "Release")
        {
            arguments.Add("-p:DebugType=none");
        }

        if (sentry is not null)
        {
            arguments.AddRange(SentrySymbols.HostProperties(sentry));
        }

        if (version is not null)
        {
            arguments.Add(version.MsBuildProperty);
        }

        var result = await DotnetCli.RunAsync(arguments, engineRoot, TimeSpan.FromMinutes(20), cancellationToken).ConfigureAwait(false);
        if (result.StartError is { } error)
        {
            return [BuildDiagnostic.Error("BRLB402", error)];
        }

        List<BuildDiagnostic> diagnostics = [.. ScriptCompiler.ParseDiagnostics(result.Output).Select(BuildDiagnostic.FromScript)];
        if (result.ExitCode != 0 && !diagnostics.HasErrors())
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB403", $"dotnet publish exited with code {result.ExitCode}.\n{result.Output.Trim()}"));
        }

        if (!diagnostics.HasErrors())
        {
            var site = Path.Combine(publish, "wwwroot");
            foreach (var file in Directory.EnumerateFiles(site, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(packageDirectory, Path.GetRelativePath(site, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }

        return diagnostics;
    }

    /// <summary>
    /// Copies the game's own site files, <c>Web/</c> in the project (a 404.html, robots.txt, icons), to the site's root
    /// beside the host's. BRLB523: one would replace a file of the host's (index.html, the script, <c>_framework/</c>).
    /// </summary>
    public static void CopyGameSite(string projectDirectory, string packageDirectory, List<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        var site = Path.Combine(projectDirectory, "Web");
        if (!Directory.Exists(site))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(site, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(site, file);
            var target = Path.Combine(packageDirectory, relative);
            if (File.Exists(target))
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB523", $"Web/{relative.Replace('\\', '/')} would replace the browser host's own file; rename it.", file));
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// <summary>BRLB521: the site is incomplete; BRLB522: it carries desktop-only or native engine code.</summary>
    public static void ValidateSite(string gameDirectory, List<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        foreach (var required in new[] { "index.html", "_framework/dotnet.js" })
        {
            if (!File.Exists(Path.Combine(gameDirectory, required)))
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB521", $"The browser build has no {required}.", gameDirectory));
            }
        }

        if (!Directory.Exists(gameDirectory) || Directory.GetFiles(gameDirectory, "brls.*.js").Length != 1)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB521", "The browser build needs exactly one brls.<hash>.js, the page's script.", gameDirectory));
        }

        var framework = Path.Combine(gameDirectory, "_framework");
        foreach (var file in Directory.Exists(framework) ? Directory.EnumerateFiles(framework) : [])
        {
            var name = Path.GetFileName(file);
            if (ForbiddenAssemblies.Any(a => name.StartsWith(a + ".", StringComparison.OrdinalIgnoreCase)))
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB522", $"A browser build cannot use {name}: it is desktop-only or native code.", Path.GetRelativePath(gameDirectory, file)));
            }
        }
    }
}

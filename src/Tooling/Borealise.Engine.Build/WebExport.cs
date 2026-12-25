// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using Borealise.Engine.IO.Packages;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// Browser builds (target <see cref="Target"/>): Borealise.Engine.WebHost on .NET WebAssembly with WebGL2, the game's code
/// compiled in, plain (unencrypted) packages in <c>&lt;Game&gt;_Data</c> next to <c>index.html</c>. See docs/build-system/web-export.md.
/// </summary>
public static partial class WebExport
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
        var hostProject = EngineLocation.WebHostProject(engineRoot);
        if (!File.Exists(hostProject))
        {
            return [BuildDiagnostic.Error("BRLB401", $"Browser host project not found: {hostProject}")];
        }

        if (OperatingSystem.IsLinux() && MissingOnLinux(library => System.Runtime.InteropServices.NativeLibrary.TryLoad(library, out _), Environment.GetEnvironmentVariable("PATH") ?? "") is { } missing)
        {
            return [BuildDiagnostic.Error("BRLB417", missing)];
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

        if (NeedsWasmTools(result.Output))
        {
            return [BuildDiagnostic.Error("BRLB416", WasmToolsHint(Versioning.DotnetProgram.Path))];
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

            HideBuildPaths(packageDirectory);
        }

        return diagnostics;
    }

    /// <summary>
    /// What .NET's WebAssembly tools take for granted on Linux and a fresh system does not have: their Node.js needs libatomic
    /// and their compiler is a Python script. Without them the build ends minutes later in an exit code that names neither.
    /// </summary>
    public static string? MissingOnLinux(Func<string, bool> hasLibrary, string path)
    {
        ArgumentNullException.ThrowIfNull(hasLibrary);
        ArgumentNullException.ThrowIfNull(path);
        List<string> missing = [];
        if (!hasLibrary("libatomic.so.1"))
        {
            missing.Add("libatomic (the package is called libatomic1 on Debian, Ubuntu and openSUSE, libatomic on Fedora, libatomic or gcc-libs on Arch)");
        }

        if (!path.Split(Path.PathSeparator).Any(folder => File.Exists(Path.Combine(folder, "python3"))))
        {
            missing.Add("Python 3 (python3, on Arch python)");
        }

        return missing.Count == 0 ? null : $"Browser builds need {string.Join(" and ", missing)}. Install it with your system's package manager and build again.";
    }

    /// <summary>.NET's own complaint (NETSDK1147) names the workload, not where its command is or what to do without rights.</summary>
    public static bool NeedsWasmTools(string output) => (output ?? throw new ArgumentNullException(nameof(output))).Contains("NETSDK1147", StringComparison.Ordinal);

    public static string WasmToolsHint(string dotnet)
    {
        ArgumentNullException.ThrowIfNull(dotnet);
        var program = dotnet.Contains(' ', StringComparison.Ordinal) ? $"\"{dotnet}\"" : dotnet;
        return $"Browser builds need .NET's WebAssembly tools. Install them once (a large download) and build again: {program} workload install wasm-tools"
            + $" ({(OperatingSystem.IsWindows() ? "in a terminal opened as administrator" : "with sudo in front if .NET belongs to the system")}).";
    }

    /// <summary>
    /// Emscripten notes in the runtime's script which files it put together, with their full paths on the machine that built
    /// it: whose computer that was is nobody's business. Only comments change, and the packed copies are made again.
    /// </summary>
    public static void HideBuildPaths(string packageDirectory)
    {
        var framework = Path.Combine(packageDirectory, "_framework");
        foreach (var file in Directory.Exists(framework) ? Directory.GetFiles(framework, "dotnet.native.*.js") : [])
        {
            var text = File.ReadAllText(file);
            var clean = IncludedFile().Replace(text, "$1");
            if (clean == text)
            {
                continue;
            }

            File.WriteAllText(file, clean);
            Pack(file, ".br", packed => new BrotliStream(packed, CompressionLevel.SmallestSize));
            Pack(file, ".gz", packed => new GZipStream(packed, CompressionLevel.SmallestSize));
        }
    }

    private static void Pack(string file, string extension, Func<Stream, Stream> packer)
    {
        if (File.Exists(file + extension))
        {
            using var target = File.Create(file + extension);
            using var packed = packer(target);
            packed.Write(File.ReadAllBytes(file));
        }
    }

    [GeneratedRegex(@"(?<=^// (?:end )?include: )(?:/|[A-Za-z]:[/\\])[^\r\n]*[/\\]([^/\\\r\n]+)", RegexOptions.Multiline)]
    private static partial Regex IncludedFile();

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

    /// <summary>
    /// The page before the game runs, which on a phone's network is most of a minute, in the game's own look: its name as
    /// the title, its loading screen's colours, logo and notice instead of a bare "Loading" on black. It also learns what
    /// the start downloads, so the script asks for the runtime and the content at once instead of one after the other.
    /// </summary>
    /// <param name="dataFolder">The folder of the game's packages, <c>&lt;Game&gt;_Data</c>.</param>
    public static void DressPage(GameProject project, string packageDirectory, string dataFolder)
    {
        ArgumentNullException.ThrowIfNull(project);
        var page = Path.Combine(packageDirectory, "index.html");
        if (!File.Exists(page))
        {
            return; // ValidateSite reports it
        }

        var look = project.LoadingScreen;
        var logo = "";
        if (look.Logo is { Length: > 0 } asset && Path.Combine(project.AssetsDirectory, asset) is var source && File.Exists(source))
        {
            var name = "loading-logo" + Path.GetExtension(source).ToLowerInvariant();
            File.Copy(source, Path.Combine(packageDirectory, name), overwrite: true);
            logo = $"<img id=\"brls-logo\" src=\"{name}\" alt=\"{WebUtility.HtmlEncode(project.Name)}\">";
        }

        var html = File.ReadAllText(page)
            .Replace("<title>Borealise.Engine</title>", $"<title>{WebUtility.HtmlEncode(project.Name)}</title>", StringComparison.Ordinal)
            .Replace("--brls-background: #000; --brls-foreground: #ccc; --brls-accent: #ccc;",
                $"--brls-background: {Css(look.Background)}; --brls-foreground: {Css(look.Foreground)}; --brls-accent: {Css(look.Accent)};", StringComparison.Ordinal)
            .Replace("<!-- brls-logo -->", logo, StringComparison.Ordinal)
            .Replace("<div id=\"brls-notice\"></div>", Notice(look.WebNotice), StringComparison.Ordinal)
            .Replace("<!-- brls-made -->", Made(look.Credits), StringComparison.Ordinal)
            .Replace("<html lang=\"en\">", $"<html lang=\"en\" data-content=\"{WebUtility.HtmlEncode(dataFolder)}/\"{(RuntimeBuild(packageDirectory) is { } build ? $" data-build=\"{build}\"" : "")}>", StringComparison.Ordinal)
            .Replace("<!-- brls-preload -->", Preloads(packageDirectory), StringComparison.Ordinal);
        File.WriteAllText(page, html);
        File.Delete(page + ".br"); // the packed copies are of the page as it was
        File.Delete(page + ".gz");
    }

    /// <summary>Who made the game, if it says, and the engine: at the foot of every browser build's start page.</summary>
    private static string Made(string credits) =>
        $"<footer id=\"brls-made\">{(credits.Length > 0 ? $"<p>{WebUtility.HtmlEncode(credits)}</p>" : "")}<b>{EngineCredits.MadeWith}</b><br><b>{EngineCredits.Line}</b><br>{EngineCredits.Origin}<br>"
        + $"<a href=\"{EngineCredits.Link}\" target=\"_blank\" rel=\"noopener noreferrer\">{EngineCredits.Address}</a></footer>";

    private static string Notice(Dictionary<string, string> texts) =>
        texts.Count == 0 ? "" : $"<div id=\"brls-notice\"{string.Concat(texts.Where(t => t.Key.Length == 2 && t.Key.All(char.IsAsciiLetterLower)).OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $" data-{t.Key}=\"{WebUtility.HtmlEncode(t.Value)}\""))}></div>";

    /// <summary>
    /// Names this build's runtime: <c>_framework/dotnet.js</c> has a fixed name, which a CDN or a browser may keep, so the
    /// page loads it as <c>dotnet.js?build=...</c> (web/src/main.ts).
    /// </summary>
    private static string? RuntimeBuild(string packageDirectory)
    {
        var file = Path.Combine(packageDirectory, "_framework", "dotnet.js");
        return File.Exists(file) ? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))[..10] : null;
    }

    /// <summary>The runtime's scripts, which would otherwise wait for one another: each names the next.</summary>
    private static string Preloads(string packageDirectory)
    {
        if (RuntimeBuild(packageDirectory) is not { } build)
        {
            return "";
        }

        var scripts = Directory.EnumerateFiles(Path.Combine(packageDirectory, "_framework"), "dotnet*.js").Select(f => Path.GetFileName(f))
            .Where(f => f == "dotnet.js" || f.StartsWith("dotnet.runtime.", StringComparison.Ordinal) || f.StartsWith("dotnet.native.", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
        return string.Concat(scripts.Select(f => $"<link rel=\"modulepreload\" href=\"./_framework/{f}?build={build}\">"));
    }

    private static string Css(Mathematics.Color color) => (color with { A = 1f }).ToHex()[..7];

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

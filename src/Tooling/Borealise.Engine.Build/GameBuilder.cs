// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Assets;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Build;

/// <summary>Command-line choices layered over a project's build profile. Null means "use the profile's value".</summary>
public sealed record BuildOptions
{
    public string? Profile { get; init; }

    /// <summary>"debug" or "release" (any case).</summary>
    public string? Configuration { get; init; }

    public string? Target { get; init; }

    /// <summary>Absolute, or relative to the current directory.</summary>
    public string? OutputDirectory { get; init; }

    /// <summary>"jit" or "aot" (see <see cref="BuildProfile.ScriptingBackends"/>); null for the profile's.</summary>
    public string? ScriptingBackend { get; init; }

    /// <summary>Launch the exported game for this many frames after packaging; null to skip (needs a GPU).</summary>
    public int? TestRunFrames { get; init; }

    /// <summary>A build to try, not to give away: packed quickly and without the code that makes it start faster, into <c>Builds/quick</c>.</summary>
    public bool Quick { get; init; }

    /// <summary>With the android target: an app to try the game with on a phone, and its packages beside it (<see cref="AndroidTrialRun"/>).</summary>
    public AndroidTrial? Trial { get; init; }

    /// <summary>Told when the build goes on to another stage, on whatever thread it runs.</summary>
    public Action<BuildStage>? Progress { get; init; }

    /// <summary>PEM file of the release signing key; null for <see cref="SigningKeys.EnvironmentVariable"/> or the development key.</summary>
    public string? SigningKey { get; init; }

    /// <summary>Obfuscate the game's compiled assembly (JIT and AOT); null to ship it unobfuscated.</summary>
    public ObfuscationSettings? Obfuscation { get; init; }

    /// <summary>
    /// Engine version variables (BRLS_BUILD_NUMBER, BRLS_BUILD_TIMESTAMP, BRLS_REPRODUCIBLE, ...) that take precedence
    /// over the process environment; see docs/architecture/versioning.md.
    /// </summary>
    public IReadOnlyDictionary<string, string>? VersionVariables { get; init; }
}

public sealed record BuildResult(bool Succeeded, BuildProfile? Profile, string? OutputDirectory, string? Executable, IReadOnlyList<BuildDiagnostic> Diagnostics, TimeSpan Duration)
{
    /// <summary>How big the game is, all its files together; null when there is none.</summary>
    public long? Bytes { get; init; }

    public bool Quick { get; init; }
}

/// <summary>
/// Build orchestration for <c>brls build</c> and <c>brls validate</c>: resolves the profile, compiles C# and
/// <c>.brlss</c> scripts, compiles content, publishes the host, validates the package in a staging folder and only then
/// replaces the output folder, so a failed build never leaves a half-written game behind.
/// </summary>
public sealed partial class GameBuilder(ILogger logger)
{
    public async Task<BuildResult> BuildAsync(string projectPath, BuildOptions options, CancellationToken cancellationToken = default)
    {
        PipelineVersion? version = null;
        try
        {
            var result = await BuildCoreAsync(projectPath, options, v => version = v, cancellationToken).ConfigureAwait(false);
            Complete(version, result.Succeeded ? "succeeded" : "failed");
            return result;
        }
        catch (OperationCanceledException)
        {
            Complete(version, "canceled");
            throw;
        }
        catch (Exception)
        {
            Complete(version, "failed");
            throw;
        }
    }

    private void Complete(PipelineVersion? version, string result)
    {
        if (version?.Complete(result) is { } problem)
        {
            LogBuildStateFailed(logger, version.Info.Version, result, problem);
        }
    }

    private async Task<BuildResult> BuildCoreAsync(string projectPath, BuildOptions options, Action<PipelineVersion> started, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var watch = Stopwatch.StartNew();
        var diagnostics = new List<BuildDiagnostic>();
        BuildResult Fail(BuildProfile? profile = null) => new(false, profile, null, null, diagnostics, watch.Elapsed);
        void Go(BuildStage stage)
        {
            cancellationToken.ThrowIfCancellationRequested();
            options.Progress?.Invoke(stage);
        }

        Go(BuildStage.Preparing);
        if (LoadProject(projectPath, diagnostics) is not { } project)
        {
            return Fail();
        }

        var profile = ResolveProfile(project, options, diagnostics);
        if (profile is null)
        {
            return Fail();
        }

        var executableName = profile.ExecutableName ?? GamePackage.ExecutableNameFor(project.Name);
        var output = ResolveOutput(project, profile, options, diagnostics);
        // Browser builds compile the game's code in, as ahead-of-time builds do, and ship plain packages (WebExport).
        var web = WebExport.IsWeb(profile);
        var android = AndroidExport.IsAndroid(profile); // the desktop's packages, in an APK (AndroidExport)
        var compiledIn = web || profile.ScriptingBackend == "aot";
        profile.Encrypt &= !web;
        ScriptProject? scripts = null;
        try
        {
            scripts = ScriptProject.For(project);
        }
        catch (FileNotFoundException ex)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB301", ex.Message, project.ProjectFile));
        }

        if (scripts is not null && string.Equals(scripts.AssemblyName, executableName, StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB105", $"The executable and the C# scripts assembly are both named '{executableName}'; set executableName in the build profile.", project.ProjectFile));
        }

        string engineRoot = "";
        try
        {
            engineRoot = EngineLocation.FindRoot();
        }
        catch (DirectoryNotFoundException ex)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB106", ex.Message));
        }

        var key = ContentKeys.LoadOrCreate(project, diagnostics);
        using var signer = SigningKeys.Resolve(project, profile, options.SigningKey, diagnostics);
        var androidKey = android && options.Trial is null ? AndroidKey.For(AndroidExport.ApplicationId(project)) : null;
        if (androidKey is not null)
        {
            diagnostics.AddRange(AndroidExport.CheckVersion(project.NumericVersion, project.Android.GooglePlay, androidKey.LastVersion)); // before the minutes of building
        }

        if (output is null || key is null || signer is null || diagnostics.HasErrors())
        {
            return Fail(profile);
        }

        var work = Path.Combine(project.RootDirectory, "Library", "Build", profile.Name);
        var version = PipelineVersion.Begin(engineRoot, $"game:{project.Name}", Context(project, profile), Path.Combine(work, "Version"), options.VersionVariables, diagnostics);
        if (version is null)
        {
            return Fail(profile);
        }

        started(version);
        var stage = Path.Combine(work, "Package");
        DeleteDirectory(stage);
        Directory.CreateDirectory(stage);
        LogBuilding(logger, project.Name, profile.Name, profile.Configuration, profile.Target);
        LogEngineVersion(logger, version.Info.InformationalVersion, version.Info.BuildId);

        diagnostics.AddRange(ContentCompiler.CreateMissingMetas(project));
        diagnostics.AddRange(ContentCompiler.ImportModels(project));

        // 1. Game code, compiled with the profile's configuration, also used to load scenes for validation.
        var registry = EngineModuleSet.CreateRegistry();
        GameCode? code = null;
        string? scriptsOutput = null;
        string? scriptsAssemblyPath = null;
        if (scripts is not null)
        {
            Go(BuildStage.Scripts);
            scriptsOutput = Path.Combine(work, "Scripts");
            DeleteDirectory(scriptsOutput);
            LogCompilingScripts(logger, scripts.AssemblyName, profile.Configuration);
            var build = await ScriptCompiler.BuildAsync(scripts, profile.Configuration, scriptsOutput, profile.Target, cancellationToken).ConfigureAwait(false);
            scriptsAssemblyPath = build.AssemblyPath;
            diagnostics.AddRange(build.Diagnostics.Select(BuildDiagnostic.FromScript));
            if (!build.Succeeded || (code = DevelopmentScripts.LoadAndRegister(build.AssemblyPath!, registry, diagnostics)) is null || diagnostics.HasErrors())
            {
                return Fail(profile);
            }
        }

        // 1b. Ahead-of-time games cannot load code later: DLC code (content.dlcCode) is compiled in, enabled per mounted DLC.
        var dlcComponents = new SortedDictionary<string, IReadOnlyList<Type>>(StringComparer.Ordinal);
        var dlcAssemblies = new List<string>();
        if (compiledIn && project.Content.DlcCode.Count > 0)
        {
            if (code is null)
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB117", "DLC code builds on the game's scripts project, and this project has none."));
                return Fail(profile);
            }

            foreach (var dlc in project.Content.DlcCode.Keys.Order(StringComparer.Ordinal))
            {
                ScriptProject dlcProject;
                try
                {
                    dlcProject = ScriptProject.ForDlc(project, dlc)!;
                }
                catch (FileNotFoundException ex)
                {
                    diagnostics.Add(BuildDiagnostic.Error("BRLB117", ex.Message));
                    return Fail(profile);
                }

                var dlcBuild = await ScriptCompiler.BuildAsync(dlcProject, profile.Configuration, Path.Combine(work, "Dlc", dlc), profile.Target, cancellationToken).ConfigureAwait(false);
                diagnostics.AddRange(dlcBuild.Diagnostics.Select(BuildDiagnostic.FromScript));
                if (!dlcBuild.Succeeded)
                {
                    return Fail(profile);
                }

                // Next to the game's assembly, so it loads into the game's code context for its component list.
                var copy = Path.Combine(scriptsOutput!, Path.GetFileName(dlcBuild.AssemblyPath!));
                File.Copy(dlcBuild.AssemblyPath!, copy, overwrite: true);
                var load = GameAssemblyHost.LoadInto(code, Path.GetFileName(copy));
                diagnostics.AddRange(load.Diagnostics.Select(BuildDiagnostic.FromScript));
                dlcComponents[dlc] = load.Code?.ComponentTypes ?? [];
                dlcAssemblies.Add(copy);
            }

            if (diagnostics.HasErrors())
            {
                return Fail(profile);
            }
        }

        // 2. Content, into signed (and encrypted) packages: globals (index, runtime configuration, game code), default
        //    resources (precompiled shaders), one package per level, shared assets and resources. See ContentLayout.
        var buildId = BuildIdentity.Compute(project, profile, scriptsOutput, version.SourceIdentity, profile.Encrypt ? key.IdText : "plain", signer.PublicKey.Id);
        var contentDirectory = Path.Combine(work, "Content");
        DeleteDirectory(contentDirectory);
        Directory.CreateDirectory(contentDirectory);
        string? scriptsAssembly = null;
        var scriptsInExecutable = false;
        List<string> modules;
        long? browserHostBytes = null;
        string? apkBootstrap = null, apkPackageKey = null;
        var aot = profile.ScriptingBackend == "aot" && !web; // a browser build is never a native executable

        // Obfuscate the game's compiled assembly. Reads the original (the registry above is loaded from it, and the
        // content compile below still reads it unencrypted for usage analysis) and writes a copy. JIT: type names are
        // renamed and remapped in the shipped scenes. AOT: type names are kept (the generated bootstrap names them)
        // and strings and private members are obfuscated, which still hides them in the native build's metadata. The
        // obfuscated copy replaces the original just before it ships (JIT) or is compiled into the native build (AOT).
        IReadOnlyDictionary<string, string>? sceneTypeRenames = null;
        SceneRemapper.IKeyMap? sceneKeyMap = null;
        string? obfuscatedAssembly = null;
        if (scripts is not null && options.Obfuscation is { } obfuscation)
        {
            var obfuscatedOutput = Path.Combine(work, "Obfuscated");
            DeleteDirectory(obfuscatedOutput);
            // JIT renames the scene-data types' members (components and the data types nested in them) and remaps the keys.
            var sceneDataTypes = compiledIn ? null : SceneRemapper.SceneDataTypes(code?.ComponentTypes ?? []);
            // A game keeps its own symbols from rename through an optional obfuscation.json next to its project.
            var keepRules = Path.Combine(project.RootDirectory, "obfuscation.json");
            var outcome = GameObfuscation.Protect(scriptsAssemblyPath!, [AppContext.BaseDirectory], obfuscatedOutput, Path.Combine(work, "ObfuscationReports"), obfuscation, preserveTypeNames: compiledIn, renameMemberTypes: sceneDataTypes, keepRulesFile: File.Exists(keepRules) ? keepRules : null,
                linkedNames: LinkedNames.Rules(LinkedNames.Read(project.AssetsDirectory), code?.ComponentTypes ?? []));
            foreach (var warning in outcome.Warnings)
            {
                LogObfuscationWarning(logger, warning);
            }

            if (!outcome.Success)
            {
                diagnostics.AddRange(outcome.Errors.Select(e => BuildDiagnostic.Error("BRLB560", e)));
                return Fail(profile);
            }

            obfuscatedAssembly = outcome.ObfuscatedFile;
            // AOT keeps type and member names (its bootstrap names them), so its scenes are not remapped.
            sceneTypeRenames = compiledIn ? null : outcome.TypeRenames;
            sceneKeyMap = compiledIn ? null : SceneRemapper.BuildKeyMap(code?.ComponentTypes ?? [], outcome.MemberRenames);
            // Persist the game's rename map (JIT) so a later DLC build can pin these names and resolve its calls into
            // the game; a run that does not obfuscate the IL clears it, so no DLC pins against a stale map.
            ObfuscationPins.Write(project, scripts.AssemblyName, compiledIn ? null : outcome.PinMap);
            LogObfuscated(logger, outcome.TypeRenames.Count, outcome.MappingPath);
        }
        else if (scripts is not null)
        {
            ObfuscationPins.Write(project, scripts.AssemblyName, null);
        }

        string? aotSource = null;
        ContentResult? compiled = null;
        FrameworkPruning? pruning = null;
        var archive = new ContentPackageWriter(contentDirectory, new ContentPackageOptions(
            buildId, profile.Encrypt ? key : null, signer, profile.Compression, profile.CompressionByExtension,
            PackageProperties(project, profile, version)));
        IReadOnlyList<ContentPackage> packages;
        using (archive)
        {
            ContentResult content;
            try
            {
                Go(BuildStage.Assets);
                ApplyDevToolsDefault(project, profile);
                content = ContentCompiler.Compile(project, registry, archive, scriptsAssemblyPath, sceneTypeRenames, sceneKeyMap, profile.Target, cancellationToken);
                compiled = content;
                if (compiledIn && content.Modules is { } resolved)
                {
                    // Written while the game's code is loaded: its component types and their serialized members.
                    var roots = AotBootstrap.Roots(resolved, scripts?.AssemblyName);
                    aotSource = AotBootstrap.Source(code?.ComponentTypes ?? [], registry.Types.Values.Distinct().Where(t => roots.Contains(t.Assembly.GetName().Name!)), dlcComponents);
                }
            }
            finally
            {
                if (code is not null)
                {
                    DevelopmentScripts.Unload(code, registry);
                }
            }

            diagnostics.AddRange(content.Diagnostics);
            if (web && content.Modules is { } webModules)
            {
                diagnostics.AddRange(WebExport.CheckModules(webModules));
            }

            if (LinuxExport.IsLinux(profile) && content.Modules is { } linuxModules)
            {
                diagnostics.AddRange(LinuxExport.Check(profile, linuxModules, OperatingSystem.IsLinux()));
            }

            if (android && content.Modules is { } androidModules)
            {
                diagnostics.AddRange(AndroidExport.Check(profile, androidModules));
            }

            LogContent(logger, content.AssetCount, content.ScriptCount, content.Shaders);
            LogUsage(logger, content);
            if (diagnostics.HasErrors())
            {
                return Fail(profile);
            }

            // 3. Host with its private runtime; dependencies into Dependencies/Managed and Dependencies/Native.
            Go(BuildStage.Program);
            LogPublishing(logger, executableName, profile.Target);
            // Ahead-of-time: the native build compiles the game assembly, so swap in the obfuscated copy first (its
            // type names are kept, so the generated bootstrap still names them; the content above read the original).
            if (compiledIn && obfuscatedAssembly is not null)
            {
                File.Copy(obfuscatedAssembly, scriptsAssemblyPath!, overwrite: true);
            }

            // The host is built with the game's modules only (generated bootstrap: references and explicit creation).
            var bootstrap = ModuleBootstrap.Write(content.Modules!, Path.Combine(work, "Bootstrap"),
                compiledIn ? new AotInput(aotSource!, scriptsAssemblyPath, AotBootstrap.Roots(content.Modules!, scripts?.AssemblyName, dlcAssemblies.Select(Path.GetFileNameWithoutExtension).OfType<string>()), dlcAssemblies, NativeAot: !web) : null, web);
            modules = [.. content.Modules!.Modules.Select(m => m.Id)];
            var moduleList = modules;
            version.Update(c => c with { Profile = content.Modules.Profile.Id(), Modules = moduleList });
            var embeddedKey = profile.Encrypt ? EmbeddedPackageKey.Encode(key, buildId.ToByteArray()) : null;
            var sentry = SentryOf(project, executableName, buildId, profile);
            (apkBootstrap, apkPackageKey) = (bootstrap, embeddedKey); // the APK is built around the finished data folder (step 5)
            diagnostics.AddRange(web
                ? await WebExport.PublishHostAsync(engineRoot, profile, executableName, signer.PublicKey, work, stage, bootstrap, version, cancellationToken, sentry).ConfigureAwait(false)
                : android ? []
                : await GamePackager.PublishHostAsync(engineRoot, profile, executableName, embeddedKey, signer.PublicKey, work, stage, modules.Contains("devtools"), bootstrap, version,
                    profile.Target.StartsWith("win", StringComparison.Ordinal) ? ExecutableIcon.Write(project, Path.Combine(work, "Icon"), diagnostics) : null,
                    sentry, cancellationToken).ConfigureAwait(false));
            if (web && !diagnostics.HasErrors())
            {
                WebExport.CopyGameSite(project.RootDirectory, stage, diagnostics);
                WebExport.DressPage(project, stage, GamePackage.DataFolder(executableName));
            }

            if (diagnostics.HasErrors())
            {
                return Fail(profile);
            }

            if (!web && !android)
            {
                GamePackager.ArrangeLayout(stage, executableName);
                if (GameTargets.IsWindows(profile.Target))
                {
                    GamePackager.UseOwnWindowsLibraries(stage, EngineLocation.WindowsLibraries(engineRoot));
                }
            }

            if (aot)
            {
                GamePackager.RemoveSymbols(stage, executableName, profile.Configuration == "Release" && project.CrashReporting.SentryDsn is null); // Sentry takes the executable's below
            }
            else if (scripts is not null && !web)
            {
                if (obfuscatedAssembly is not null)
                {
                    File.Copy(obfuscatedAssembly, scriptsAssemblyPath!, overwrite: true); // ship the obfuscated assembly, not the original
                }

                if (!android && project.Content.DlcCode.Count == 0) // DLC code is built against the game's own assembly name
                {
                    scriptsInExecutable = GameCodeMerge.Merge(stage, executableName, scriptsOutput!, scripts.AssemblyName, diagnostics);
                }
                else
                {
                    scriptsAssembly = GamePackager.AddGameCode(archive.Globals, scriptsOutput!, scripts.AssemblyName, stage, profile.Configuration == "Debug", diagnostics);
                }
            }

            if (!web && !android && project.CrashReporting.SentryDsn is not null && profile.Configuration == "Release")
            {
                var symbols = Path.Combine(work, "Symbols");
                var collected = SentrySymbols.Collect(stage, symbols, aot || scriptsInExecutable ? null : scriptsOutput, obfuscatedAssembly is not null);
                LogSymbols(logger, collected, symbols);
                if (await SentrySymbols.UploadAsync(project.CrashReporting, symbols, cancellationToken: cancellationToken).ConfigureAwait(false) is { } upload)
                {
                    diagnostics.Add(upload);
                }
            }

            var map = Path.Combine(work, "ObfuscationReports", SentrySymbols.MapFileName);
            if (obfuscatedAssembly is not null && File.Exists(map) && SentryOf(project, executableName, buildId, profile) is { } release
                && await SentrySymbols.UploadMapAsync(project.CrashReporting, release.Release, map, cancellationToken: cancellationToken).ConfigureAwait(false) is { } mapUpload)
            {
                diagnostics.Add(mapUpload);
            }

            if (!web && GameTargets.IsWindows(profile.Target))
            {
                diagnostics.AddRange(await GamePackager.PublishCrashHandlerAsync(engineRoot, profile, work, stage, aot, version, cancellationToken).ConfigureAwait(false));
            }

            if (modules.Contains("browser"))
            {
                var (browserDiagnostics, browserBytes) = await GamePackager.PublishBrowserHostAsync(engineRoot, profile, work, stage, version: version, cancellationToken: cancellationToken).ConfigureAwait(false);
                diagnostics.AddRange(browserDiagnostics);
                browserHostBytes = browserBytes;
            }

            if (GameTargets.IsWindows(profile.Target) && !diagnostics.HasErrors())
            {
                diagnostics.AddRange(VisualCppRuntime.Ship(stage, Environment.GetEnvironmentVariable(VisualCppRuntime.FolderVariable) is { Length: > 0 } vc ? vc : null));
            }

            if (diagnostics.HasErrors())
            {
                return Fail(profile);
            }

            if (profile.PruneFramework && !web && GamePackager.FrameworkDirectory(stage) is { } framework)
            {
                // Roots: the host, its dependencies, the browser's C++/CLI assemblies and the game's C# code (which the host loads from the archive).
                var roots = Directory.EnumerateFiles(stage, "*.dll")
                    .Concat(Directory.EnumerateFiles(Path.Combine(stage, GamePackage.ManagedFolder), "*.dll"))
                    .Concat(Directory.Exists(Path.Combine(stage, GamePackager.ChromiumFolder)) ? Directory.EnumerateFiles(Path.Combine(stage, GamePackager.ChromiumFolder), "*.dll").Where(GamePackager.IsManaged) : [])
                    .Concat(scriptsOutput is not null && Directory.Exists(scriptsOutput) ? Directory.EnumerateFiles(scriptsOutput, "*.dll") : []);
                var pruned = pruning = FrameworkPruner.Prune(framework, roots);
                var prunedSize = GamePackager.FormatSize(pruned.RemovedBytes);
                LogPruned(logger, pruned.Removed.Count, prunedSize, pruned.Kept);
            }

            if (ReadyToRunCode.Wanted(profile))
            {
                Go(BuildStage.NativeCode);
                LogReadyToRun(logger);
                diagnostics.AddRange(await ReadyToRunCode.CompileAsync(engineRoot, profile, executableName, work, stage, cancellationToken).ConfigureAwait(false));
            }

            Go(BuildStage.Packing);
            packages = archive.Complete();
            foreach (var (package, result) in packages.Zip(archive.Results))
            {
                var ratio = result.OriginalBytes == 0 ? 1.0 : (double)result.StoredBytes / result.OriginalBytes;
                LogPackage(logger, package.File, result.Files, result.OriginalBytes / (1024.0 * 1024.0), result.FileLength / (1024.0 * 1024.0), ratio, result.DuplicateFiles);
            }
        }

        var data = Path.Combine(stage, GamePackage.DataFolder(executableName));
        Directory.CreateDirectory(data);
        foreach (var file in archive.Files)
        {
            File.Move(file, Path.Combine(data, Path.GetFileName(file)));
        }

        var packageList = string.Join(", ", packages.Select(a => $"{a.File} ({a.Entries})"));
        LogPackages(logger, packages.Count, packageList, signer.PublicKey.Id, profile.Encrypt);
        GamePackager.WriteManifest(stage, new GamePackage
        {
            Name = project.Name,
            ExecutableName = executableName,
            Profile = profile.Name,
            Configuration = profile.Configuration,
            BuildId = buildId,
            DevTools = modules.Contains("devtools"),
            Modules = modules,
            ScriptingBackend = profile.ScriptingBackend,
            Target = profile.Target,
            EngineVersion = version.Info.Version,
            Engine = Stamp(version),
            ScriptsAssembly = scriptsAssembly,
            ScriptsInExecutable = scriptsInExecutable,
            Packages = [.. packages],
        }, signer);

        // 4. Validate before touching the output folder.
        Go(BuildStage.Checking);
        LogValidating(logger);
        diagnostics.AddRange(BuildValidator.Validate(stage, ContentKeys.KeyRingFor(project).Add(key)));
        if (diagnostics.HasErrors())
        {
            return Fail(profile);
        }

        // 5. Android: the APK, with the validated data folder in its assets, is the whole output.
        if (android)
        {
            Go(BuildStage.AndroidApp);
            diagnostics.AddRange(await AndroidExport.PublishApkAsync(engineRoot, profile, executableName, project.Window.Title ?? project.Name, apkPackageKey, signer.PublicKey,
                work, data, stage, apkBootstrap!, version, cancellationToken, options.Trial is not null ? null : SentryOf(project, executableName, buildId, profile),
                project.NumericVersion ?? (scriptsAssemblyPath is null ? null : System.Reflection.AssemblyName.GetAssemblyName(scriptsAssemblyPath).Version),
                AndroidIcon.Write(project, Path.Combine(work, "AndroidIcon"), diagnostics), project.Android.Orientation ?? (project.Profile == ProjectProfile.App ? AndroidOrientation.Any : AndroidOrientation.Landscape), options.Trial is null ? project.Android.ApplicationId : AndroidExport.ApplicationId(project), AndroidPermissions.Of(scriptsOutput),
                androidKey, project.Android.GooglePlay && options.Trial is null, options.Trial, profile.Encrypt ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(EmbeddedPackageKey.Encode(key, new byte[16])))) : null, output).ConfigureAwait(false));
            if (diagnostics.HasErrors())
            {
                return Fail(profile);
            }

            if (options.Trial is null)
            {
                Directory.Delete(data, recursive: true);
                androidKey?.Built(AndroidExport.VersionCode(project.NumericVersion));
            }
        }

        cancellationToken.ThrowIfCancellationRequested(); // the last moment: from here on the new game takes the place of the old one
        try
        {
            ReplaceOutput(stage, output);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB409", $"Could not replace the previous build (is the game running, or a window or terminal open in that folder?): {ex.Message}", output));
            return Fail(profile);
        }

        var size = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        var formattedSize = GamePackager.FormatSize(size);
        LogPackaged(logger, formattedSize, output);
        var reportPath = BuildReport.PathFor(output);
        BuildReport.Write(BuildReport.Create(new BuildReportInput(project, profile, compiled!, modules.Contains("devtools"), diagnostics) { PackageDirectory = output, Pruning = pruning, ScriptingBackend = profile.ScriptingBackend, BrowserHostBytes = browserHostBytes, Version = version.Info }), reportPath);
        LogReport(logger, reportPath);

        if (options.TestRunFrames is not null && android)
        {
            diagnostics.Add(BuildDiagnostic.Warning("BRLB130", "Android builds are not test-run; install the APK on a device or emulator (adb install)."));
        }
        else if (options.TestRunFrames is not null && web)
        {
            diagnostics.Add(BuildDiagnostic.Warning("BRLB135", "Browser builds are not test-run; serve the output folder over http and open index.html."));
        }
        else if (options.TestRunFrames is { } frames)
        {
            if (GameTargets.IsWindows(profile.Target) == OperatingSystem.IsWindows())
            {
                Go(BuildStage.TestRun);
                LogTestRun(logger, frames);
                diagnostics.AddRange(await BuildValidator.RunAsync(output, frames, TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false));
            }
            else
            {
                diagnostics.Add(BuildDiagnostic.Warning("BRLB136", $"Test run skipped: a {profile.Target} game does not run on this system."));
            }
        }

        return new BuildResult(!diagnostics.HasErrors(), profile, output, Path.Combine(output, web ? "index.html" : android ? AndroidExport.ApkFile(executableName) : GameTargets.Executable(executableName, profile.Target)), diagnostics, watch.Elapsed) { Bytes = size, Quick = options.Quick };
    }

    /// <summary>
    /// Builds only the content packages of <paramref name="options"/>' profile (<c>brls package build</c>): C# scripts and
    /// content compiled exactly as <see cref="BuildAsync"/> does, written as signed (and encrypted) packages with a signed
    /// manifest into <see cref="BuildOptions.OutputDirectory"/> (default <c>Builds/&lt;profile&gt;-packages</c>), without
    /// the game host. For inspecting what a build ships and for content-only workflows.
    /// </summary>
    public async Task<(string? Directory, IReadOnlyList<ContentPackage> Packages, IReadOnlyList<BuildDiagnostic> Diagnostics)> PackageAsync(string projectPath, BuildOptions options, CancellationToken cancellationToken = default)
    {
        PipelineVersion? version = null;
        try
        {
            var result = await PackageCoreAsync(projectPath, options, v => version = v, cancellationToken).ConfigureAwait(false);
            Complete(version, result.Directory is null ? "failed" : "succeeded");
            return result;
        }
        catch (OperationCanceledException)
        {
            Complete(version, "canceled");
            throw;
        }
        catch (Exception)
        {
            Complete(version, "failed");
            throw;
        }
    }

    private async Task<(string? Directory, IReadOnlyList<ContentPackage> Packages, IReadOnlyList<BuildDiagnostic> Diagnostics)> PackageCoreAsync(string projectPath, BuildOptions options, Action<PipelineVersion> started, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var diagnostics = new List<BuildDiagnostic>();
        if (LoadProject(projectPath, diagnostics) is not { } project || ResolveProfile(project, options, diagnostics) is not { } profile)
        {
            return (null, [], diagnostics);
        }

        var key = ContentKeys.LoadOrCreate(project, diagnostics);
        using var signer = SigningKeys.Resolve(project, profile, options.SigningKey, diagnostics);
        if (key is null || signer is null)
        {
            return (null, [], diagnostics);
        }

        var output = Path.GetFullPath(options.OutputDirectory ?? Path.Combine(project.RootDirectory, "Builds", profile.Name + "-packages"));
        var work = Path.Combine(project.RootDirectory, "Library", "Build", profile.Name + "-packages");
        DeleteDirectory(work);
        Directory.CreateDirectory(work);
        string engineRoot;
        try
        {
            engineRoot = EngineLocation.FindRoot();
        }
        catch (DirectoryNotFoundException ex)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB106", ex.Message));
            return (null, [], diagnostics);
        }

        if (PipelineVersion.Begin(engineRoot, $"packages:{project.Name}", Context(project, profile), Path.Combine(work, "Version"), options.VersionVariables, diagnostics) is not { } version)
        {
            return (null, [], diagnostics);
        }

        started(version);
        diagnostics.AddRange(ContentCompiler.CreateMissingMetas(project));
        diagnostics.AddRange(ContentCompiler.ImportModels(project));

        var registry = EngineModuleSet.CreateRegistry();
        GameCode? code = null;
        string? scriptsOutput = null;
        string? scriptsAssemblyPath = null;
        ScriptProject? scripts = project.Scripts?.Project is { Length: > 0 } ? ScriptProject.For(project) : null;
        if (scripts is not null)
        {
            scriptsOutput = Path.Combine(work, "Scripts");
            LogCompilingScripts(logger, scripts.AssemblyName, profile.Configuration);
            var build = await ScriptCompiler.BuildAsync(scripts, profile.Configuration, scriptsOutput, profile.Target, cancellationToken).ConfigureAwait(false);
            scriptsAssemblyPath = build.AssemblyPath;
            diagnostics.AddRange(build.Diagnostics.Select(BuildDiagnostic.FromScript));
            if (!build.Succeeded || (code = DevelopmentScripts.LoadAndRegister(build.AssemblyPath!, registry, diagnostics)) is null || diagnostics.HasErrors())
            {
                return (null, [], diagnostics);
            }
        }

        var buildId = BuildIdentity.Compute(project, profile, scriptsOutput, version.SourceIdentity, profile.Encrypt ? key.IdText : "plain", signer.PublicKey.Id);
        var staged = Path.Combine(work, "Packages");
        Directory.CreateDirectory(staged);
        IReadOnlyList<ContentPackage> packages;
        string? scriptsAssembly = null;
        using (var writer = new ContentPackageWriter(staged, new ContentPackageOptions(
            buildId, profile.Encrypt ? key : null, signer, profile.Compression, profile.CompressionByExtension,
            PackageProperties(project, profile, version))))
        {
            try
            {
                ApplyDevToolsDefault(project, profile);
                diagnostics.AddRange(ContentCompiler.Compile(project, registry, writer, scriptsAssemblyPath, target: profile.Target, cancellationToken: cancellationToken).Diagnostics);
            }
            finally
            {
                if (code is not null)
                {
                    DevelopmentScripts.Unload(code, registry);
                }
            }

            if (diagnostics.HasErrors())
            {
                return (null, [], diagnostics);
            }

            if (scripts is not null)
            {
                scriptsAssembly = GamePackager.AddGameCode(writer.Globals, scriptsOutput!, scripts.AssemblyName, staged, profile.Configuration == "Debug", diagnostics);
            }

            packages = writer.Complete();
        }

        DeleteDirectory(output);
        Directory.CreateDirectory(output);
        foreach (var file in Directory.EnumerateFiles(staged))
        {
            File.Move(file, Path.Combine(output, Path.GetFileName(file)));
        }

        new GamePackage
        {
            Name = project.Name,
            ExecutableName = profile.ExecutableName ?? GamePackage.ExecutableNameFor(project.Name),
            Profile = profile.Name,
            Configuration = profile.Configuration,
            BuildId = buildId,
            SigningKeyId = signer.PublicKey.Id,
            Target = profile.Target,
            EngineVersion = version.Info.Version,
            Engine = Stamp(version),
            ScriptingBackend = profile.ScriptingBackend,
            ScriptsAssembly = scriptsAssembly,
            Packages = [.. packages],
        }.Save(output, signer);
        return (output, packages, diagnostics);
    }

    /// <summary>What a pipeline build of the profile produces, for its version metadata.</summary>
    internal static Versioning.BuildContext Context(GameProject project, BuildProfile profile) => new()
    {
        Configuration = profile.Configuration,
        TargetPlatform = profile.Target,
        TargetFramework = $"net{Environment.Version.Major}.{Environment.Version.Minor}",
        Profile = project.Profile?.Id(),
        ScriptingBackend = profile.ScriptingBackend,
        GraphicsBackend = "vulkan",
    };

    private static Dictionary<string, string> PackageProperties(GameProject project, BuildProfile profile, PipelineVersion version) =>
        new(version.PackageProperties) { ["game"] = project.Name, ["target"] = profile.Target, ["profile"] = profile.Name };

    /// <summary>The engine build recorded in the manifest (signed with it).</summary>
    internal static EngineBuildStamp Stamp(PipelineVersion version) => new()
    {
        Version = version.Info.Version,
        FileVersion = version.Info.FileVersion,
        BuildId = version.Info.BuildId,
        Commit = version.Info.Source.Commit,
        Dirty = version.Info.Source.Dirty,
        TimestampUtc = version.Info.TimestampUtc.UtcDateTime,
        Channel = version.Info.Channel,
    };

    /// <summary>
    /// What a build of <paramref name="options"/>' profile would contain and why, without packaging: C# scripts compiled,
    /// content analysed and modules resolved exactly as <see cref="BuildAsync"/> does (<c>brls build analyze</c>).
    /// </summary>
    /// <returns>The report (see <see cref="BuildReport"/>; no sizes), or null when the project does not get that far.</returns>
    public async Task<(Newtonsoft.Json.Linq.JObject? Report, IReadOnlyList<BuildDiagnostic> Diagnostics)> AnalyzeAsync(string projectPath, BuildOptions options, CancellationToken cancellationToken = default)
    {
        var (project, profile, content, diagnostics) = await AnalyzeContentAsync(projectPath, options, cancellationToken).ConfigureAwait(false);
        return content?.Modules is null ? (null, diagnostics)
            : (BuildReport.Create(new BuildReportInput(project!, profile!, content, content.Modules.IsEnabled("devtools"), diagnostics) { ScriptingBackend = profile!.ScriptingBackend }), diagnostics);
    }

    /// <summary>The content a build of the profile would compile, without writing anything (<c>brls build analyze</c>, <c>brls package analyze</c>).</summary>
    public async Task<(GameProject? Project, BuildProfile? Profile, ContentResult? Content, List<BuildDiagnostic> Diagnostics)> AnalyzeContentAsync(string projectPath, BuildOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var diagnostics = new List<BuildDiagnostic>();
        if (LoadProject(projectPath, diagnostics) is not { } project || ResolveProfile(project, options, diagnostics) is not { } profile)
        {
            return (null, null, null, diagnostics);
        }

        diagnostics.AddRange(ContentCompiler.ImportModels(project));
        var registry = EngineModuleSet.CreateRegistry();
        var code = await DevelopmentScripts.LoadAsync(project, registry, file => LogCompilingScripts(logger, file, "Debug"), cancellationToken).ConfigureAwait(false);
        diagnostics.AddRange(code.Diagnostics);
        if (!code.Succeeded)
        {
            return (project, profile, null, diagnostics);
        }

        try
        {
            ApplyDevToolsDefault(project, profile);
            var content = ContentCompiler.Compile(project, registry, output: null, code.Code?.MainAssembly.Location is { Length: > 0 } location ? location : null, target: profile.Target, cancellationToken: cancellationToken);
            diagnostics.AddRange(content.Diagnostics);
            return (project, profile, content, diagnostics);
        }
        finally
        {
            if (code.Code is not null)
            {
                DevelopmentScripts.Unload(code.Code, registry);
            }
        }
    }

    /// <summary>devtools is a module like the others; without a project switch, Debug builds switch it on.</summary>
    private static void ApplyDevToolsDefault(GameProject project, BuildProfile profile)
    {
        if (GamePackager.IncludesDevTools(profile, project))
        {
            project.Modules["devtools"] = true;
        }
    }

    /// <summary>Everything a build checks, without producing output: project, profiles, C# scripts, assets, .brlss scripts, scenes.</summary>
    public async Task<IReadOnlyList<BuildDiagnostic>> ValidateProjectAsync(string projectPath, CancellationToken cancellationToken = default)
    {
        var diagnostics = new List<BuildDiagnostic>();
        if (LoadProject(projectPath, diagnostics) is not { } project)
        {
            return diagnostics;
        }

        diagnostics.AddRange(ContentCompiler.CreateMissingMetas(project));
        diagnostics.AddRange(ContentCompiler.ImportModels(project));
        var registry = EngineModuleSet.CreateRegistry();
        var code = await DevelopmentScripts.LoadAsync(project, registry, file => LogCompilingScripts(logger, file, "Debug"), cancellationToken).ConfigureAwait(false);
        diagnostics.AddRange(code.Diagnostics);
        if (!code.Succeeded)
        {
            return diagnostics;
        }

        try
        {
            var content = ContentCompiler.Compile(project, registry, output: null, code.Code?.MainAssembly.Location is { Length: > 0 } location ? location : null, cancellationToken: cancellationToken);
            diagnostics.AddRange(content.Diagnostics);
            LogContent(logger, content.AssetCount, content.ScriptCount, content.Shaders);
            LogUsage(logger, content);
        }
        finally
        {
            if (code.Code is not null)
            {
                DevelopmentScripts.Unload(code.Code, registry);
            }
        }

        return diagnostics;
    }

    /// <summary>The named profile, else the first with the requested configuration, else "release"; then command-line overrides.</summary>
    public static BuildProfile? ResolveProfile(GameProject project, BuildOptions options, List<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(diagnostics);
        var profiles = project.EffectiveBuildProfiles;
        string? configuration = null;
        if (options.Configuration is { } requested)
        {
            configuration = BuildProfile.Configurations.FirstOrDefault(c => c.Equals(requested, StringComparison.OrdinalIgnoreCase));
            if (configuration is null)
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB102", $"Unknown configuration '{requested}'; use {string.Join(" or ", BuildProfile.Configurations)}."));
                return null;
            }
        }

        BuildProfile? profile;
        if (options.Profile is { } name)
        {
            profile = profiles.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (profile is null)
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB101", $"No build profile '{name}'; the project has: {string.Join(", ", profiles.Select(p => p.Name))}.", project.ProjectFile));
                return null;
            }
        }
        else
        {
            profile = configuration is not null
                ? profiles.FirstOrDefault(p => p.Configuration == configuration) ?? new BuildProfile { Name = configuration.ToLowerInvariant(), Configuration = configuration }
                : profiles.FirstOrDefault(p => p.Name.Equals("release", StringComparison.OrdinalIgnoreCase)) ?? profiles[0];
        }

        profile = profile.Clone();
        if (configuration is not null)
        {
            profile.Configuration = configuration;
        }

        if (options.ScriptingBackend is { } backend)
        {
            profile.ScriptingBackend = backend.ToLowerInvariant();
        }

        if (!BuildProfile.ScriptingBackends.Contains(profile.ScriptingBackend))
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB111", profile.ScriptingBackend == "il2cpp"
                ? "There is no il2cpp backend: Borealise.Engine does not translate IL to C++ (Unity's IL2CPP is part of the Unity editor and cannot be reused). Use \"aot\" for a native executable; see docs/architecture/il2cpp-aot-pipeline.md."
                : $"Unknown scripting backend '{profile.ScriptingBackend}'; use {string.Join(" or ", BuildProfile.ScriptingBackends)}."));
            return null;
        }

        if (options.Target is { } requestedTarget)
        {
            var target = requestedTarget.Equals("web", StringComparison.OrdinalIgnoreCase) ? WebExport.Target : requestedTarget;
            if (!BuildProfile.SupportedTargets.Contains(target))
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB103", $"Target '{target}' is not supported; supported: {string.Join(", ", BuildProfile.SupportedTargets)}."));
                return null;
            }

            profile.Target = target;
        }

        if (options.Quick)
        {
            (profile.Compression, profile.ReadyToRun, profile.OutputDirectory) = (IO.Packages.PackageCompression.Fast, false, Path.Combine("Builds", "quick"));
            profile.CompressionByExtension.Clear();
        }

        return profile;
    }

    private static GameProject? LoadProject(string projectPath, List<BuildDiagnostic> diagnostics)
    {
        try
        {
            return WithProfile(GameProject.Load(projectPath), diagnostics);
        }
        catch (SerializationException ex)
        {
            diagnostics.AddRange(ex.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => BuildDiagnostic.FromSerialization("BRLB100", d, ex.SourceName)));
            if (!diagnostics.HasErrors())
            {
                diagnostics.Add(BuildDiagnostic.Error("BRLB100", ex.Message, ex.SourceName));
            }
        }
        catch (FileNotFoundException ex)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB100", ex.Message, projectPath));
        }

        return null;
    }

    /// <summary>
    /// A project from before profiles builds with its inferred profile (BRLB110, without changing the project file);
    /// mixed 2D and 3D content stops the build (BRLB109) until the profile is chosen. Then the project's modules are
    /// resolved; any module error (BRLB6xx) stops the build.
    /// </summary>
    private static GameProject? WithProfile(GameProject project, List<BuildDiagnostic> diagnostics)
    {
        try
        {
            var resolution = ProjectProfileMigration.Resolve(project);
            if (resolution.Inference is { } inference)
            {
                diagnostics.Add(BuildDiagnostic.Warning("BRLB110", $"The project has no profile; building as {resolution.Profile.DisplayName()}. {inference.Describe()} Save it with `brls migrate`.", project.ProjectFile));
                project.Profile = resolution.Profile;
            }

            // Module problems (BRLB6xx): unknown, incompatible or required-but-disabled modules, and content of modules the project does not have.
            var errors = ProjectModules.Validate(project).Diagnostics.Where(d => d.Severity == ModuleSeverity.Error)
                .Select(d => BuildDiagnostic.Error(d.Code, d.Message, project.ProjectFile)).ToList();
            diagnostics.AddRange(errors);
            return errors.Count == 0 ? project : null;
        }
        catch (ProfileConflictException ex)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB109", ex.Message, project.ProjectFile));
            return null;
        }
    }

    /// <summary>An Android build's output: its APK alone or with the bundle for Google Play, and the build report beside the folder.</summary>
    private static bool IsAndroidBuild(string output) =>
        File.Exists(BuildReport.PathFor(output)) && Directory.EnumerateFileSystemEntries(output).All(e => Path.GetExtension(e).ToUpperInvariant() is ".APK" or ".AAB" && File.Exists(e));

    /// <summary>Refuses output folders that would destroy something other than a previous build.</summary>
    private static string? ResolveOutput(GameProject project, BuildProfile profile, BuildOptions options, List<BuildDiagnostic> diagnostics)
    {
        string output;
        try
        {
            output = options.OutputDirectory is { } custom
                ? Path.GetFullPath(custom)
                : project.ResolveProjectFile(profile.OutputDirectory ?? Path.Combine("Builds", profile.Name));
        }
        catch (ArgumentException ex)
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB104", ex.Message));
            return null;
        }

        if (IsSameOrUnder(project.RootDirectory, output) || IsSameOrUnder(output, project.AssetsDirectory) || IsSameOrUnder(output, Path.Combine(project.RootDirectory, "Library")))
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB104", $"Output folder '{output}' overlaps the project's own files; choose a folder such as Builds/<profile>."));
            return null;
        }

        if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()
            && GamePackage.FindDataDirectory(output) is null && !IsAndroidBuild(output))
        {
            diagnostics.Add(BuildDiagnostic.Error("BRLB104", $"Output folder '{output}' is not empty and does not contain a previous build; refusing to overwrite it."));
            return null;
        }

        return output;
    }

    /// <summary>True if <paramref name="path"/> is <paramref name="ancestor"/> or lies inside it.</summary>
    private static bool IsSameOrUnder(string path, string ancestor)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(ancestor), Path.GetFullPath(path));
        return relative == "." || (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative));
    }

    private static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <summary>
    /// Swaps the staged build in. The previous build is first moved aside in one step, which fails without changing
    /// anything if a file in it is in use; if the new build cannot be moved in, the previous one is put back.
    /// </summary>
    private static void ReplaceOutput(string stage, string output)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var previous = Directory.Exists(output) ? output + ".previous" : null;
        if (previous is not null)
        {
            DeleteDirectory(previous);
            Directory.Move(output, previous);
        }

        try
        {
            if (string.Equals(Path.GetPathRoot(stage), Path.GetPathRoot(output), StringComparison.OrdinalIgnoreCase))
            {
                Directory.Move(stage, output);
            }
            else
            {
                CopyDirectory(stage, output);
                DeleteDirectory(stage);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DeleteDirectory(output);
            if (previous is not null)
            {
                Directory.Move(previous, output);
            }

            throw;
        }

        if (previous is not null)
        {
            DeleteDirectory(previous);
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    /// <summary>The game's Sentry project as its hosts are stamped with it: the release is the game and the build id.</summary>
    private static CrashReporting.SentryTarget? SentryOf(GameProject project, string executableName, Guid buildId, BuildProfile profile) =>
        project.CrashReporting.SentryDsn is { } dsn ? new CrashReporting.SentryTarget(dsn, $"{executableName}@{buildId:N}", profile.Name) : null;

    [LoggerMessage(EventId = 8034, Level = LogLevel.Information, Message = "{Count} symbol files kept out of the game for Sentry, in {Directory}")]
    private static partial void LogSymbols(ILogger logger, int count, string directory);

    [LoggerMessage(EventId = 8000, Level = LogLevel.Information, Message = "Building '{Project}' with profile '{Profile}' ({Configuration}, {Target})")]
    private static partial void LogBuilding(ILogger logger, string project, string profile, string configuration, string target);

    [LoggerMessage(EventId = 8001, Level = LogLevel.Information, Message = "Compiling C# scripts {Scripts} ({Configuration})")]
    private static partial void LogCompilingScripts(ILogger logger, string scripts, string configuration);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Information, Message = "Compiled content: {Assets} assets, {Scripts} .brlss scripts, {Shaders} shader stages precompiled")]
    private static partial void LogContent(ILogger logger, int assets, int scripts, int shaders);

    [LoggerMessage(EventId = 8032, Level = LogLevel.Information, Message = "Obfuscated the game assembly: {Types} component types renamed. Rename map (keep private): {MappingPath}")]
    private static partial void LogObfuscated(ILogger logger, int types, string? mappingPath);

    [LoggerMessage(EventId = 8033, Level = LogLevel.Warning, Message = "Obfuscation: {Warning}")]
    private static partial void LogObfuscationWarning(ILogger logger, string warning);

    private static void LogUsage(ILogger logger, ContentResult content)
    {
        if (content is { Usage: { } usage, Modules: { } modules })
        {
            var ids = string.Join(", ", modules.Modules.Select(m => m.Id));
            LogModules(logger, ids, usage.Stripped.Count);
        }
    }

    [LoggerMessage(EventId = 8030, Level = LogLevel.Information, Message = "Engine version {Version}, build id {BuildId}")]
    private static partial void LogEngineVersion(ILogger logger, string version, Guid buildId);

    [LoggerMessage(EventId = 8031, Level = LogLevel.Warning, Message = "Build {Version} could not be recorded as {Result} in the build state: {Problem}")]
    private static partial void LogBuildStateFailed(ILogger logger, string version, string result, string problem);

    [LoggerMessage(EventId = 8012, Level = LogLevel.Information, Message = "Build report: {Path}")]
    private static partial void LogReport(ILogger logger, string path);

    [LoggerMessage(EventId = 8011, Level = LogLevel.Information, Message = "Framework: {Removed} unreachable files removed ({Size}), {Kept} assemblies kept")]
    private static partial void LogPruned(ILogger logger, int removed, string size, int kept);

    [LoggerMessage(EventId = 8013, Level = LogLevel.Information, Message = "Compiling the game's code ahead of time (ReadyToRun)")]
    private static partial void LogReadyToRun(ILogger logger);

    [LoggerMessage(EventId = 8010, Level = LogLevel.Information, Message = "Modules: {Modules}; {Stripped} unused assets not shipped")]
    private static partial void LogModules(ILogger logger, string modules, int stripped);

    [LoggerMessage(EventId = 8007, Level = LogLevel.Information, Message = "Content split into {Count} packages: {Packages} (signed by {Signer}, encrypted: {Encrypted})")]
    private static partial void LogPackages(ILogger logger, int count, string packages, string signer, bool encrypted);

    [LoggerMessage(EventId = 8019, Level = LogLevel.Information, Message = "  {Package}: {Files} files, {Original:0.0} MB -> {Stored:0.0} MB ({Ratio:P0}), {Duplicates} duplicates shared")]
    private static partial void LogPackage(ILogger logger, string package, int files, double original, double stored, double ratio, int duplicates);

    [LoggerMessage(EventId = 8003, Level = LogLevel.Information, Message = "Publishing {Executable} ({Target}, private .NET runtime)")]
    private static partial void LogPublishing(ILogger logger, string executable, string target);

    [LoggerMessage(EventId = 8004, Level = LogLevel.Information, Message = "Validating package")]
    private static partial void LogValidating(ILogger logger);

    [LoggerMessage(EventId = 8005, Level = LogLevel.Information, Message = "Packaged {Size} into {Output}")]
    private static partial void LogPackaged(ILogger logger, string size, string output);

    [LoggerMessage(EventId = 8006, Level = LogLevel.Information, Message = "Test run: {Frames} frames")]
    private static partial void LogTestRun(ILogger logger, int frames);
}

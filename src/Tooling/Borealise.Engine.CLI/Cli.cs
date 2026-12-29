// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Build;
using Borealise.Engine.Galaxy.Server;
using Borealise.Engine.Build.ArtImport;
using Borealise.Engine.Build.Blocks;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Graphics.Vulkan.ShaderCompilation;

namespace Borealise.Engine.CLI;

/// <summary>
/// <c>brls</c> commands. Each command only parses arguments and reports results; project creation, build
/// orchestration, packaging and validation live in Borealise.Engine.Build.
/// </summary>
public static class Cli
{
    public const int Ok = 0;
    public const int Failed = 1;
    public const int UsageError = 64;

    public const string Usage = """
        Usage: brls <command> [options]

          --version             The engine build: version, commit, build id, date, configuration
          version [--json] [--verbose]
                                The same as --version; --json: complete metadata; --verbose: also the build host and what
                                the next build of this engine tree would get (eng/version.json, Git state, build counter)
          new <Name> --profile 2d|3d|app [--template <id>] [--path <parent folder>]
                                Create a 2D, 3D or app project (its empty template, or a template of that profile; see `brls new --list`)
          sln <project>           Write a Visual Studio solution (.sln) for the project, so it opens from a double-click
          modules list [project]  Engine modules: profiles, activation, dependencies (and their status in the project)
          modules validate <project>
                                Resolve the project's modules and check its scenes use only components of enabled modules
          modules graph <project> The project's modules in startup order, their dependencies, and the modules it does not have
          migrate <project> [--profile 2d|3d]
                                Save the profile of a project made before profiles (inferred from its scenes; required when they mix 2D and 3D)
          editor [project] [--frames N]
                                Open the project in the editor; without one, the Project Hub (--frames: close after N frames)
          texts <project> [language...]
                                Collect what there is to translate into Assets/Texts.csv, a table for any spreadsheet
                                (the game's own language first: brls texts . en pl de)
          host [folder]         Rooms for playing together, and a web build at the same address: brls host Builds/web
                                [--port 7777] [--players 16: most in one room]
          blocks <project> [--port N] [--compile]
                                Program the game with blocks, in the browser (--compile only writes their scripts again)
          import <project> [file...]
                                Turn Aseprite files, Tiled maps and LDtk worlds in Assets into sprites, animations and
                                prefabs (all of them, or the files named; the editor does it by itself)
          run <project> [--frames N] [--screenshot file.png] [--profile report.txt] [--wait-for-debugger]
                                Play the project from its sources
          server <project> [--port N] [--tick-rate N]
                                Run the project's startup scene as a headless dedicated server (no window), hosting a
                                NetworkServer for clients to connect to (default port 7777, 60 Hz); Ctrl+C stops it
          build <project> [--profile name] [--configuration debug|release] [--target win-x64]
                          [--output folder] [--signing-key key.pem] [--run [frames]]
                          [--quick] [--obfuscate [--obfuscate-scheme letters|unicode]]
                                Export a standalone game (default: the "release" profile into Builds/<profile>)
                                --quick is for trying the game: built sooner, bigger and slower to start, into Builds/quick
                                --obfuscate renames the game's code (JIT exports; seed: BRLS_OBFUSCATION_SEED)
          tools android [--accept-licenses]
          tools android-key <project>
                                Get what Android builds need: .NET's android workload, Google's Android SDK and a JDK
          android devices       Phones that are connected
          android run <project> [--device <serial>] [--remove]
                                Try the game on a phone, with its log here (--remove: first remove the app that is there, with its saves)
          android pair <address> <code>
          android connect <address>
                                A phone over Wi-Fi, with what its "Wireless debugging" screen shows
          package build <project> [--profile name] [--configuration ...] [--output folder] [--signing-key key.pem]
                                Build only the content packages (.brlspack) and their signed manifest
          package inspect <file.brlspack> [--project <project>] [--entries]
                                Header, signature, encryption and contents of a package
          package verify <file.brlspack | exported game> [--project <project>] [--trust key.pem]
                                Check signatures and every chunk of a package (or validate a whole game)
          package analyze <project> [--profile name]
                                What each package of a build would hold: sizes, duplicates, stripped assets
          package extract <file.brlspack> --output <folder> [--project <project>]
                                Developer tool: write a package's files to a folder (not an editable project)
          package keys <project> [--rotate] [--new-signing-key key.pem]
                                Show the project's encryption key and signing keys; rotate the key; create a release signing key
          package dlc <project> --folder <Assets/...> --name <Name> [--output dir] [--signing-key key.pem] [--separate-key] [--obfuscate [--obfuscate-scheme letters|unicode]]
                                Package one folder's assets as DLC for <Game>_Data/DLC (own key with --separate-key, for a server)
                                --obfuscate renames the DLC's own code (JIT DLC; the DLC must target the engine API, not the game's renamed script types)
          package bundle <project> --root <Assets/...prefab> --kind <kind> --name <Name> [--provided folder,...] [--allow type,...] [--output dir]
                                Package a prefab and what it references as a content bundle (.brlsbundle: no code, loaded at run time)
                                --provided: folders whose assets the game already ships (an SDK's shared assets): referenced, not packaged
                                --allow: asset types the game accepts beyond plain data (CilAssembly: sandboxed scripts); never .brlss
          package editor <folder> --name <Name> --version <v> [--description text] [--output file.brlsbundle]
                                Package a kit for the editor (.brlsbundle of kind brls.package): the folder's Assets/<Name>, Scripts/<Name>, Editor/<Name>
          package import <project> --file <package.brlsbundle> [--take-new all | file,...]
                                Import an editor package into a project (its C# code runs in the editor: only packages you trust)
                                What you changed in an earlier version of it stays; --take-new: files to have from the package instead
          package benchmark <exported game> [--project <project>] [--no-repack]
                                Read times from the packages against the same files on disk, and each compression profile
          validate <project | exported game folder> [--run [frames]]
                                Check a project, or an exported game, without building

        <project> is a .brlsproj file or the folder containing it.
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output, ILoggerFactory loggerFactory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            output.WriteLine(Usage);
            return args.Length == 0 ? UsageError : Ok;
        }

        if (args[0] == "--version")
        {
            output.Write(EngineVersion.Describe());
            return Ok;
        }

        CommandLine command;
        try
        {
            command = args[0] switch
            {
                "new" => CommandLine.Parse(args, ["--profile", "--template", "--path"], ["--list"]),
                "sln" => CommandLine.Parse(args, [], []),
                "migrate" => CommandLine.Parse(args, ["--profile"], []),
                "modules" => CommandLine.Parse(args, [], []),
                "editor" => CommandLine.Parse(args, ["--frames"], []),
                "run" => CommandLine.Parse(args, ["--frames", "--screenshot", "--profile"], ["--gpu-validation", "--wait-for-debugger"]),
                "blocks" => CommandLine.Parse(args, ["--port"], ["--compile"]),
                "import" or "texts" => CommandLine.Parse(args, [], []),
                "server" => CommandLine.Parse(args, ["--port", "--tick-rate"], []),
                "host" => CommandLine.Parse(args, ["--port", "--players"], []),
                "build" when args.Length > 1 && args[1] == "analyze" => CommandLine.Parse(["analyze", .. args[2..]], ["--profile", "--configuration", "--target", "--scripting-backend", "--json"], []),
                "build" => CommandLine.Parse(args, ["--profile", "--configuration", "--target", "--output", "--scripting-backend", "--signing-key", "--obfuscate-scheme"], ["--obfuscate", "--quick"], optionalValues: ["--run"]),
                "package" => CommandLine.Parse(args, ["--profile", "--configuration", "--target", "--output", "--signing-key", "--project", "--trust", "--new-signing-key", "--folder", "--name", "--obfuscate-scheme", "--root", "--kind", "--provided", "--allow", "--version", "--description", "--file", "--take-new"], ["--entries", "--rotate", "--no-repack", "--separate-key", "--obfuscate"]),
                "validate" => CommandLine.Parse(args, [], [], optionalValues: ["--run"]),
                "tools" => CommandLine.Parse(args, [], ["--accept-licenses"]),
                "android" => CommandLine.Parse(args, ["--device"], ["--remove"]),
                "version" => CommandLine.Parse(args, [], ["--json", "--verbose"]),
                _ => throw new FormatException($"Unknown command '{args[0]}'."),
            };
        }
        catch (FormatException ex)
        {
            output.WriteLine($"error: {ex.Message}\n\n{Usage}");
            return UsageError;
        }

        try
        {
            return command.Name switch
            {
                "new" => New(command, output),
                "sln" => Sln(command, output),
                "migrate" => Migrate(command, output),
                "modules" => ModulesCommand(command, output),
                "editor" => await EditorAsync(command, output, cancellationToken).ConfigureAwait(false),
                "run" => Run(command, loggerFactory),
                "import" => ImportArt(command, output),
                "texts" => Texts(command, output),
                "blocks" => await BlocksAsync(command, output, cancellationToken).ConfigureAwait(false),
                "host" => await HostAsync(command, output, loggerFactory, cancellationToken).ConfigureAwait(false),
                "server" => await ServerAsync(command, loggerFactory, cancellationToken).ConfigureAwait(false),
                "build" => await BuildAsync(command, output, loggerFactory, cancellationToken).ConfigureAwait(false),
                "analyze" => await AnalyzeAsync(command, output, loggerFactory, cancellationToken).ConfigureAwait(false),
                "package" => await PackageCommand.RunAsync(command, output, loggerFactory, cancellationToken).ConfigureAwait(false),
                "tools" => await ToolsAsync(command, output, cancellationToken).ConfigureAwait(false),
                "android" => await AndroidCommand.RunAsync(command, output, loggerFactory, cancellationToken).ConfigureAwait(false),
                "version" => VersionCommand.Run(command, output),
                _ => await ValidateAsync(command, output, loggerFactory, cancellationToken).ConfigureAwait(false),
            };
        }
        catch (FormatException ex)
        {
            output.WriteLine($"error: {ex.Message}");
            return UsageError;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidDataException or UnauthorizedAccessException or Serialization.SerializationException)
        {
            output.WriteLine($"error: {ex.Message}");
            return Failed;
        }
    }

    private static async Task<int> ToolsAsync(CommandLine command, TextWriter output, CancellationToken cancellationToken)
    {
        if (command.Positional is ["android-key", var game])
        {
            var project = GameProject.Load(game);
            var key = AndroidKey.For(AndroidExport.ApplicationId(project));
            if (!key.Exists && await key.CreateAsync(project.Name, cancellationToken).ConfigureAwait(false) is { } wrong)
            {
                output.WriteLine($"error: {wrong}");
                return Failed;
            }

            output.WriteLine($"The key of {AndroidExport.ApplicationId(project)} is in {key.Folder}.\nKeep a copy in a safe place: without it nobody gets updates of the game.");
            return Ok;
        }

        if (command.Positional is not ["android"])
        {
            throw new FormatException("Say which tools: brls tools android, or brls tools android-key <project>");
        }

        var engineRoot = EngineLocation.FindRoot();
        if (await AndroidTools.MissingAsync(engineRoot, cancellationToken).ConfigureAwait(false) is not { Count: > 0 } missing)
        {
            output.WriteLine($"Everything for Android builds is there: {AndroidTools.Sdk}, {AndroidTools.Jdk}");
            return Ok;
        }

        output.WriteLine($"Missing for Android builds: {string.Join(", ", missing)}. Together {AndroidTools.Size}.");
        if (!command.Has("--accept-licenses"))
        {
            output.WriteLine($"Google asks you to agree to its licences first: {AndroidTools.Licenses}\nWhen you do, run: brls tools android --accept-licenses");
            return Failed;
        }

        if (await AndroidTools.InstallAsync(engineRoot, output.WriteLine, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            output.WriteLine($"error: {failed}");
            return Failed;
        }

        output.WriteLine("Ready. Build with: brls build <project> --target android");
        return Ok;
    }

    private static int New(CommandLine command, TextWriter output)
    {
        var engineRoot = EngineLocation.FindRoot();
        var templates = ProjectTemplates.List(EngineLocation.TemplatesDirectory(engineRoot));
        if (command.Has("--list"))
        {
            foreach (var t in templates)
            {
                output.WriteLine($"  {t.Id,-13} {t.Profile.DisplayName(),-3} {t.Description}");
            }

            return Ok;
        }

        var name = command.Single("project name");
        ProjectProfile? profile = command.Value("--profile") is { } text ? ProjectProfiles.Parse(text) : null;
        var id = command.Value("--template") ?? (profile is { } p ? ProjectTemplates.DefaultTemplateId(p)
            : throw new FormatException("Choose the project's profile: --profile 2d or --profile 3d, or --profile app for a program with an interface and no world."));
        var template = templates.FirstOrDefault(t => t.Id == id)
            ?? throw new FormatException($"Unknown template '{id}'; available: {string.Join(", ", templates.Select(t => t.Id))}.");
        if (profile is { } wanted && wanted != template.Profile)
        {
            throw new FormatException($"Template '{template.Id}' is {template.Profile.DisplayName()}, not {wanted.DisplayName()}.");
        }

        var target = Path.GetFullPath(Path.Combine(command.Value("--path") ?? ".", ProjectTemplates.IsValidName(name) ? GamePackage.ExecutableNameFor(name) : name));
        var file = ProjectTemplates.Create(template, name, target, engineRoot);
        var solution = SolutionFile.Write(target);
        output.WriteLine($"Created {template.Profile.DisplayName()} project {file} from '{template.Id}'.\nOpen {Path.GetFileName(solution)} in Visual Studio, or: brls run \"{target}\"  or  brls editor \"{target}\"");
        return Ok;
    }

    private static int Sln(CommandLine command, TextWriter output)
    {
        var directory = Path.GetFullPath(command.Single("project"));
        if (File.Exists(directory))
        {
            directory = Path.GetDirectoryName(directory)!;
        }

        var solution = SolutionFile.Write(directory);
        output.WriteLine($"Wrote {solution}");
        return Ok;
    }

    private static int ModulesCommand(CommandLine command, TextWriter output)
    {
        var verb = command.Positional.Count > 0 ? command.Positional[0] : throw new FormatException("Use: brls modules list [project] | validate <project> | graph <project>.");
        if (verb is not ("list" or "validate" or "graph"))
        {
            throw new FormatException($"Unknown modules command '{verb}'; use list, validate or graph.");
        }

        var path = command.Positional.Count switch
        {
            1 when verb == "list" => null,
            2 => command.Positional[1],
            _ => throw new FormatException(verb == "list" ? "Use: brls modules list [project]." : $"Use: brls modules {verb} <project>."),
        };

        var catalog = ModuleCatalog.Builtin;
        if (path is null)
        {
            output.Write(ModuleReports.List(catalog));
            return Ok;
        }

        GameProject project;
        try
        {
            project = GameProject.Load(path);
            if (verb == "list")
            {
                output.Write(ModuleReports.List(catalog, ProjectModules.Resolve(project), project.Name));
                return Ok;
            }

            if (verb == "graph")
            {
                var resolution = ProjectModules.Resolve(project);
                output.Write(ModuleReports.Graph(resolution, project.Name));
                return resolution.Succeeded ? Ok : Failed;
            }

            var (resolved, diagnostics) = ProjectModules.Validate(project);
            output.Write(ModuleReports.Validate(resolved, diagnostics, project.Name));
            return diagnostics.Any(d => d.Severity == ModuleSeverity.Error) ? Failed : Ok;
        }
        catch (Exception ex) when (ex is Serialization.SerializationException or ProfileConflictException)
        {
            output.WriteLine($"error: {ex.Message}");
            return Failed;
        }
    }

    /// <summary>The Blocks page without an editor, or the scripts of all blocks written again.</summary>
    /// <summary>brls texts &lt;project&gt; [language...]: the table of what there is to translate.</summary>
    private static int Texts(CommandLine command, TextWriter output)
    {
        var project = GameProject.Load(command.Positional.Count > 0 ? command.Positional[0] : throw new ArgumentException("Which project? brls texts <project> [language...], the game's own language first: brls texts . en pl"));
        var done = TextTable.Update(project, [.. command.Positional.Skip(1)]);
        output.WriteLine($"{done.File}: {done.Texts} texts, {done.New} new, {done.Unused} only in the table (names of objects, or not used anymore).");
        foreach (var (language, missing) in done.Missing)
        {
            output.WriteLine(missing == 0 ? $"  {language}: complete" : $"  {language}: {missing} not translated yet");
        }

        foreach (var (language, text) in done.Wrong)
        {
            output.WriteLine($"  {language}: wrong braces in the translation of \"{text}\"; the game shows the text itself instead");
        }

        foreach (var (language, text) in done.OtherMarks)
        {
            output.WriteLine($"  {language}: the translation of \"{text}\" has other marks ([b], [icon=...]) than the text");
        }

        return Ok;
    }

    private static int ImportArt(CommandLine command, TextWriter output)
    {
        var project = GameProject.Load(command.Positional.Count > 0 ? command.Positional[0] : throw new ArgumentException("Which project? brls import <project> [file...]"));
        var assets = ContentCompiler.OpenAssets(project);
        var files = command.Positional.Skip(1).Select(f => Path.GetRelativePath(assets.AssetsDirectory, File.Exists(f) ? Path.GetFullPath(f) : Path.Combine(assets.AssetsDirectory, f)).Replace('\\', '/')).ToList();
        if (files.Find(f => f.StartsWith("..", StringComparison.Ordinal) || !ArtImporter.Knows(f) || !File.Exists(Path.Combine(assets.AssetsDirectory, f))) is { } wrong)
        {
            output.WriteLine($"{wrong}: not a file in {assets.AssetsDirectory} that can be imported ({string.Join(", ", ArtImporter.Extensions)}).");
            return Failed;
        }

        files = files.Count > 0 ? files : [.. assets.Assets.Select(a => a.Path).Where(ArtImporter.Knows).Order(StringComparer.Ordinal)];
        var failed = 0;
        foreach (var file in files)
        {
            try
            {
                var done = ArtImporter.Import(assets, EngineModuleSet.CreateRegistry(project.Profile), file);
                output.WriteLine($"{file} -> {string.Join(", ", done.Files)}");
                foreach (var note in done.Notes)
                {
                    output.WriteLine($"  {note}");
                }
            }
            catch (ArtImportException ex)
            {
                failed++;
                output.WriteLine($"{file}: {ex.Message}");
            }
        }

        output.WriteLine(files.Count == 0 ? $"Nothing to import: no {string.Join(", ", ArtImporter.Extensions)} in {assets.AssetsDirectory}." : $"{files.Count - failed} imported, {failed} failed.");
        return failed == 0 ? Ok : Failed;
    }

    private static async Task<int> BlocksAsync(CommandLine command, TextWriter output, CancellationToken cancellationToken)
    {
        var project = GameProject.Load(command.Single("project"));
        if (command.Has("--compile"))
        {
            var wrong = BlockPage.CompileAll(project);
            foreach (var (name, problem) in wrong)
            {
                output.WriteLine($"{name}: {problem.What}");
            }

            output.WriteLine($"{BlockPage.Names(project).Count} objects made of blocks, {wrong.Count} problems.");
            return wrong.Count == 0 ? Ok : Failed;
        }

        using var page = BlockPage.Start(project, command.Value("--port") is { } port ? int.Parse(port, System.Globalization.CultureInfo.InvariantCulture) : 0);
        output.WriteLine($"Blocks of {project.Name}: {page.Address}\nCtrl+C ends it.");
        _ = Application.OpenUrl(page.Address);
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C
        }

        return Ok;
    }

    private static int Migrate(CommandLine command, TextWriter output)
    {
        var project = GameProject.Load(command.Single("project"));
        ProjectProfile? choice = command.Value("--profile") is { } text ? ProjectProfiles.Parse(text) : null;
        try
        {
            var result = ProjectProfileMigration.Migrate(project, choice);
            output.WriteLine(result.Inference is { } inference
                ? $"Saved profile {result.Profile.DisplayName()} in {project.ProjectFile}. {inference.Describe()} The previous file is kept as {Path.GetFileName(project.ProjectFile)}.v1.bak."
                : $"{project.ProjectFile} already has profile {result.Profile.DisplayName()}; nothing to migrate.");
            return Ok;
        }
        catch (InvalidOperationException ex)
        {
            output.WriteLine($"error: {ex.Message}");
            return Failed;
        }
    }

    /// <summary>Starts the editor from the engine sources (the CLI never references the editor) and waits for it to close.</summary>
    private static async Task<int> EditorAsync(CommandLine command, TextWriter output, CancellationToken cancellationToken)
    {
        // Without a project the editor opens its Project Hub (recent, new, open).
        string[] project = command.Positional.Count == 0 ? [] : [GameProject.Load(command.Single("project")).RootDirectory];
        var root = EngineLocation.FindRoot();
        var installed = EngineLocation.IsInstalled(root); // an installed engine has the published editor, not its sources
        var start = new ProcessStartInfo(installed ? EngineLocation.EditorExecutable(root) : "dotnet") { UseShellExecute = false };
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1"; // the build before the run leaves no idle MSBuild nodes
        string[] run = installed ? [] : ["run", "--project", EngineLocation.EditorProject(root), "-c", "Debug", "--"];
        foreach (var argument in run.Concat(project).Concat(command.Passthrough("--frames")))
        {
            start.ArgumentList.Add(argument);
        }

        output.WriteLine(project.Length == 0 ? "Starting the editor (Project Hub)..." : $"Starting the editor for {project[0]}...");
        using var process = Process.Start(start) ?? throw new IOException("Could not start the editor.");
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return process.ExitCode == 0 ? Ok : Failed;
    }

    private static int Run(CommandLine command, ILoggerFactory loggerFactory)
    {
        var project = command.Single("project");
        return DevelopmentRun.Run(
            [project, .. command.Passthrough("--frames", "--screenshot", "--profile", "--gpu-validation", "--wait-for-debugger")],
            loggerFactory,
            (window, log) => VulkanGraphicsDevice.Create(((Borealise.Engine.Platform.GameWindow)window).VulkanSurface, window.FramebufferWidth, window.FramebufferHeight, log, VulkanDeviceOptions.ForApplication("Player", window.Options.VSync, window.Options.GraphicsValidation).WithShaderc()),
            Audio.OpenAL.OpenALAudioDevice.Create) == 0 ? Ok : Failed;
    }

    /// <summary>Rooms for players, and the game's web build at the same address when a folder with one is given.</summary>
    private static async Task<int> HostAsync(CommandLine command, TextWriter output, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var folder = command.Positional.Count switch
        {
            0 => null,
            1 => Path.GetFullPath(command.Positional[0]),
            _ => throw new FormatException("One folder at a time: brls host [folder with a web build]"),
        };
        if (folder is not null && !File.Exists(Path.Combine(folder, "index.html")))
        {
            throw new ArgumentException($"There is no web build in {folder}. Make one first: brls build <project> --target web --output <folder>");
        }

        var port = command.Int("--port", 7777);
        using var server = new RoomServer(new GameServerOptions { Port = port, WebSocketPort = port, WebFolder = folder, MaxClients = 512, MaxClientsPerAddress = 64, MaxMessagesPerSecond = 4000, Name = "Rooms" },
            new RoomLimits { PlayersPerRoom = command.Int("--players", 16) }, loggerFactory);
        try
        {
            server.Start();
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            throw new IOException($"Port {port} cannot be used: {ex.Message}. Another one: --port {port + 1}", ex);
        }

        output.WriteLine(folder is null ? $"Rooms are open on port {port}. In the game: Room.Server = \"<this computer's address>:{port}\"" : $"The game and its rooms: http://localhost:{port}/");
        if (folder is not null)
        {
            foreach (var address in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()).Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a)))
            {
                output.WriteLine($"  for others in your network: http://{address}:{port}/");
            }
        }

        output.WriteLine("Ctrl+C ends it.");
        await Task.Run(() => server.Run(cancellationToken), CancellationToken.None).ConfigureAwait(false);
        return Ok;
    }

    private static async Task<int> ServerAsync(CommandLine command, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var project = command.Single("project");
        int port = command.Value("--port") is { } p ? int.Parse(p, CultureInfo.InvariantCulture) : 7777;
        int tickRate = command.Value("--tick-rate") is { } t ? int.Parse(t, CultureInfo.InvariantCulture) : 60;
        return await DedicatedServerHost.RunAsync(project, port, tickRate, loggerFactory, cancellationToken).ConfigureAwait(false) == 0 ? Ok : Failed;
    }

    private static async Task<int> BuildAsync(CommandLine command, TextWriter output, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var options = new BuildOptions
        {
            Profile = command.Value("--profile"),
            Configuration = command.Value("--configuration"),
            Target = command.Value("--target"),
            OutputDirectory = command.Value("--output"),
            ScriptingBackend = command.Value("--scripting-backend"),
            TestRunFrames = command.Has("--run") ? command.Int("--run", 120) : null,
            Quick = command.Has("--quick"),
            SigningKey = command.Value("--signing-key"),
            // JIT exports only: renames the game's classes and hides strings. Seed from BRLS_OBFUSCATION_SEED.
            Obfuscation = command.Has("--obfuscate") ? new ObfuscationSettings { Scheme = command.Value("--obfuscate-scheme") ?? "letters" } : null,
        };
        var result = await new GameBuilder(loggerFactory.CreateLogger("Build")).BuildAsync(command.Single("project"), options, cancellationToken).ConfigureAwait(false);
        Report(output, result.Diagnostics);
        var seconds = result.Duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
        output.WriteLine(result.Succeeded
            ? $"Build succeeded in {seconds} s: {result.Executable}"
            : $"Build FAILED after {seconds} s.");
        return result.Succeeded ? Ok : Failed;
    }

    private static async Task<int> AnalyzeAsync(CommandLine command, TextWriter output, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var options = new BuildOptions { Profile = command.Value("--profile"), Configuration = command.Value("--configuration"), Target = command.Value("--target"), ScriptingBackend = command.Value("--scripting-backend") };
        var (report, diagnostics) = await new GameBuilder(loggerFactory.CreateLogger("Analyze")).AnalyzeAsync(command.Single("project"), options, cancellationToken).ConfigureAwait(false);
        Report(output, diagnostics);
        if (report is null)
        {
            output.WriteLine("Analysis FAILED.");
            return Failed;
        }

        output.Write(BuildReport.Describe(report));
        if (command.Value("--json") is { } json)
        {
            BuildReport.Write(report, json);
            output.WriteLine($"Report written to {json}");
        }

        return diagnostics.HasErrors() ? Failed : Ok;
    }

    private static async Task<int> ValidateAsync(CommandLine command, TextWriter output, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var target = command.Single("project or exported game");
        List<BuildDiagnostic> diagnostics;
        if (GamePackage.FindDataDirectory(target) is not null)
        {
            diagnostics = [.. BuildValidator.Validate(target)];
            if (command.Has("--run") && !diagnostics.HasErrors())
            {
                diagnostics.AddRange(await BuildValidator.RunAsync(target, command.Int("--run", 120), TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false));
            }
        }
        else
        {
            if (command.Has("--run"))
            {
                throw new FormatException("--run applies to exported games; use `brls run` for projects.");
            }

            diagnostics = [.. await new GameBuilder(loggerFactory.CreateLogger("Validate")).ValidateProjectAsync(target, cancellationToken).ConfigureAwait(false)];
        }

        Report(output, diagnostics);
        var errors = diagnostics.Count(d => d.Severity == BuildSeverity.Error);
        var warnings = diagnostics.Count(d => d.Severity == BuildSeverity.Warning);
        output.WriteLine(errors == 0 ? $"Valid ({warnings} warnings)." : $"{errors} errors, {warnings} warnings.");
        return errors == 0 ? Ok : Failed;
    }

    internal static void Report(TextWriter output, IEnumerable<BuildDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics.Where(d => d.Severity != BuildSeverity.Info))
        {
            output.WriteLine(diagnostic.ToString());
        }
    }
}

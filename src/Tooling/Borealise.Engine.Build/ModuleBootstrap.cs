// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Text;
using Borealise.Engine.Modules;

namespace Borealise.Engine.Build;

/// <summary>
/// Generates the game host's module bootstrap from a build's resolved modules: <c>ModuleBootstrap.g.cs</c>, which
/// creates exactly those modules (explicit constructor calls in startup order: no reflection, no assembly scanning, so
/// it stays trimming- and AOT-friendly), and <c>ModuleBootstrap.g.props</c>, which references only their projects and
/// replaces the host's development list (<c>HostModules.cs</c>). <c>dotnet publish</c> of GameHost imports the props
/// through <c>-p:BrlsBootstrap</c>; assemblies of modules the game does not use are then not built into it at all.
/// </summary>
/// <summary>What an ahead-of-time host needs besides its modules (see <see cref="AotBootstrap"/>).</summary>
/// <param name="ComponentsSource">The generated GameComponents.g.cs.</param>
/// <param name="ScriptsAssembly">The game's compiled C# (referenced and compiled into the executable); null without C# scripts.</param>
/// <param name="Roots">Assemblies whose metadata is kept whole.</param>
/// <param name="DlcAssemblies">Paths of DLC code assemblies compiled into the executable (<c>content.dlcCode</c>).</param>
/// <param name="NativeAot">Publish with NativeAOT (the desktop host); false compiles the game's code into a host that is not native (the browser host).</param>
public sealed record AotInput(string ComponentsSource, string? ScriptsAssembly, IReadOnlyList<string> Roots, IReadOnlyList<string>? DlcAssemblies = null, bool NativeAot = true);

public static class ModuleBootstrap
{
    public const string SourceFile = "ModuleBootstrap.g.cs";
    public const string PropsFile = "ModuleBootstrap.g.props";

    /// <summary>The C# that creates a module (with <c>logger</c> in scope) and the engine projects it needs.</summary>
    private sealed record Entry(string Expression, string[] Projects);

    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal)
    {
        ["browser"] = new("new global::Borealise.Engine.Browser.BrowserModule()", ["Borealise.Engine.Browser"]),
        ["browser.audio"] = new("new global::Borealise.Engine.Browser.BrowserAudioModule()", ["Borealise.Engine.Browser.Audio"]),
        ["browser.2d"] = new("new global::Borealise.Engine.Browser2DModule()", ["Borealise.Engine.Browser.World2D"]),
        ["browser.3d"] = new("new global::Borealise.Engine.Browser3DModule()", ["Borealise.Engine.Browser.World3D"]),
        ["audio"] = new("new global::Borealise.Engine.AudioModule(global::Borealise.Engine.Audio.OpenAL.OpenALAudioDevice.Create, logger)", ["Borealise.Engine.Audio", "Borealise.Engine.Audio.OpenAL", "Borealise.Engine.Audio.Voice"]),
        ["discord"] = new("new global::Borealise.Engine.DiscordModule()", ["Borealise.Engine.Discord"]),
        ["networking"] = new("new global::Borealise.Engine.NetworkingModule()", ["Borealise.Engine.Galaxy.Replication", "Borealise.Engine.Galaxy.WebSockets", "Borealise.Engine.Http"]),
        ["particles"] = new("new global::Borealise.Engine.Particles.ParticlesModule()", ["Borealise.Engine.Particles"]),
        ["particles.2d"] = new("new global::Borealise.Engine.Particles2D.Particles2DModule()", ["Borealise.Engine.Particles2D"]),
        ["particles.3d"] = new("new global::Borealise.Engine.Particles3D.Particles3DModule()", ["Borealise.Engine.Particles3D"]),
        ["physics.2d"] = new("new global::Borealise.Engine.Physics2DModule()", ["Borealise.Engine.Physics2D"]),
        ["physics.3d"] = new("new global::Borealise.Engine.Physics3DModule()", ["Borealise.Engine.Physics3D"]),
        ["scripting"] = new("new global::Borealise.Engine.ScriptingModule()", ["Borealise.Engine.Scripting.Bindings", "Borealise.Engine.Scripting.Cil"]), // Cil: the bindings do not use it, but it is a runtime assembly the build roots
        ["terrain"] = new("new global::Borealise.Engine.TerrainModule()", ["Borealise.Engine.Terrain.Components"]),
        ["ui"] = new("new global::Borealise.Engine.UI.UIModule()", ["Borealise.Engine.UI"]),
        ["world.2d"] = new("new global::Borealise.Engine.World2D.Rendering.World2DModule()", ["Borealise.Engine.World2D.Rendering"]),
        ["world.3d"] = new("new global::Borealise.Engine.World3D.Rendering.World3DModule()", ["Borealise.Engine.World3D.Rendering"]),
    };

    /// <summary>The browser's versions: audio plays through Web Audio, not OpenAL.</summary>
    private static readonly Dictionary<string, Entry> BrowserEntries = new(StringComparer.Ordinal)
    {
        ["audio"] = new("new global::Borealise.Engine.AudioModule(global::Borealise.Engine.WebHost.WebAudioOutput.CreateDevice, logger)", ["Borealise.Engine.Audio", "Borealise.Engine.Audio.Voice"]),
    };

    private static Entry For(string id, bool browser) => browser && BrowserEntries.TryGetValue(id, out var entry) ? entry : Entries[id];

    /// <summary>Modules with a runtime implementation the host creates; the others (core, graphics, ...) are the host itself.</summary>
    public static IReadOnlyCollection<string> ImplementedModules => Entries.Keys;

    /// <summary>Engine projects (names) the host references for these modules, in order.</summary>
    public static IReadOnlyList<string> Projects(IEnumerable<string> moduleIds, bool browser = false) =>
        [.. moduleIds.Where(Entries.ContainsKey).SelectMany(id => For(id, browser).Projects).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <param name="browser">For the browser host (<see cref="WebExport"/>).</param>
    public static string Source(ModuleResolution resolution, bool browser = false)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var modules = resolution.Modules.Where(m => Entries.ContainsKey(m.Id)).ToList();
        var text = new StringBuilder();
        text.Append("// <auto-generated>\n")
            .Append("// Generated by brls build from the project's resolved modules (").Append(resolution.Profile.DisplayName()).Append("): ")
            .Append(string.Join(", ", resolution.Modules.Select(m => m.Id))).Append(".\n")
            .Append("// </auto-generated>\n")
            .Append("namespace Borealise.Engine.GameHost;\n\n")
            .Append("/// <summary>The engine modules built into this game, in startup order.</summary>\n")
            .Append("internal static class HostModules\n{\n")
            .Append("    public static global::System.Collections.Generic.IReadOnlyList<global::Borealise.Engine.Scenes.IEngineModule> Create(global::Microsoft.Extensions.Logging.ILogger logger)\n    {\n");
        if (!modules.Any(m => For(m.Id, browser).Expression.Contains("logger", StringComparison.Ordinal)))
        {
            text.Append("        _ = logger;\n");
        }

        text.Append("        return\n        [\n");
        foreach (var module in modules)
        {
            text.Append("            ").Append(For(module.Id, browser).Expression).Append(",\n");
        }

        return text.Append("        ];\n    }\n}\n").ToString();
    }

    /// <param name="sourcePath">Where <see cref="Source"/> was written.</param>
    /// <param name="aotSourcePath">Where the AOT GameComponents.g.cs was written; null for the JIT host.</param>
    public static string Props(ModuleResolution resolution, string sourcePath, AotInput? aot = null, string? aotSourcePath = null, bool browser = false)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        var text = new StringBuilder();
        text.Append("<Project>\n  <!-- Generated by brls build: the modules of this game only. -->\n  <ItemGroup>\n")
            .Append("    <Compile Remove=\"HostModules.cs\" />\n")
            .Append("    <Compile Include=\"").Append(System.Security.SecurityElement.Escape(sourcePath)).Append("\" />\n");
        foreach (var project in Projects(resolution.Modules.Select(m => m.Id), browser))
        {
            // The engine's sources, or its packages in an installed engine (BrlsEnginePackages, see the host's csproj).
            text.Append("    <ProjectReference Include=\"$(MSBuildProjectDirectory)\\..\\").Append(project).Append('\\').Append(project)
                .Append(".csproj\" GlobalPropertiesToRemove=\"$(BrlsGameProperties)\" Condition=\"'$(BrlsEnginePackages)' != 'true'\" />\n")
                .Append("    <PackageReference Include=\"").Append(project).Append("\" Condition=\"'$(BrlsEnginePackages)' == 'true'\" />\n");
        }

        if (browser && !resolution.Modules.Any(m => m.Id == "audio"))
        {
            text.Append("    <Compile Remove=\"WebAudio*.cs\" />\n"); // made of the audio module's types, which this game does not have
        }

        if (aot is not null)
        {
            text.Append("    <Compile Remove=\"GameComponents.cs\" />\n") // the browser host's stand-in for development builds
                .Append("    <Compile Include=\"").Append(System.Security.SecurityElement.Escape(aotSourcePath)).Append("\" />\n");
            foreach (var dlc in aot.DlcAssemblies ?? [])
            {
                text.Append("    <Reference Include=\"").Append(System.Security.SecurityElement.Escape(dlc)).Append("\" />\n");
            }

            if (aot.ScriptsAssembly is not null)
            {
                text.Append("    <Reference Include=\"").Append(System.Security.SecurityElement.Escape(aot.ScriptsAssembly)).Append("\" />\n");
            }

            foreach (var root in browser ? aot.Roots.Where(r => !WebExport.DesktopOnlyAssemblies.Contains(r)) : aot.Roots)
            {
                text.Append("    <TrimmerRootAssembly Include=\"").Append(root).Append("\" />\n");
            }
        }

        text.Append("  </ItemGroup>\n");
        if (browser && resolution.Modules.Any(m => m.Id == "physics.3d"))
        {
            text.Append("  <PropertyGroup>\n    <WasmEnableSIMD>true</WasmEnableSIMD>\n  </PropertyGroup>\n"); // BEPUphysics is written for it
        }

        if (aot is { NativeAot: true })
        {
            // NativeAOT: one native executable, no .NET runtime. The AOT analysis warnings (reflection over rooted
            // assemblies) are reported by the build, not errors of this host. Self-contained: .NET 10 does not trim a
            // framework-dependent app (NETSDK1102), which the host is for JIT games.
            text.Append("  <PropertyGroup>\n    <PublishAot>true</PublishAot>\n    <SelfContained>true</SelfContained>\n    <DefineConstants>$(DefineConstants);BRLS_AOT</DefineConstants>\n")
                .Append("    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>\n  </PropertyGroup>\n");
        }
        else if (aot is not null)
        {
            // The browser host trims too: its trim analysis warnings (reflection over rooted assemblies) are not errors either.
            text.Append("  <PropertyGroup>\n    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>\n  </PropertyGroup>\n");
        }

        return text.Append("</Project>\n").ToString();
    }

    /// <summary>Writes both files into <paramref name="directory"/> and returns the props path for <c>-p:BrlsBootstrap</c>.</summary>
    public static string Write(ModuleResolution resolution, string directory, AotInput? aot = null, bool browser = false)
    {
        Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, SourceFile);
        var props = Path.Combine(directory, PropsFile);
        var aotSource = Path.Combine(directory, AotBootstrap.SourceFile);
        File.WriteAllText(source, Source(resolution, browser));
        if (aot is not null)
        {
            File.WriteAllText(aotSource, aot.ComponentsSource);
        }
        else
        {
            File.Delete(aotSource);
        }

        File.WriteAllText(props, Props(resolution, source, aot, aotSource, browser));
        return props;
    }
}

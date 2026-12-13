// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-14.

namespace Borealise.Engine.Architecture.Tests;

/// <summary>
/// Enforces docs/architecture/overview.md. Rules are written against project names that may not exist yet,
/// so they start protecting a module the moment it is added.
/// </summary>
public class DependencyRuleTests
{
    private static readonly ProjectGraph Graph = ProjectGraph.Load();

    private static readonly string[] GraphicsBackendPackages = ["Silk.NET", "Vortice"];
    private static readonly string[] EditorUiPackages = ["ImGui.NET", "Hexa.NET.ImGui"];

    [Fact]
    public void Graph_IsNotEmpty() =>
        Assert.True(Graph.Contains("Borealise.Engine.Core") && Graph.Contains("Borealise.Engine.Mathematics"), "Project discovery found no engine projects.");

    [Fact]
    public void NoCircularProjectReferences()
    {
        var cycle = Graph.FindCycle();
        Assert.True(cycle is null, $"Cycle: {string.Join(" -> ", cycle ?? [])}");
    }

    [Fact]
    public void AllProjectReferencesResolveToSourceProjects()
    {
        var dangling = Graph.Projects
            .SelectMany(p => p.ProjectReferences.Where(r => !Graph.Contains(r)).Select(r => $"{p.Name} -> {r}"))
            .ToList();
        Assert.Empty(dangling);
    }

    [Fact]
    public void ScriptingLanguage_IsSelfContained()
    {
        // The compiler and VM give scripts no file, process, network or engine access by construction: they reference nothing.
        Assert.Empty(Graph["Borealise.Engine.Scripting"].ProjectReferences);
        Assert.Empty(Graph["Borealise.Engine.Scripting"].Packages);
    }

    [Fact]
    public void SandboxedCSharp_IsSelfContained()
    {
        // Guest code reaches only what a host binds; the interpreter itself must not bring engine or package access along.
        Assert.Empty(Graph["Borealise.Engine.Scripting.Cil"].ProjectReferences);
        Assert.Empty(Graph["Borealise.Engine.Scripting.Cil"].Packages);
    }

    [Fact]
    public void Missions_DoNotDependOnScenesOrRendering()
    {
        string[] forbidden = ["Borealise.Engine.Scenes", "Borealise.Engine.Graphics", "Borealise.Engine.Platform", "Borealise.Engine.Runtime"];
        Assert.DoesNotContain(Graph.TransitiveReferences("Borealise.Engine.Scripting.Missions"), forbidden.Contains);
    }

    [Fact]
    public void Input_DependsOnlyOnMathematics() => Assert.Equal(["Borealise.Engine.Mathematics"], Graph["Borealise.Engine.Input"].ProjectReferences);

    [Theory]
    [InlineData("Borealise.Engine.Core")]
    [InlineData("Borealise.Engine.Mathematics")]
    [InlineData("Borealise.Engine.Reactivity")] // shared by UI, gameplay code, tools and servers
    [InlineData("Borealise.Engine.Modules")] // profiles and the module catalog are read by tooling, runtime and editor alike
    public void FoundationProjects_HaveNoEngineDependencies(string project)
    {
        Assert.Empty(Graph[project].ProjectReferences);
        Assert.Empty(Graph[project].Packages);
    }

    [Fact]
    public void Voice_HasNoEngineDependencies_AndOnlyTheManagedOpusCodec()
    {
        // Codec, jitter buffer and voice activity serve clients and servers alike; devices and transport stay outside.
        Assert.Empty(Graph["Borealise.Engine.Audio.Voice"].ProjectReferences);
        Assert.Equal(["Concentus"], Graph["Borealise.Engine.Audio.Voice"].Packages);
    }

    [Fact]
    public void Security_HasNoEngineDependencies_AndOnlyDpapi()
    {
        // Servers and tools may protect secrets too: nothing of the engine comes along.
        Assert.Empty(Graph["Borealise.Engine.Security"].ProjectReferences);
        Assert.Equal(["System.Security.Cryptography.ProtectedData"], Graph["Borealise.Engine.Security"].Packages);
    }

    [Fact]
    public void VirtualFileSystem_HasNoEngineDependencies_AndOnlyManagedCodecs()
    {
        // The VFS and package format sit below everything that reads content; codecs must stay pure managed (AOT, any platform).
        Assert.Empty(Graph["Borealise.Engine.IO"].ProjectReferences);
        Assert.Equal(["K4os.Compression.LZ4", "ZstdSharp.Port"], Graph["Borealise.Engine.IO"].Packages.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EngineProjects_NeverDependOnEditorOrTooling()
    {
        var violations = Graph.Projects
            .Where(p => p.Area == "Engine")
            .SelectMany(p => Graph.TransitiveReferences(p.Name)
                .Where(r => Graph.Contains(r) && Graph[r].Area is "Editor" or "Tooling")
                .Select(r => $"{p.Name} -> {r}"))
            .ToList();
        Assert.Empty(violations);
    }

    [Fact]
    public void ToolingProjects_NeverDependOnEditor()
    {
        var violations = Graph.Projects
            .Where(p => p.Area == "Tooling")
            .SelectMany(p => Graph.TransitiveReferences(p.Name)
                .Where(r => Graph.Contains(r) && Graph[r].Area == "Editor")
                .Select(r => $"{p.Name} -> {r}"))
            .ToList();
        Assert.Empty(violations);
    }

    /// <summary>The in-game debug UI and the development host that includes it unconditionally.</summary>
    private static readonly string[] DebugUiProjects = ["Borealise.Engine.DebugUI", "Borealise.Engine.Player"];

    [Fact]
    public void OnlyEditorAndDebugUi_UseImGui()
    {
        var violations = Graph.Projects
            .Where(p => p.Area != "Editor" && !DebugUiProjects.Contains(p.Name))
            .Where(p => Graph.TransitivePackages(p.Name).Any(pkg => EditorUiPackages.Any(ui => pkg.StartsWith(ui, StringComparison.OrdinalIgnoreCase))))
            .Select(p => p.Name)
            .ToList();
        Assert.Empty(violations);
    }

    [Fact]
    public void OnlyPlatformBackends_ReferenceSilkNetDirectly()
    {
        // Assets.Models wraps Assimp (Silk.NET.Assimp) for edit-time model import; it never ships (see ExportedGameHost_ShipsNoDevelopmentTooling).
        string[] allowed = ["Borealise.Engine.Graphics.Vulkan", "Borealise.Engine.Graphics.Vulkan.ShaderCompiler", "Borealise.Engine.Graphics.OpenGL", "Borealise.Engine.Platform", "Borealise.Engine.Windowing", "Borealise.Engine.Audio.OpenAL", "Borealise.Engine.Assets.Models"];
        var violations = Graph.Projects
            .Where(p => p.Area == "Engine" && !allowed.Contains(p.Name))
            .Where(p => p.Packages.Any(pkg => GraphicsBackendPackages.Any(b => pkg.StartsWith(b, StringComparison.OrdinalIgnoreCase))))
            .Select(p => p.Name)
            .ToList();
        Assert.Empty(violations);
    }

    [Theory]
    [InlineData("Borealise.Engine.Graphics", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Graphics", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Graphics.Vulkan", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Runtime", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Graphics.WebGL", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Graphics.WebGL", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Runtime", "Borealise.Engine.Graphics.WebGL")]
    [InlineData("Borealise.Engine.Platform.Web", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Runtime", "Borealise.Engine.Platform.Web")]
    [InlineData("Borealise.Engine.Assets", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Scripting", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Scripting.VM", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Physics2D", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Scenes", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Platform", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Scenes", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Scenes", "Borealise.Engine.Assets")]
    [InlineData("Borealise.Engine.Assets", "Borealise.Engine.Scenes")]
    [InlineData("Borealise.Engine.GameAssemblies", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.GameAssemblies", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Runtime", "Borealise.Engine.GameAssemblies")]
    [InlineData("Borealise.Engine.Assets", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Scenes", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.ECS", "Borealise.Engine.Scenes")]
    [InlineData("Borealise.Engine.Input", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Mathematics", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Scripting", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Scripting.VM", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Scripting.Compiler", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Scripting.Missions", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Physics2D", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Physics2D", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Physics2D", "Borealise.Engine.Assets")]
    [InlineData("Borealise.Engine.Scenes", "Borealise.Engine.Physics2D")]
    [InlineData("Borealise.Engine.Physics3D", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Physics3D", "Borealise.Engine.Graphics.Vulkan")]
    [InlineData("Borealise.Engine.Physics3D", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Physics3D", "Borealise.Engine.Assets")]
    [InlineData("Borealise.Engine.Physics3D", "Borealise.Engine.Physics2D")]
    [InlineData("Borealise.Engine.Scenes", "Borealise.Engine.Physics3D")]
    [InlineData("Borealise.Engine.Audio", "Borealise.Engine.Audio.OpenAL")]
    [InlineData("Borealise.Engine.Audio", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Runtime", "Borealise.Engine.Audio.OpenAL")]
    [InlineData("Borealise.Engine.Scenes", "Borealise.Engine.Audio")]
    [InlineData("Borealise.Engine.Http", "Borealise.Engine.Scenes")]
    [InlineData("Borealise.Engine.Http", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Http", "Borealise.Engine.Platform")]
    [InlineData("Borealise.Engine.Galaxy.WebSockets", "Borealise.Engine.Scenes")]
    [InlineData("Borealise.Engine.Galaxy.WebSockets", "Borealise.Engine.Graphics")]
    [InlineData("Borealise.Engine.Galaxy.WebSockets", "Borealise.Engine.Platform")]
    public void ForbiddenDependency(string project, string forbidden)
    {
        if (!Graph.Contains(project))
        {
            return; // Module not created yet; the rule activates when it is.
        }

        Assert.DoesNotContain(forbidden, Graph.TransitiveReferences(project));
    }

    [Fact]
    public void Sdk_BundlesEveryGameplayAssembly_AndNoBackendOrHost()
    {
        // Backend, host, rendering and dev-tool assemblies the gameplay SDK must never ship.
        string[] excluded =
        [
            "Borealise.Engine.Graphics.Vulkan", "Borealise.Engine.Graphics.Vulkan.ShaderCompiler", "Borealise.Engine.Platform",
            "Borealise.Engine.DebugUI", "Borealise.Engine.World2D.Rendering", "Borealise.Engine.World3D.Rendering", "Borealise.Engine.WatchTogether.Rendering", "Borealise.Engine.WatchTogether.FFmpeg", "Borealise.Engine.Runtime",
            "Borealise.Engine.Audio.OpenAL", "Borealise.Engine.GameAssemblies", "Borealise.Engine.GameHost", "Borealise.Engine.GameHost.Android", "Borealise.Engine.CrashHandler",
            "Borealise.Engine.Browser.Host", "Borealise.Engine.Galaxy.Server", "Borealise.Engine.Graphics.WebGL", "Borealise.Engine.Platform.Web", "Borealise.Engine.WebHost",
            "Borealise.Engine.Graphics.OpenGL",
        ];
        var sdk = Graph["Borealise.Engine.Sdk"].ProjectReferences;

        Assert.DoesNotContain(sdk, excluded.Contains);
        Assert.DoesNotContain(sdk, r => r.EndsWith(".Rendering", StringComparison.Ordinal) || r.Contains(".Vulkan", StringComparison.Ordinal) || r.EndsWith(".Host", StringComparison.Ordinal));

        // Networking is part of the gameplay SDK.
        Assert.Contains("Borealise.Engine.Galaxy", sdk);
        Assert.Contains("Borealise.Engine.Galaxy.Replication", sdk);

        // Every gameplay engine assembly is referenced, so a new module is bundled automatically (the SDK discovers them).
        var gameplay = Graph.Projects.Where(p => p.Area == "Engine" && !excluded.Contains(p.Name)).Select(p => p.Name);
        Assert.All(gameplay, name => Assert.Contains(name, sdk));
    }

    [Fact]
    public void EditorServices_StayFreeOfImGui() =>
        Assert.DoesNotContain(Graph.TransitivePackages("Borealise.Engine.Editor.Services"), p => EditorUiPackages.Any(ui => p.StartsWith(ui, StringComparison.OrdinalIgnoreCase)));

    [Fact]
    public void TheEditorExtensionApi_DependsOnTheEngineOnly()
    {
        // Projects' editor code compiles against it: no ImGui, and nothing of the editor's or the tooling's own.
        Assert.DoesNotContain(Graph.TransitivePackages("Borealise.Engine.Editor.Extensions"), p => EditorUiPackages.Any(ui => p.StartsWith(ui, StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(Graph.TransitiveReferences("Borealise.Engine.Editor.Extensions"), r => Graph.Contains(r) && Graph[r].Area is "Editor" or "Tooling");
    }

    [Fact]
    public void ScriptingProjects_DoNotUseBackendPackages()
    {
        var violations = Graph.Projects
            .Where(p => p.Name.StartsWith("Borealise.Engine.Scripting", StringComparison.Ordinal))
            .Where(p => Graph.TransitivePackages(p.Name).Any(pkg =>
                GraphicsBackendPackages.Concat(EditorUiPackages).Any(b => pkg.StartsWith(b, StringComparison.OrdinalIgnoreCase))))
            .Select(p => p.Name)
            .ToList();
        Assert.Empty(violations);
    }

    [Fact]
    public void DebugUi_IsReferencedOnlyByDevelopmentHosts_AndByTheGameHostOnlyInDevelopmentBuilds()
    {
        var unconditional = Graph.Projects.Where(p => p.ProjectReferences.Contains("Borealise.Engine.DebugUI")).Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["Borealise.Engine.Editor", "Borealise.Engine.Player"], unconditional);
        Assert.Contains("Borealise.Engine.DebugUI", Graph["Borealise.Engine.GameHost"].DevelopmentReferences);
        Assert.DoesNotContain("Borealise.Engine.DebugUI", Graph.TransitiveReferences("Borealise.Engine.Runtime"));
    }

    [Fact]
    public void BrowserHost_ShipsNoDesktopBackendNativeCodeOrTooling()
    {
        string[] desktop =
        [
            "Borealise.Engine.Graphics.Vulkan", "Borealise.Engine.DebugUI", "Borealise.Engine.Audio.OpenAL", "Borealise.Engine.GameAssemblies", "Borealise.Engine.Browser",
            "Borealise.Engine.World3D.Rendering", "Borealise.Engine.Assets.Models",
        ];
        var references = Graph.TransitiveReferences("Borealise.Engine.WebHost");

        Assert.True(Graph.Contains("Borealise.Engine.WebHost"));
        Assert.DoesNotContain(references, desktop.Contains);
        Assert.DoesNotContain(references, r => Graph.Contains(r) && Graph[r].Area is "Editor" or "Tooling");
        Assert.DoesNotContain(Graph.TransitivePackages("Borealise.Engine.WebHost"), p => GraphicsBackendPackages.Any(b => p.StartsWith(b + ".Vulkan", StringComparison.OrdinalIgnoreCase)) || EditorUiPackages.Any(ui => p.StartsWith(ui, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void ExportedGameHost_ShipsNoDevelopmentTooling()
    {
        // Model import (Assimp, SharpGLTF) is edit-time only: exported games read model artifacts.
        Assert.DoesNotContain("Borealise.Engine.Assets.Models", Graph.TransitiveReferences("Borealise.Engine.GameHost"));

        // Games run on SPIR-V precompiled at build time: the shader compiler (shaderc) is a tool.
        Assert.DoesNotContain("Borealise.Engine.Graphics.Vulkan.ShaderCompiler", Graph.TransitiveReferences("Borealise.Engine.GameHost"));
        Assert.DoesNotContain(Graph.TransitivePackages("Borealise.Engine.GameHost"), p => p.StartsWith("Silk.NET.Shaderc", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(Graph.TransitivePackages("Borealise.Engine.GameHost"), p => p.StartsWith("Silk.NET.Assimp", StringComparison.OrdinalIgnoreCase) || p.StartsWith("SharpGLTF", StringComparison.OrdinalIgnoreCase));
        Assert.True(Graph.Contains("Borealise.Engine.GameHost"));
        Assert.DoesNotContain(Graph.TransitiveReferences("Borealise.Engine.GameHost"), r => Graph.Contains(r) && Graph[r].Area is "Editor" or "Tooling");
        Assert.DoesNotContain(Graph.TransitivePackages("Borealise.Engine.GameHost"), p =>
            p.StartsWith("Microsoft.Build", StringComparison.OrdinalIgnoreCase) || p.StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase)
            || EditorUiPackages.Any(ui => p.StartsWith(ui, StringComparison.OrdinalIgnoreCase)));
    }
}

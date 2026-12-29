// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Modules;

/// <summary>
/// The engine's modules, registered explicitly. Assembly lists name what each module ships; where an engine assembly
/// still references another module's assembly outside its declared dependencies, the architecture tests list it as a
/// known coupling to remove (docs/engine/modules.md). Hosts are not modules: the game executable (GameHost) and the
/// shared editor (Editor, Editor.Services) host every module; profile-specific editor assemblies belong to their module.
/// </summary>
public static class BuiltinModules
{
    private static readonly ProjectProfile[] TwoD = [ProjectProfile.TwoD];
    private static readonly ProjectProfile[] ThreeD = [ProjectProfile.ThreeD];

    public static ModuleDefinition Core { get; } = new("core", "Core", "Foundation: timing, logging, math, ECS, scenes, serialization, input, diagnostics and local data protection.")
    {
        Activation = ModuleActivation.Always,
        RuntimeAssemblies =
        [
            "Borealise.Engine.Core", "Borealise.Engine.Mathematics", "Borealise.Engine.ECS", "Borealise.Engine.Serialization", "Borealise.Engine.Modules",
            "Borealise.Engine.Scenes", "Borealise.Engine.Input", "Borealise.Engine.Diagnostics", "Newtonsoft.Json", "Silk.NET.Core", "Silk.NET.Maths",
            "Borealise.Engine.IO", "Borealise.Engine.Bundles", "ZstdSharp", "K4os.Compression.LZ4", // scenes load content bundles; bundles are packages
            "Borealise.Engine.Security", "System.Security.Cryptography.ProtectedData", // games keep sign-in tokens protected
        ],
        AssetTypes = ["AnimatorController"], // of sprites and of models
        Components = ["Borealise.Engine.Transform", "Borealise.Engine.Camera", "Borealise.Engine.ViewLayer", "Borealise.Engine.HierarchyStyle", "Borealise.Engine.TweenMotion", "Borealise.Engine.ShownWhen", "Borealise.Engine.Cutscene"],
    };

    public static ModuleDefinition Platform { get; } = new("platform", "Platform", "Window, Vulkan surface and input devices (GLFW).")
    {
        Activation = ModuleActivation.Always,
        Requires = ["core"],
        RuntimeAssemblies = ["Borealise.Engine.Platform", "Silk.NET.GLFW", "Silk.NET.Input.Common", "Silk.NET.Input.Glfw", "Silk.NET.Windowing.Common", "Silk.NET.Windowing.Glfw"],
        NativeLibraries = ["glfw3.dll"],
    };

    public static ModuleDefinition Graphics { get; } = new("graphics", "Graphics", "Device abstraction, the Vulkan 1.4 backend (OpenGL 3.3 for 2D where there is no Vulkan GPU), textures, text, sprite batching and materials.")
    {
        Activation = ModuleActivation.Always,
        Requires = ["core"],
        RuntimeAssemblies =
        [
            "Borealise.Engine.Graphics", "Borealise.Engine.Graphics.Vulkan", "Silk.NET.Vulkan", "Silk.NET.Vulkan.Extensions.EXT", "Silk.NET.Vulkan.Extensions.KHR",
            "Vortice.Vulkan", "Vortice.VulkanMemoryAllocator", "StbImageSharp", "StbTrueTypeSharp",
            "Borealise.Engine.Graphics.WebGL", "Borealise.Engine.Graphics.OpenGL", "Silk.NET.OpenGL",
        ],
        NativeLibraries = ["vma.dll"],
        BuildAssets = ["shader:sprite"],
    };

    public static ModuleDefinition Assets { get; } = new("assets", "Assets", "Asset database and importers (the virtual file system and packages are in core).")
    {
        Activation = ModuleActivation.Always,
        Requires = ["core", "graphics"],
        RuntimeAssemblies = ["Borealise.Engine.Assets"],
    };

    public static ModuleDefinition Runtime { get; } = new("runtime", "Runtime", "Game host: project loading, the frame loop, rendering of scenes, crash reporting and game code loading.")
    {
        Activation = ModuleActivation.Always,
        Requires = ["core", "platform", "graphics", "assets"],
        RuntimeAssemblies =
        [
            "Borealise.Engine.Runtime", "Borealise.Engine.GameAssemblies", "Borealise.Engine.CrashReporting", "StbImageWriteSharp", "Microsoft.Extensions.Logging",
            "Microsoft.Extensions.DependencyInjection", "Microsoft.Extensions.DependencyModel", "Microsoft.DotNet.PlatformAbstractions",
        ],
    };

    public static ModuleDefinition Audio { get; } = new("audio", "Audio", "Audio sources, listener and mixer (OpenAL Soft, Ogg Vorbis); microphones and voice chat building blocks (Opus).")
    {
        Requires = ["core"],
        RuntimeAssemblies = ["Borealise.Engine.Audio", "Borealise.Engine.Audio.OpenAL", "Silk.NET.OpenAL", "NVorbis", "Borealise.Engine.Audio.Voice", "Concentus", "SharpJaad.AAC"],
        NativeLibraries = ["soft_oal.dll"],
        AssetTypes = ["Audio"],
        Components = ["Borealise.Engine.AudioSource", "Borealise.Engine.AudioListener", "Borealise.Engine.AudioMixer"],
    };

    public static ModuleDefinition Scripting { get; } = new("scripting", "Scripting", "The .brlss language, its VM and missions, and their engine bindings; sandboxed C# for untrusted scripts (a CIL interpreter).")
    {
        Requires = ["core"],
        RuntimeAssemblies = ["Borealise.Engine.Scripting", "Borealise.Engine.Scripting.Missions", "Borealise.Engine.Scripting.Bindings", "Borealise.Engine.Scripting.Cil"],
        AssetTypes = ["Script", "CilAssembly"],
        Components = ["Borealise.Engine.MissionRunner"],
    };

    public static ModuleDefinition Networking { get; } = new("networking", "Networking", "Client/server networking (Borealise.Engine.Galaxy): an encrypted reliable-UDP transport, a headless dedicated-server framework and scene state replication; an HTTP client for web APIs (Borealise.Engine.Http) and a WebSocket client for live backend updates (Borealise.Engine.Galaxy.WebSockets).")
    {
        Requires = ["core"],
        RuntimeAssemblies = ["Borealise.Engine.Galaxy", "Borealise.Engine.Galaxy.Server", "Borealise.Engine.Galaxy.Replication", "Borealise.Engine.Galaxy.WebSockets", "Borealise.Engine.Http"],
        Components = ["Borealise.Engine.NetworkObject", "Borealise.Engine.NetworkTransform", "Borealise.Engine.NetworkClient", "Borealise.Engine.NetworkServer", "Borealise.Engine.SharedObject", "Borealise.Engine.RoomPlayers"],
    };

    public static ModuleDefinition UI { get; } = new("ui", "UI", "Screen-space UI documents, drawn over the scene; the same in 2D and 3D projects.")
    {
        Requires = ["core", "graphics", "runtime"],
        RuntimeAssemblies = ["Borealise.Engine.UI", "Borealise.Engine.Reactivity"],
        AssetTypes = ["UILayout"],
        Components = ["Borealise.Engine.UIDocument", "Borealise.Engine.TouchControls", "Borealise.Engine.WorldLabel", "Borealise.Engine.ConversationBox", "Borealise.Engine.Talk"],
    };

    public static ModuleDefinition DevTools { get; } = new("devtools", "Developer tools", "In-game debug UI (ImGui). The project switch decides; without one, Debug builds include it and Release builds do not.")
    {
        Activation = ModuleActivation.OptIn,
        Requires = ["runtime"],
        RuntimeAssemblies = ["Borealise.Engine.DebugUI", "ImGui.NET"],
        NativeLibraries = ["cimgui.dll"],
    };

    public static ModuleDefinition World2D { get; } = new("world.2d", "2D world", "Sprites, sprite animation, tilemaps and 2D lighting, and their rendering.")
    {
        Profiles = TwoD,
        Requires = ["core", "graphics", "runtime"],
        RuntimeAssemblies = ["Borealise.Engine.World2D", "Borealise.Engine.World2D.Rendering"],
        AssetTypes = ["Animation", "TileSet"],
        Components = ["Borealise.Engine.SpriteRenderer", "Borealise.Engine.SpriteAnimator", "Borealise.Engine.SpriteAnimatorController", "Borealise.Engine.Tilemap", "Borealise.Engine.Light2D", "Borealise.Engine.GlobalLight2D", "Borealise.Engine.ShadowCaster2D", "Borealise.Engine.Minimap2D", "Borealise.Engine.MinimapMarker2D", "Borealise.Engine.PostProcess2D",
            "Borealise.Engine.CameraFollow2D", "Borealise.Engine.CameraZone2D", "Borealise.Engine.Parallax2D", "Borealise.Engine.SpriteEffect", "Borealise.Engine.MapObject", "Borealise.Engine.SortingGroup2D"],
    };

    public static ModuleDefinition World3D { get; } = new("world.3d", "3D world", "Meshes, models and their animation, 3D lights, shadows, environment and sky, and their rendering.")
    {
        Profiles = ThreeD,
        Requires = ["core", "graphics", "assets", "runtime"],
        RuntimeAssemblies = ["Borealise.Engine.World3D", "Borealise.Engine.World3D.Rendering"],
        AssetTypes = ["Model"],
        BuildAssets =
        [
            "shader:standard", "shader:standard-skinned", "shader:standard-instanced", "shader:unlit", "shader:unlit-skinned",
            "shader:unlit-instanced", "shader:shadow-caster", "shader:shadow-caster-skinned", "shader:sky",
        ],
        Components =
        [
            "Borealise.Engine.MeshRenderer", "Borealise.Engine.Light", "Borealise.Engine.AmbientLight", "Borealise.Engine.SceneEnvironment",
            "Borealise.Engine.ModelAnimator", "Borealise.Engine.ModelAnimatorController",
        ],
    };

    public static ModuleDefinition Physics2D { get; } = new("physics.2d", "2D physics", "Rigidbodies, colliders and tilemap collision (Box2D).")
    {
        Profiles = TwoD,
        Requires = ["world.2d"],
        RuntimeAssemblies = ["Borealise.Engine.Physics2D", "Box2D.NET"],
        Components = ["Borealise.Engine.Rigidbody2D", "Borealise.Engine.BoxCollider2D", "Borealise.Engine.CircleCollider2D", "Borealise.Engine.CapsuleCollider2D", "Borealise.Engine.PolygonCollider2D", "Borealise.Engine.TilemapCollider2D",
            "Borealise.Engine.HingeJoint2D", "Borealise.Engine.RopeJoint2D", "Borealise.Engine.SpringJoint2D", "Borealise.Engine.Agent2D", "Borealise.Engine.CharacterController2D", "Borealise.Engine.Walker2D", "Borealise.Engine.Ladder2D", "Borealise.Engine.MovingPlatform2D",
            "Borealise.Engine.Door2D", "Borealise.Engine.Trigger2D", "Borealise.Engine.Pickup2D", "Borealise.Engine.Inventory2D"],
    };

    public static ModuleDefinition Physics3D { get; } = new("physics.3d", "3D physics", "Rigidbodies, colliders, joints and the character controller (BEPUphysics 2).")
    {
        Profiles = ThreeD,
        Requires = ["world.3d"],
        RuntimeAssemblies = ["Borealise.Engine.Physics3D", "BepuPhysics", "BepuUtilities"],
        Components =
        [
            "Borealise.Engine.Rigidbody", "Borealise.Engine.BoxCollider", "Borealise.Engine.SphereCollider", "Borealise.Engine.CapsuleCollider",
            "Borealise.Engine.CylinderCollider", "Borealise.Engine.MeshCollider", "Borealise.Engine.FixedJoint", "Borealise.Engine.BallJoint",
            "Borealise.Engine.HingeJoint", "Borealise.Engine.DistanceJoint", "Borealise.Engine.SpringJoint", "Borealise.Engine.CharacterController",
            "Borealise.Engine.CameraFollow3D", "Borealise.Engine.Walker3D", "Borealise.Engine.Agent3D", "Borealise.Engine.MovingPlatform3D",
        ],
    };

    public static ModuleDefinition Terrain { get; } = new("terrain", "Terrain", "Terrain worlds: terrain, roads, rivers, foliage and props, with collision.")
    {
        Profiles = ThreeD,
        Requires = ["world.3d", "physics.3d"],
        RuntimeAssemblies = ["Borealise.Engine.Terrain", "Borealise.Engine.Terrain.Components", "Clipper2Lib"],
        BuildAssets = ["shader:terrain-splat"],
        AssetTypes = ["Terrain"],
        Components = ["Borealise.Engine.WorldTerrain"],
    };

    public static ModuleDefinition Particles { get; } = new("particles", "Particles", "Particle systems: emission, shapes, lifetime modules, curves and gradients, simulated on the CPU.")
    {
        Requires = ["core"],
        RuntimeAssemblies = ["Borealise.Engine.Particles"],
        AssetTypes = ["ParticleSystem"],
        Components = ["Borealise.Engine.ParticleSystem"],
    };

    public static ModuleDefinition Particles2D { get; } = new("particles.2d", "2D particles", "Draws particle systems in 2D projects, batched with the sprites.")
    {
        Profiles = TwoD,
        Requires = ["particles", "world.2d"],
        Accompanies = "particles",
        RuntimeAssemblies = ["Borealise.Engine.Particles2D"],
    };

    public static ModuleDefinition Particles3D { get; } = new("particles.3d", "3D particles", "Draws particle systems in 3D projects: billboards and oriented quads, depth-tested and sorted.")
    {
        Profiles = ThreeD,
        Requires = ["particles", "world.3d"],
        Accompanies = "particles",
        RuntimeAssemblies = ["Borealise.Engine.Particles3D"],
        BuildAssets = ["shader:particle-3d"],
    };

    public static ModuleDefinition Discord { get; } = new("discord", "Discord", "Rich Presence, invitations and signing in with Discord for friends (the Discord Social SDK).")
    {
        Requires = ["core"],
        RuntimeAssemblies = ["Borealise.Engine.Discord", "Borealise.Engine.Discord.Sdk"],
        NativeLibraries = ["discord_partner_sdk.dll"],
        Components = ["Borealise.Engine.DiscordPresence"],
    };

    public static ModuleDefinition Browser { get; } = new("browser", "Embedded browser", "Chromium web pages rendered into textures, with a C# API and a JavaScript bridge. Ships BRLSBrowserHost.exe, CefSharp and CEF (about 360 MB).")
    {
        Requires = ["core", "runtime"],
        RuntimeAssemblies = ["Borealise.Engine.Browser", "Borealise.Engine.Browser.Protocol"],
        Components = [],
    };

    public static ModuleDefinition BrowserAudio { get; } = new("browser.audio", "Browser page audio", "Plays page audio through the scene's AudioMixer (the Browser group by default).")
    {
        Requires = ["browser", "audio"],
        Accompanies = "browser", // left out, not an error, when the project has no audio
        RuntimeAssemblies = ["Borealise.Engine.Browser.Audio"],
    };

    public static ModuleDefinition Browser2D { get; } = new("browser.2d", "2D browser surfaces", "Web pages on sprites, with mouse and keyboard input.")
    {
        Profiles = TwoD,
        Requires = ["browser", "world.2d"],
        RuntimeAssemblies = ["Borealise.Engine.Browser.World2D"],
        Components = ["Borealise.Engine.BrowserSurface2D"],
    };

    public static ModuleDefinition Browser3D { get; } = new("browser.3d", "3D browser surfaces", "Web pages on meshes (screens, terminals), with mouse picking through the mesh's UVs.")
    {
        Profiles = ThreeD,
        Requires = ["browser", "world.3d"],
        RuntimeAssemblies = ["Borealise.Engine.Browser.World3D"],
        Components = ["Borealise.Engine.BrowserSurface3D"],
    };

    public static IReadOnlyList<ModuleDefinition> All { get; } =
        [Core, Platform, Graphics, Assets, Runtime, Audio, Scripting, Networking, UI, DevTools, World2D, World3D, Physics2D, Physics3D, Terrain, Particles, Particles2D, Particles3D, Discord, Browser, BrowserAudio, Browser2D, Browser3D];
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.Extensions.Logging.Abstractions;
using Borealise.Engine.Build;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.Editor.Extensions;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Tests;

[EditorMenu("Tests/Sample Window")]
public sealed class SampleExtensionWindow : EditorWindow
{
    public override void OnGui(IEditorGui gui) => gui.Text("sample");
}

[EditorMenu("Tests//Broken")]
public sealed class BadPathExtensionWindow : EditorWindow
{
    public override void OnGui(IEditorGui gui) => gui.Text("bad path");
}

public sealed class NoConstructorExtensionWindow(string title) : EditorWindow
{
    public override string Title => title;

    public override void OnGui(IEditorGui gui) => gui.Text(title);
}

public sealed class EditingExtensionWindow : EditorWindow
{
    public override void OnOpen()
    {
        var player = Editor.Scene.Find("Player")!;
        Editor.Edit("Rename", () =>
        {
            player.Name = "Hero";
            Editor.Edit("Move", () => player.Transform.LocalPosition = new Vector3(1f, 2f, 3f));
        });
    }

    public override void OnGui(IEditorGui gui) => gui.Text("edits");
}

/// <summary>Hands the test what the editor gives a window.</summary>
public sealed class KeepingExtensionWindow : EditorWindow
{
    public static KeepingExtensionWindow? Last { get; private set; }

    public IEditorServices Services => Editor;

    public override void OnOpen() => Last = this;

    public override void OnGui(IEditorGui gui) => gui.Text("keeps");
}

public sealed class SampleTransformInspector : ComponentInspector<Transform>
{
    protected override void OnInspectorGui(IEditorGui gui, Transform component) => gui.Text(component.GameObject.Name);
}

public sealed class SampleSceneGizmos : SceneGizmos
{
    public override void OnDrawGizmos(ISceneGizmoDrawer draw) => draw.Rectangle(new Rect(0f, 0f, 1f, 1f), Color.Red);
}

/// <summary>Editor extensions: discovery, their settings and secrets, and a project's editor code built and loaded with its scripts.</summary>
public sealed class EditorExtensionTests : IDisposable
{
    private static readonly string[] EngineAssemblies = ["Core", "Mathematics", "ECS", "Input", "Serialization", "Scenes", "Bundles", "Editor.Extensions"];

    private readonly string _root = Directory.CreateTempSubdirectory("brls-extensions-").FullName;
    private DateTime _clock = DateTime.UtcNow;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Build servers may briefly hold files in obj/.
        }
    }

    [Fact]
    public void TheCatalog_FindsWindowsInspectorsAndGizmos_AndReportsWhatItCannotUse()
    {
        var catalog = ExtensionCatalog.From(typeof(EditorExtensionTests).Assembly);

        Assert.Contains((typeof(SampleExtensionWindow), "Tests/Sample Window"), catalog.Windows);
        Assert.Contains((typeof(BadPathExtensionWindow), (string?)null), catalog.Windows); // kept, without a menu item
        Assert.DoesNotContain(catalog.Windows, w => w.Type == typeof(NoConstructorExtensionWindow));
        Assert.Contains(typeof(SampleTransformInspector), catalog.Inspectors);
        Assert.Equal([typeof(SampleSceneGizmos)], catalog.Gizmos);
        Assert.DoesNotContain(typeof(SampleSceneGizmos), catalog.Inspectors);
        Assert.Contains(catalog.Problems, p => p.Contains(nameof(NoConstructorExtensionWindow), StringComparison.Ordinal));
        Assert.Contains(catalog.Problems, p => p.Contains("Tests//Broken", StringComparison.Ordinal));
        Assert.Equal("Borealise.Engine.Editor.Tests", catalog.Name);
    }

    private EditorContext OpenedScene(InMemoryLoggerProvider log)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        Directory.CreateDirectory(Path.Combine(_root, "Library"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.brls"),
            """{ "schemaVersion": 2, "name": "Main", "gameObjects": [ { "id": "11111111-1111-1111-1111-111111111111", "name": "Player" } ] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "T", "startupScene": "Scenes/Main.brls" }""");
        var session = new EditorSession(GameProject.Load(_root), ComponentRegistry.CreateDefault());
        session.OpenScene("Scenes/Main.brls");
        return new EditorContext
        {
            Session = session, PlayMode = new PlayModeController(session, NullLoggerFactory.Instance), Logger = log.CreateLogger("Editor"), // no more is used
            Window = null!, Device = null!, Renderer = null!, Resources = null!, SceneRenderer = null!, ImGui = null!, GameUI = null!, Logs = log, DiagnosticsSettings = null!, LogHub = null!,
        };
    }

    [Fact]
    public void AnEditOfAWindow_IsOneUndoStep_AndLeavesTheSceneUnsaved()
    {
        var context = OpenedScene(new InMemoryLoggerProvider());
        File.WriteAllText(Path.Combine(_root, "Library", "EditorExtensions.open"), typeof(EditingExtensionWindow).FullName);
        new ExtensionHost(context, () => true).Load(ExtensionCatalog.From(typeof(EditorExtensionTests).Assembly), "Tests"); // the window was open: it opens again

        var session = context.Session;
        Assert.Equal(new Vector3(1f, 2f, 3f), session.Scene.Find("Hero")!.Transform.LocalPosition);
        Assert.True(session.IsDirty);
        Assert.Equal("Rename", session.History.UndoLabel);

        context.Undo();
        Assert.Equal(Vector3.Zero, session.Scene.Find("Player")!.Transform.LocalPosition);
        Assert.False(session.IsDirty);
        Assert.False(session.History.CanUndo);
    }

    [Fact]
    public void AWindow_OpensAPrefabWrittenJustNow_AndSavesItOnlyWhenItHasChanges()
    {
        var context = OpenedScene(new InMemoryLoggerProvider());
        var saves = 0;
        File.WriteAllText(Path.Combine(_root, "Library", "EditorExtensions.open"), typeof(KeepingExtensionWindow).FullName);
        new ExtensionHost(context, () => ++saves > 0).Load(ExtensionCatalog.From(typeof(EditorExtensionTests).Assembly), "Tests");
        var editor = KeepingExtensionWindow.Last!.Services;

        Assert.False(editor.OpenPrefab("Worlds/New.brlsprefab"));
        Assert.Null(context.OpenPrefabRequest);
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Worlds"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Worlds", "New.brlsprefab"),
            """{ "schemaVersion": 3, "name": "New", "gameObjects": [ { "id": "22222222-2222-2222-2222-222222222222", "name": "New" } ] }""");
        Assert.True(editor.OpenPrefab("Worlds/New.brlsprefab"));
        var prefab = context.OpenPrefabRequest!.Value;

        Assert.True(editor.SavePrefab(prefab)); // not open: the file is all there is
        context.Session.OpenPrefab(prefab);
        Assert.True(editor.SavePrefab(prefab));
        Assert.Equal(0, saves);
        Assert.True(context.Edit("Rename", () => context.Session.Scene.Find("New")!.Name = "Newer"));
        Assert.True(editor.SavePrefab(prefab));
        Assert.Equal(1, saves);
    }

    [Fact]
    public void AnEditThatThrows_LeavesTheSceneAsItWas_AndIsTold()
    {
        var log = new InMemoryLoggerProvider();
        var context = OpenedScene(log);
        Assert.False(context.Edit("Break", () =>
        {
            context.Session.Scene.Find("Player")!.Name = "Half done";
            throw new InvalidOperationException("no such level");
        }));

        Assert.NotNull(context.Session.Scene.Find("Player"));
        Assert.False(context.Session.IsDirty);
        Assert.False(context.Session.History.CanUndo);
        Assert.Contains(log.Snapshot(), e => e.Exception?.Message == "no such level");
    }

    [Fact]
    public void AnEditInPlayMode_ChangesTheRunningGameOnly()
    {
        var context = OpenedScene(new InMemoryLoggerProvider());
        context.PlayMode.Play();
        Assert.True(context.Edit("Rename", () => context.ActiveScene.Find("Player")!.Name = "Hero"));
        Assert.NotNull(context.ActiveScene.Find("Hero"));
        context.PlayMode.Stop();
        Assert.NotNull(context.ActiveScene.Find("Player"));
        Assert.False(context.Session.IsDirty);
    }

    [Fact]
    public void Settings_AreKeptInTheProject_AndABrokenFileIsReplaced()
    {
        var settings = new ProjectExtensionSettings(_root, "My/Tools");
        settings.Write("item", "42");
        settings.Write("gone", "x");
        settings.Write("gone", null);
        var file = Path.Combine(_root, "ProjectSettings", "Extensions", "My_Tools.json");
        Assert.True(File.Exists(file));
        Assert.Equal("42", new ProjectExtensionSettings(_root, "My/Tools").Read("item"));
        Assert.Null(new ProjectExtensionSettings(_root, "My/Tools").Read("gone"));

        File.WriteAllText(file, "{ not json");
        var broken = new ProjectExtensionSettings(_root, "My/Tools");
        Assert.NotNull(broken.Problem);
        broken.Write("item", "7");
        Assert.Equal("7", new ProjectExtensionSettings(_root, "My/Tools").Read("item"));
    }

    [Fact]
    public void Secrets_AreForThisUserOnly()
    {
        var store = Path.Combine(_root, "secrets");
        var secrets = new EditorSecretStore(_root, "Tools", store);
        Assert.True(secrets.Available);
        secrets.Write("token", "super-secret-token");
        Assert.Equal("super-secret-token", new EditorSecretStore(_root, "Tools", store).Read("token"));
        var file = Assert.Single(Directory.GetFiles(store, "*.bin", SearchOption.AllDirectories));
        if (OperatingSystem.IsWindows())
        {
            Assert.DoesNotContain("super-secret-token", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file)), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.GetDirectoryName(file)!));
        }

        Assert.Null(new EditorSecretStore(Path.Combine(_root, "other"), "Tools", store).Read("token")); // per project

        File.WriteAllBytes(file, [1, 2, 3]);
        Assert.NotNull(new EditorSecretStore(_root, "Tools", store).Problem);
    }

    [Fact]
    public async Task AProjectsEditorCode_BuildsAndReloadsWithItsScripts_ButNeverInTheGamesBuild()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        Directory.CreateDirectory(Path.Combine(_root, "Scripts"));
        Directory.CreateDirectory(Path.Combine(_root, "Editor"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"),
            """{ "schemaVersion": 1, "name": "T", "startupScene": "Scenes/Main.brls", "scripts": { "project": "Scripts/Game.csproj", "editorProject": "Editor/Game.Editor.csproj" } }""");
        var references = string.Join("\n", EngineAssemblies.Select(n => $"""<Reference Include="{Path.Combine(AppContext.BaseDirectory, $"Borealise.Engine.{n}.dll")}" Private="false" />"""));
        File.WriteAllText(Path.Combine(_root, "Scripts", "Game.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>
              <ItemGroup>{references}</ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(_root, "Scripts", "Health.cs"), """
            namespace Game;
            [Borealise.Engine.ComponentId("Game.Health")]
            public sealed class Health : Borealise.Engine.Component { public int Points = 10; }
            """);
        File.WriteAllText(Path.Combine(_root, "Editor", "Game.Editor.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>
              <ItemGroup>{references}<ProjectReference Include="../Scripts/Game.csproj" /></ItemGroup>
            </Project>
            """);
        WriteEditorSource("Health Tool");

        var project = GameProject.Load(_root);
        Assert.Null(ScriptProject.For(project)!.EditorAssemblyName); // what the game's build and the Player compile
        var session = new EditorSession(project, ComponentRegistry.CreateDefault());
        var play = new PlayModeController(session, NullLoggerFactory.Instance);
        using var scripts = new ScriptReloadController(session, play, NullLogger.Instance);
        var reloads = 0;
        scripts.Reloaded += () => reloads++;

        await WaitFor(scripts, () => reloads == 1);
        Assert.Equal("Game.Editor", scripts.Extensions.Name);
        Assert.Equal("Game/Health Tool", Assert.Single(scripts.Extensions.Windows).MenuPath);
        Assert.Single(scripts.Extensions.Inspectors);
        Assert.Contains(session.Registry.Types, t => t.Value.Name == "Health"); // the game's components are registered, the editor code adds none

        WriteEditorSource("Health Doctor"); // editing only the editor code reloads too
        await WaitFor(scripts, () => reloads == 2);
        Assert.Equal("Game/Health Doctor", Assert.Single(scripts.Extensions.Windows).MenuPath);
        await WaitFor(scripts, () => scripts.LastUnloadCollected is not null);
        Assert.True(scripts.LastUnloadCollected);
    }

    private void WriteEditorSource(string menu)
    {
        var path = Path.Combine(_root, "Editor", "HealthTool.cs");
        File.WriteAllText(path, $$"""
            using Borealise.Engine.Editor.Extensions;
            namespace Game.Editor;
            [EditorMenu("Game/{{menu}}")]
            public sealed class HealthTool : EditorWindow { public override void OnGui(IEditorGui gui) => gui.Text("hp"); }
            public sealed class HealthInspector : ComponentInspector<Game.Health>
            {
                protected override void OnInspectorGui(IEditorGui gui, Game.Health component) => gui.Text(component.Points.ToString());
            }
            """);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(Random.Shared.Next(10, 10_000)));
    }

    private async Task WaitFor(ScriptReloadController scripts, Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddMinutes(2);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, $"Timed out; state {scripts.State}: {string.Join("\n", scripts.Diagnostics)}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
            _clock = _clock.AddSeconds(5); // skip poll and verification delays
            scripts.Update(_clock);
        }
    }
}

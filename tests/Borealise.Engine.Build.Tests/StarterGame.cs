// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Borealise.Engine.Assets;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI;

namespace Borealise.Engine.Build.Tests;

/// <summary>
/// A project made from one of the templates that are finished games, played without a window: its real scenes and scripts,
/// physics and UI, with simulated keys. Scenes the game loads replace the running one, as in the runtime.
/// </summary>
internal sealed class StarterGame : ISceneLoader, IDisposable
{
    public const float Step = 1f / 60f;

    private static readonly Lazy<Graphics.Text.Font> UIFont = new(Graphics.Text.Font.LoadDefault);

    private readonly AssetDatabase _assets;
    private readonly SceneSerializer _serializer;
    private readonly Type? _game; // null: a game of blocks has no rules in one place
    private string? _next;
    private long _frame;

    private StarterGame(GameProject project, ComponentRegistry registry, Assembly scripts)
    {
        _assets = AssetDatabase.OpenReadOnly(project.AssetsDirectory, EngineImporters.All());
        _serializer = new SceneSerializer(registry, _assets);
        _game = scripts.GetTypes().SingleOrDefault(t => t.Name is "Game" or "App");
        Project = project;
        GameLanguages.Load(_assets, NullLogger.Instance);
        Story.Begin();
        Scene = Load(project.StartupScene);
    }

    public GameProject Project { get; }

    public Scene Scene { get; private set; }

    public InputState Input { get; private set; } = new();

    public int Loads { get; private set; }

    /// <summary>What the game says it is doing: Title, Playing, Won ...</summary>
    public string State => Get<object>(Current, "State").ToString()!;

    private object Current => _game!.GetProperty("Current")!.GetValue(null)!;

    public static async Task<StarterGame> CreateAsync(string template)
    {
        var engine = EngineLocation.FindRoot();
        var folder = Directory.CreateTempSubdirectory("brls-starter-project-").FullName;
        var file = ProjectTemplates.Create(ProjectTemplates.List(EngineLocation.TemplatesDirectory(engine)).Single(t => t.Id == template), "Starter", folder, engine);
        var project = GameProject.Load(file);
        var registry = EngineModuleSet.CreateRegistry();
        var code = await DevelopmentScripts.LoadAsync(project, registry, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(code.Succeeded, string.Join("\n", code.Diagnostics));
        // A beginner's first build has no warnings. From the engine's sources it builds the engine too, and another test may
        // hold one of those files for a moment: that is not the game's.
        Assert.DoesNotContain(code.Diagnostics, d => !d.ToString().Contains("MSB3026", StringComparison.Ordinal));
        return new StarterGame(project, registry, registry.Types.Values.First(t => t.Name is "Game" or "App" or "Hero").Assembly);
    }

    /// <summary>A value of the running game's rules ("Score", "Hearts").</summary>
    public T Rule<T>(string name) => Get<T>(Current, name);

    public static T Get<T>(object owner, string name) =>
        (T)(owner.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)?.GetValue(owner)
            ?? owner.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner))!;

    /// <summary>The game's own component of this name, wherever it is.</summary>
    public IEnumerable<Component> All(string script) => Scene.GameObjects.Where(g => !g.IsDestroyed && g.ActiveInHierarchy).SelectMany(g => g.Components).Where(c => c.GetType().Name == script);

    public Component One(string script) => All(script).Single();

    public void Frames(int count, params Key[] held) => Frames(count, null, held);

    /// <param name="more">Sets other input of a frame: the mouse, a gamepad.</param>
    public void Frames(int count, Action<InputState>? more, params Key[] held)
    {
        for (var i = 0; i < count; i++)
        {
            Input.BeginFrame();
            foreach (var key in Enum.GetValues<Key>().Where(k => k != Key.Unknown))
            {
                Input.SetKey(key, held.Contains(key));
            }

            more?.Invoke(Input);
            _frame++;
            var step = Step * Scene.TimeScale;
            if (step > 0f)
            {
                Scene.FixedUpdate(step);
            }

            Scene.Update(new FrameTime(step, Step, _frame * Step, _frame * Step, _frame));
            UISystem.For(Scene)!.Update(Input, new Vector2(1280, 720), 1f, Step);
            if (_next is { } next)
            {
                _next = null;
                Scene.Unload();
                Scene = Load(next);
                Loads++;
            }
        }
    }

    public void RequestLoad(string path) => _next = path;

    public void RequestLoad(AssetRef scene) => _next = _assets.Get(scene.Guid)!.Path;

    public void Dispose()
    {
        Scene.Unload();
        Language.Load([]);
        Directory.Delete(Project.RootDirectory, recursive: true);
    }

    private Scene Load(string path)
    {
        var loaded = _serializer.Deserialize(File.ReadAllText(Project.ResolveAsset(path)), path);
        Assert.DoesNotContain(loaded.Diagnostics, d => d.Severity >= Serialization.DiagnosticSeverity.Warning);
        var scene = loaded.Scene;
        var provider = new PrefabProvider(_serializer, _assets, NullLogger.Instance);
        (scene.TextAssets, scene.Prefabs, scene.Input, scene.Loader, scene.RethrowScriptExceptions) = (provider, provider, Input, this, true);
        UISystem.Attach(scene, new UIServices(UIFont.Value, null, asset => _assets.ReadAllBytes(asset.Guid), null));
        scene.Start();
        return scene;
    }
}

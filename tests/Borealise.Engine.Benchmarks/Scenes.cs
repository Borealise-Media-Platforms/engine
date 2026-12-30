// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Tests;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;
using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.Benchmarks;

internal sealed record BenchmarkScene(string Name, int Size, Func<int, BenchmarkRun> Build);

/// <param name="Prepare">Not measured, before each frame.</param>
internal sealed record BenchmarkRun(Action Frame, Action Prepare, int WarmUp, Action End) : IDisposable
{
    public void Dispose() => End();
}

/// <summary>What games do most, each alone and made by code.</summary>
internal static class Scenes
{
    private const float Step = 1f / 60f;

    public static IReadOnlyList<BenchmarkScene> All { get; } =
    [
        new("sprites", 5000, n => Sprites(n, moving: false)),
        new("sprites-moving", 5000, n => Sprites(n, moving: true)),
        new("crates", 1000, n => Crates(n, asleep: false)),
        new("crates-asleep", 1000, n => Crates(n, asleep: true)),
        new("spawning", 5000, Spawning),
        new("unload", 10000, Unload),
        new("list", 300, List),
        new("waiting", 1000, Waiting),
    ];

    private static Scene NewScene() => new() { RethrowScriptExceptions = true };

    private static BenchmarkRun Playing(Scene scene, int warmUp, Action? each = null, Action? draw = null, Action? end = null)
    {
        scene.Start();
        var (time, frame) = (0d, 0L);
        return new BenchmarkRun(() =>
        {
            each?.Invoke();
            time += Step;
            scene.FixedUpdate(Step);
            scene.Update(new FrameTime(Step, Step, time, time, ++frame));
            draw?.Invoke();
        }, static () => { }, warmUp, () =>
        {
            scene.Unload();
            end?.Invoke();
        });
    }

    /// <summary>All in view; the drawing goes to a device that does nothing, so this is the engine's part of it.</summary>
    private static BenchmarkRun Sprites(int count, bool moving)
    {
        var folder = Directory.CreateTempSubdirectory("brls-bench-");
        Directory.CreateDirectory(Path.Combine(folder.FullName, "Assets"));
        File.WriteAllText(Path.Combine(folder.FullName, "Assets", "dot.svg"), """<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16"><circle cx="8" cy="8" r="7" fill="#fff"/></svg>""");
        var device = new FakeGraphicsDevice { Records = false };
        var assets = AssetDatabase.OpenForEditing(Path.Combine(folder.FullName, "Assets"), Path.Combine(folder.FullName, "Library"));
        var picture = assets.TryGetGuid("dot.svg", out var guid) ? new AssetRef(guid) : throw new InvalidOperationException("The picture was not imported.");
        var resources = new ResourceCache(device, assets, NullLogger.Instance);
        var renderer = new Renderer2D(device);
        var scenes = new SceneRenderer(renderer, resources, NullLogger.Instance, ModuleIntegration.CreatePasses([new World2D.Rendering.World2DModule()], renderer, resources, NullLoggerFactory.Instance));
        var scene = NewScene();
        scene.CreateGameObject("Camera").AddComponent<Camera>().OrthographicSize = 60f;
        var side = (int)MathF.Ceiling(MathF.Sqrt(count));
        var all = new List<Transform>();
        for (var i = 0; i < count; i++)
        {
            var one = scene.CreateGameObject("Sprite");
            one.Transform.Position = new Vector3((i % side) - (side * 0.5f), (i / side) - (side * 0.5f), 0f);
            var sprite = one.AddComponent<SpriteRenderer>();
            (sprite.Texture, sprite.SortingOrder) = (picture, i % 5);
            all.Add(one.Transform);
        }

        return Playing(scene, 20, moving ? () => all.ForEach(static t => t.Position += new Vector3(0.001f, 0f, 0f)) : null, () =>
        {
            scenes.Render(scene, 1920, 1080);
            if (scenes.Statistics.GetValueOrDefault(RenderStatistics.SpritesDrawn) != count)
            {
                throw new InvalidOperationException("Not all sprites were drawn: this measures nothing.");
            }
        }, () =>
        {
            scenes.Dispose();
            renderer.Dispose();
            resources.Dispose();
            device.Dispose();
            folder.Delete(recursive: true);
        });
    }

    /// <summary>Stacks of ten.</summary>
    private static BenchmarkRun Crates(int count, bool asleep)
    {
        var scene = NewScene();
        var ground = scene.CreateGameObject("Ground");
        ground.Transform.Position = new Vector3(0f, -1f, 0f);
        ground.AddComponent<BoxCollider2D>().Size = new Vector2(count, 1f);
        var pushed = new List<Rigidbody2D>();
        for (var i = 0; i < count; i++)
        {
            var crate = scene.CreateGameObject("Crate");
            crate.Transform.Position = new Vector3((i / 10 * 2f) - (count * 0.1f), i % 10, 0f);
            crate.AddComponent<BoxCollider2D>().Size = Vector2.One;
            pushed.Add(crate.AddComponent<Rigidbody2D>());
        }

        // A stack that nobody touches falls asleep after half a second.
        return Playing(scene, asleep ? 180 : 60, asleep ? null : () => pushed.ForEach(static b => b.AddForce(new Vector2(0f, 0.01f))));
    }

    /// <summary>200 a second come from a prefab and 200 go, among many others.</summary>
    private static BenchmarkRun Spawning(int others)
    {
        var scene = NewScene();
        for (var i = 0; i < others; i++)
        {
            scene.CreateGameObject("Other").AddComponent<SpriteRenderer>();
        }

        var serializer = new SceneSerializer(Physics2DComponents.Register(World2DComponents.Register(ComponentRegistry.CreateDefault())));
        var bullet = new Scene().CreateGameObject("Bullet");
        bullet.AddComponent<SpriteRenderer>();
        bullet.AddComponent<CircleCollider2D>().IsTrigger = true;
        bullet.AddComponent<Rigidbody2D>().GravityScale = 0f;
        var json = serializer.SerializePrefab(bullet);
        var (alive, owed, born) = (new Queue<GameObject>(), 0f, 0);
        return Playing(scene, 90, () =>
        {
            for (owed += 200f * Step; owed >= 1f; owed--)
            {
                var one = serializer.InstantiatePrefab(json, scene).Root;
                one.Transform.Position = new Vector3(born++ % 400 * 3f, 0f, 0f); // apart: this is not about bodies that meet
                alive.Enqueue(one);
                if (alive.Count > 200)
                {
                    alive.Dequeue().Destroy();
                }
            }
        });
    }

    /// <summary>The whole scene goes at once: a change of the level.</summary>
    private static BenchmarkRun Unload(int count)
    {
        Scene scene = null!;
        return new BenchmarkRun(() => scene.Unload(), () =>
        {
            scene = NewScene();
            for (var i = 0; i < count; i++)
            {
                scene.CreateGameObject("Thing").AddComponent<SpriteRenderer>();
            }

            scene.Start();
        }, 0, static () => { });
    }

    /// <summary>A long list, of which one number changes each frame.</summary>
    private static BenchmarkRun List(int rows)
    {
        var context = new UIContext(Font.LoadDefault());
        var column = new Panel { Layout = LayoutMode.Column };
        var numbers = new List<Label>();
        for (var i = 0; i < rows; i++)
        {
            var row = new Panel { Layout = LayoutMode.Row };
            var number = new Label { Text = "0" };
            row.AddChild(new Label { Text = "Row" });
            row.AddChild(number);
            column.AddChild(row);
            numbers.Add(number);
        }

        context.Root.AddChild(column);
        var (input, frame) = (new InputState(), 0);
        return new BenchmarkRun(() =>
        {
            numbers[frame % numbers.Count].Text = (++frame % 100).ToString(System.Globalization.CultureInfo.InvariantCulture);
            context.Update(input.ForUI, new Vector2(1920f, 1080f), 1f, Step);
            input.BeginFrame();
        }, static () => { }, 20, static () => { });
    }

    /// <summary>Methods that wait a moment, again and again.</summary>
    private static BenchmarkRun Waiting(int count)
    {
        var scene = NewScene();
        for (var i = 0; i < count; i++)
        {
            scene.CreateGameObject("Waiter").AddComponent<Waiter>();
        }

        return Playing(scene, 60);
    }

    private sealed class Waiter : Component
    {
        public override async void Start()
        {
            while (true)
            {
                await Wait.Seconds(this, 0.5f);
            }
        }
    }
}

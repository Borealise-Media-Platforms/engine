// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Runtime.ExceptionServices;
using Borealise.Engine.Assets;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.OpenGL;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Graphics.Vulkan.ShaderCompilation;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Borealise.Engine.World2D.Rendering;
using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.Runtime.Tests;

/// <summary>2D lights, their shadows, several cameras and maps: pixels on Vulkan and on OpenGL, whichever the machine has.</summary>
[Collection(nameof(RuntimeStatics))]
public sealed class Lighting2DTests : IDisposable
{
    private const int Size = 128; // the view is 10 units: 12.8 pixels each
    private readonly string _root = Directory.CreateTempSubdirectory("brls-lights-").FullName;
    private readonly LightQuality2D _quality = Lighting2D.Quality;

    public Lighting2DTests() => Lighting2D.Quality = LightQuality2D.Medium;

    public void Dispose()
    {
        Lighting2D.Quality = _quality;
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABox_CastsAShadow_AndIsLitItself(bool openGL) => Run(openGL, stage =>
    {
        var lamp = stage.Lamp(-3f, 0f, 9f);
        stage.Ambient(0.1f);
        stage.Box(0f, 0f, 1f, 2f);
        foreach (var quality in Enum.GetValues<LightQuality2D>())
        {
            Lighting2D.Quality = quality;
            var shot = stage.Shoot();
            if (quality == LightQuality2D.Off)
            {
                Assert.True(shot.Red(3f, 0f) > 40, $"{quality}: no shadows, {shot.Red(3f, 0f)}");
                continue;
            }

            Assert.InRange(shot.Red(3f, 0f), 23, 28);                    // behind it: the ambient light alone
            Assert.True(shot.Red(-0.4f, 0f) > 100, $"{quality}: the box, {shot.Red(-0.4f, 0f)}");
            Assert.True(shot.Red(3f, 4.5f) > 28, $"{quality}: beside the shadow, {shot.Red(3f, 4.5f)}");
            Assert.InRange(shot.Red(-3f, 0f), 230, 255);                 // at the lamp
            Assert.Equal(1, stage.Scenes.Statistics[RenderStatistics.Shadows2D]);
        }

        Lighting2D.Quality = LightQuality2D.Medium;
        var box = stage.Scene.FindObjectsOfType<ShadowCaster2D>().Single().Transform;
        box.Position = new Vector3(0f, -3f, 0f);
        Assert.True(stage.Shoot().Red(3f, 0f) > 40); // the shadow went along
        box.Position = Vector3.Zero;
        Assert.InRange(stage.Shoot().Red(3f, 0f), 23, 28);
        lamp.ShadowStrength = 0.5f;
        Assert.True(stage.Shoot().Red(3f, 0f) > 32); // half of the light gets through
        lamp.Shadows = false;
        Assert.True(stage.Shoot().Red(3f, 0f) > 40);
        Assert.False(stage.Scenes.Statistics.ContainsKey(RenderStatistics.Shadows2D));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASpot_ShinesOneWay_AndUp(bool openGL) => Run(openGL, stage =>
    {
        var lamp = stage.Lamp(0f, 0f, 5f);
        stage.Ambient(0f);
        (lamp.Kind, lamp.Angle, lamp.Falloff) = (LightKind2D.Spot, 60f, 1f);
        var right = stage.Shoot();
        Assert.InRange(right.Red(2.5f, 0f), 115, 140);
        Assert.Equal(0, right.Red(-2.5f, 0f));
        Assert.Equal(0, right.Red(0f, 2.5f));

        lamp.Transform.Rotation2D = 90f; // up is up on every backend
        var up = stage.Shoot();
        Assert.InRange(up.Red(0f, 2.5f), 115, 140);
        Assert.Equal(0, up.Red(0f, -2.5f));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lights_ReachOnlyTheirSortingOrders(bool openGL) => Run(openGL, stage =>
    {
        stage.Ambient(0.2f);
        var lamp = stage.Lamp(0f, 0f, 20f);
        (lamp.AllOrders, lamp.FromOrder, lamp.ToOrder) = (false, 5, 9);
        stage.Sprite(-2f, 0f, 2f, 2f).SortingOrder = 7;
        var sign = stage.Sprite(2f, 0f, 2f, 2f);
        sign.SortingOrder = 20;
        var shot = stage.Shoot();
        Assert.InRange(shot.Red(0f, 3f), 49, 53);  // the floor
        Assert.True(shot.Red(-2f, 0f) > 200);      // the one in the lamp's range
        Assert.InRange(shot.Red(2f, 0f), 49, 53);

        var ambient = stage.Scene.FindObjectsOfType<GlobalLight2D>().Single();
        (ambient.AllOrders, ambient.FromOrder, ambient.ToOrder) = (false, -100, 19);
        shot = stage.Shoot();
        Assert.Equal(255, shot.Red(2f, 0f));       // no global light covers it: it glows
        Assert.InRange(shot.Red(0f, 3f), 49, 53);
        Assert.True(shot.Red(-2f, 0f) > 200);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANormalMap_FacesTheLight(bool openGL) => Run(openGL, stage =>
    {
        stage.Ambient(0f);
        stage.Lamp(-4f, 0f, 9f);
        var plain = stage.Shoot().Red(0f, 0f);
        var floor = stage.Floor;
        floor.NormalMap = stage.Picture(64, 128, 200); // leans left, to the lamp
        var toward = stage.Shoot().Red(0f, 0f);
        floor.FlipX = true;
        var away = stage.Shoot().Red(0f, 0f);
        Assert.True(toward > plain + 10 && away < plain - 10, $"plain {plain}, toward {toward}, away {away}");
        floor.NormalMap = stage.Picture(128, 128, 255);
        Assert.InRange(stage.Shoot().Red(0f, 0f), plain - 2, plain + 2);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cameras_ShareTheScreen_LeaveOutLayers_AndSeeThrough(bool openGL) => Run(openGL, stage =>
    {
        stage.Floor.GameObject.Destroy();
        stage.Sprite(0f, 0f, 2f, 2f).Color = Color.Red;
        var secret = stage.Sprite(0f, 0f, 1f, 1f);
        (secret.Color, secret.SortingOrder) = (Color.Green, 1);
        secret.GameObject.AddComponent<ViewLayer>().Layer = "secret";
        stage.Camera.BackgroundColor = Color.Blue;
        stage.Camera.Viewport = new Rect(0f, 0f, 0.5f, 1f);
        stage.Camera.HiddenLayers = ["secret"];
        var other = stage.AddCamera();
        (other.Viewport, other.OrthographicSize, other.Order) = (new Rect(0.5f, 0.5f, 0.5f, 0.5f), 5f, 1);
        var shot = stage.Shoot();
        Assert.Equal(Color.Red, shot.Pixel(32, 64));     // the left half, without the secret
        Assert.Equal(Color.Blue, shot.Pixel(32, 4));
        Assert.Equal(Color.Green, shot.Pixel(96, 32));   // the upper right quarter: y = 0 is the top
        Assert.Equal(Color.Black, shot.Pixel(96, 96));   // nobody draws there
        Assert.Equal(new Vector2(64f, 0f), other.ViewportOrigin);
        Assert.True(other.Sees(new Vector2(96f, 32f)) && !stage.Camera.Sees(new Vector2(96f, 32f)));
        Assert.True(Vector2.Distance(Vector2.Zero, other.ScreenToWorld(new Vector2(96f, 32f))) < 0.01f);
        Assert.True(Vector3.Distance(new Vector3(96f, 32f, 0f), other.WorldToScreenPoint(Vector3.Zero) with { Z = 0f }) < 0.01f);

        stage.Camera.Viewport = new Rect(0f, 0f, 1f, 1f);
        (other.Viewport, other.SeeThrough, other.OnlyLayers) = (new Rect(0f, 0f, 1f, 1f), true, ["secret"]);
        shot = stage.Shoot();
        Assert.Equal(Color.Green, shot.Pixel(64, 64));
        Assert.Equal(Color.Red, shot.Pixel(54, 64));
        Assert.Equal(Color.Blue, shot.Pixel(4, 4));
        Assert.Same(stage.Camera, stage.Scene.MainCamera);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACameraPicture_IsShownByASprite_AndAMapHasMarkers(bool openGL) => Run(openGL, stage =>
    {
        stage.Ambient(0f);
        stage.Lamp(-4f, -4f, 0.1f); // the level is dark, the map is not
        stage.Floor.Color = Color.Green;
        var view = stage.File("Map.brlsview", new CameraPicture { Width = 40, Height = 40, Smooth = false }.ToJson());
        var hidden = stage.Sprite(0f, 0f, 4f, 4f);
        hidden.Texture = view;
        (hidden.SortingOrder, hidden.Pivot) = (5, new Vector2(0.5f, 0.5f));
        hidden.GameObject.AddComponent<ViewLayer>().Layer = "screen";
        var ambient = stage.Scene.FindObjectsOfType<GlobalLight2D>().Single();
        (ambient.AllOrders, ambient.FromOrder, ambient.ToOrder) = (false, -1, 1);

        var camera = stage.AddCamera();
        (camera.Picture, camera.OrthographicSize, camera.HiddenLayers) = (view, 5f, ["screen"]);
        var map = camera.GameObject.AddComponent<Minimap2D>();
        var goal = stage.Scene.CreateGameObject("Goal");
        goal.Transform.Position = new Vector3(0f, 500f, 0f);
        var marker = goal.AddComponent<MinimapMarker2D>();
        (marker.Color, marker.Size, marker.KeepOnMap) = (Color.Red, 0.2f, true);
        Assert.Same(stage.Camera, stage.Scene.MainCamera);
        var shot = stage.Shoot();
        Assert.Equal(Color.Green, shot.At(0f, 0f));   // the map on the sprite
        Assert.Equal(Color.Red, shot.At(0f, 1.7f));   // the goal, at its upper edge
        Assert.Equal(Color.Green, shot.At(0f, -1.7f));
        Assert.Equal(Color.Black, shot.At(3.5f, 0f)); // the level itself

        map.Unlit = false;
        Assert.Equal(Color.Black, stage.Shoot().At(0f, 0f));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutLights_NothingOfItRuns(bool openGL) => Run(openGL, stage =>
    {
        stage.Ambient(0.2f);
        stage.Box(0f, 0f, 1f, 1f);
        Assert.Equal(255, stage.Shoot().Red(3f, 3f));
        Assert.Equal(0, stage.Scenes.Statistics.GetValueOrDefault(RenderStatistics.Lights2D));
    });

    [Fact]
    public void ShadowRows_StopLightWhereItGoesIn_AndAsFarAsItGetsInside()
    {
        var scene = new Scene();
        var wall = scene.CreateGameObject("Wall");
        wall.Transform.Position = new Vector3(5f, 0f, 0f);
        var caster = wall.AddComponent<ShadowCaster2D>();
        (caster.Shape, caster.LightInside) = (ShadowShape2D.Own, 0.5f);
        caster.Points = [new Vector2(-1f, 2f), new Vector2(1f, 2f), new Vector2(1f, -2f), new Vector2(-1f, -2f)]; // clockwise is as good
        using var rows = new ShadowRows();
        rows.Begin(scene, null, 1024);
        Assert.Equal(0.45f, rows.Reach(Vector2.Zero, 10f, Vector2.Right), 3);
        Assert.Equal(1f, rows.Reach(Vector2.Zero, 10f, Vector2.Left));
        Assert.Equal(1f, rows.Reach(Vector2.Zero, 10f, new Vector2(1f, 1f)));
        Assert.Equal(1f, rows.Reach(new Vector2(5f, 0f), 10f, Vector2.Right)); // a light inside is not in its own way
        Assert.Equal(1f, rows.Reach(Vector2.Zero, 3f, Vector2.Right));         // it does not get that far

        caster.LightInside = 50f; // no farther than where it comes out
        rows.Begin(scene, null, 1024);
        Assert.Equal(0.6f, rows.Reach(Vector2.Zero, 10f, Vector2.Right), 3);
        caster.LightInside = 0f;
        wall.Transform.LocalScale = new Vector3(-1f, 1f, 1f);
        rows.Begin(scene, null, 1024);
        Assert.Equal(0.4f, rows.Reach(Vector2.Zero, 10f, Vector2.Right), 3); // mirrored is still solid
        rows.Begin(scene, _ => true, 1024);
        Assert.Equal(1f, rows.Reach(Vector2.Zero, 10f, Vector2.Right));
    }

    [Fact]
    public void ACasterTakesItsShape_FromTiles_Colliders_OrThePicture()
    {
        var scene = new Scene();
        var ground = scene.CreateGameObject("Ground");
        var map = ground.AddComponent<Tilemap>();
        map.SetTile(0, 0, 1);
        map.SetTile(1, 0, 1);
        var caster = ground.AddComponent<ShadowCaster2D>();
        Assert.Equal(ShadowShape2D.Tiles, caster.Resolved);
        var outline = Assert.Single(caster.Outlines());
        Assert.Equal(new Vector2(2f, 1f), Bounds(outline));
        Assert.Same(caster.Outlines(), caster.Outlines()); // not worked out every frame
        map.SetTile(2, 0, 1);
        Assert.Equal(new Vector2(3f, 1f), Bounds(Assert.Single(caster.Outlines())));

        var crate = scene.CreateGameObject("Crate");
        crate.AddComponent<SpriteRenderer>().Size = new Vector2(3f, 2f);
        caster = crate.AddComponent<ShadowCaster2D>();
        Assert.Equal(new Vector2(3f, 2f), Bounds(Assert.Single(caster.Outlines())));
        var box = crate.AddComponent<BoxCollider2D>();
        box.Size = new Vector2(1f, 0.5f);
        Assert.Equal(ShadowShape2D.Collider, caster.Resolved);
        Assert.Equal(new Vector2(1f, 0.5f), Bounds(Assert.Single(caster.Outlines())));
    }

    private static Vector2 Bounds(IReadOnlyList<Vector2> points) =>
        new(points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y));

    private void Run(bool openGL, Action<Stage> body)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        void OnDevice(IGraphicsDevice device)
        {
            using var stage = new Stage(device, _root);
            body(stage);
        }

        if (!openGL)
        {
            VulkanGraphicsDevice device;
            try
            {
                device = VulkanGraphicsDevice.CreateHeadless(Size, Size, NullLogger.Instance, new VulkanDeviceOptions { Validation = true }.WithShaderc());
            }
            catch (GraphicsInitializationException ex)
            {
                Assert.Skip($"No Vulkan 1.4 device available: {ex.Message}");
                throw;
            }

            using (device)
            {
                OnDevice(device);
            }

            Assert.True(device.Validation.Errors == 0, $"{device.Validation.Errors} validation error(s): {device.Validation.LastError}");
            return;
        }

        var loop = new Loop(OnDevice);
        try
        {
            using var window = new GameWindow(new GameWindowOptions { Hidden = true, Width = Size, Height = Size, VSync = false, OpenGL = true });
            window.Run(loop);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Assert.Skip($"No OpenGL window available: {ex.Message}");
        }

        if (loop.Skipped is { } reason)
        {
            Assert.Skip(reason);
        }

        loop.Failure?.Throw();
    }

    /// <summary>A white floor of the whole view, a camera and a target to draw it on.</summary>
    private sealed class Stage : IDisposable
    {
        private readonly IGraphicsDevice _device;
        private readonly string _root;
        private readonly AssetDatabase _assets;
        private readonly ResourceCache _resources;
        private readonly Renderer2D _renderer;
        private readonly AssetRef _white;
        private readonly RenderTarget2D _target;

        public Stage(IGraphicsDevice device, string root)
        {
            (_device, _root) = (device, root);
            _assets = AssetDatabase.OpenForEditing(Path.Combine(root, "Assets"), Path.Combine(root, "Library"));
            _resources = new ResourceCache(device, _assets, NullLogger.Instance);
            _renderer = new Renderer2D(device);
            _white = Picture(255, 255, 255);
            Scenes = new SceneRenderer(_renderer, _resources, NullLogger.Instance, ModuleIntegration.CreatePasses([new World2DModule()], _renderer, _resources, NullLoggerFactory.Instance));
            _target = device.CreateRenderTarget(Size, Size, SamplerState.PointClamp, "stage", depth: true);
            Camera = AddCamera();
            Floor = Sprite(0f, 0f, 40f, 40f);
        }

        public Scene Scene { get; } = new();

        public SceneRenderer Scenes { get; }

        public Camera Camera { get; }

        public SpriteRenderer Floor { get; }

        public Camera AddCamera()
        {
            var camera = Scene.CreateGameObject("Camera").AddComponent<Camera>();
            (camera.OrthographicSize, camera.BackgroundColor) = (5f, Color.Black);
            return camera;
        }

        public SpriteRenderer Sprite(float x, float y, float width, float height)
        {
            var thing = Scene.CreateGameObject("Sprite");
            thing.Transform.Position = new Vector3(x, y, 0f);
            var sprite = thing.AddComponent<SpriteRenderer>();
            (sprite.Texture, sprite.Size) = (_white, new Vector2(width, height));
            return sprite;
        }

        public void Box(float x, float y, float width, float height) => Sprite(x, y, width, height).GameObject.AddComponent<ShadowCaster2D>();

        public Light2D Lamp(float x, float y, float radius)
        {
            var thing = Scene.CreateGameObject("Lamp");
            thing.Transform.Position = new Vector3(x, y, 0f);
            var lamp = thing.AddComponent<Light2D>();
            lamp.Radius = radius;
            return lamp;
        }

        public void Ambient(float intensity) => Scene.CreateGameObject("Ambient").AddComponent<GlobalLight2D>().Intensity = intensity;

        public AssetRef File(string name, string text) => Add(name, System.Text.Encoding.UTF8.GetBytes(text));

        public AssetRef Picture(byte r, byte g, byte b)
        {
            using var png = new MemoryStream();
            new StbImageWriteSharp.ImageWriter().WritePng(Enumerable.Repeat(new[] { r, g, b, (byte)255 }, 16).SelectMany(p => p).ToArray(), 4, 4, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, png);
            return Add($"{Guid.NewGuid():N}.png", png.ToArray());
        }

        private AssetRef Add(string name, byte[] data)
        {
            var path = Path.Combine(_root, "Assets", name);
            System.IO.File.WriteAllBytes(path, data);
            _assets.Refresh();
            return new AssetRef(_assets.Assets.Single(a => a.Path.EndsWith(name, StringComparison.Ordinal)).Guid);
        }

        public Shot Shoot()
        {
            Scenes.Render(Scene, Size, Size, _target);
            _device.SetRenderTarget(_target);
            var pixels = new byte[Size * Size * 4];
            _device.ReadPixels(pixels);
            return new Shot(pixels);
        }

        public void Dispose()
        {
            _target.Dispose();
            Scenes.Dispose();
            _renderer.Dispose();
            _resources.Dispose();
        }
    }

    private sealed class Shot(byte[] pixels)
    {
        public Color Pixel(int x, int y)
        {
            var i = ((y * Size) + x) * 4;
            return Color.FromBytes(pixels[i], pixels[i + 1], pixels[i + 2], 255);
        }

        public Color At(float x, float y) => Pixel((int)((Size / 2f) + (x * Size / 10f)), (int)((Size / 2f) - (y * Size / 10f)));

        public int Red(float x, float y) => (int)MathF.Round(At(x, y).R * 255f);
    }

    private sealed class Loop(Action<IGraphicsDevice> body) : IGameLoop
    {
        public string? Skipped { get; private set; }

        public ExceptionDispatchInfo? Failure { get; private set; }

        public void Load(IGameWindow loaded)
        {
            var window = (GameWindow)loaded;
            try
            {
                if (window.GLContext is not { } context)
                {
                    Skipped = "The window has no OpenGL context.";
                    return;
                }

                using var device = OpenGLGraphicsDevice.Create(context, window.FramebufferWidth, window.FramebufferHeight);
                body(device);
            }
            catch (GraphicsInitializationException ex)
            {
                Skipped = ex.Message;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                window.Close();
            }
        }

        public void FixedUpdate(float fixedDeltaTime)
        {
        }

        public void Update(FrameTime time)
        {
        }

        public void Render(FrameTime time, float interpolation)
        {
        }

        public void Resize(int width, int height)
        {
        }

        public void Unload()
        {
        }
    }
}

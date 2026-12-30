// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

[Collection(UICounters.Name)] // counts layout passes, and the language of the whole process lays out every UI anew
public sealed class WorldLabelTests : IDisposable
{
    private static readonly AssetRef Bar = new(Guid.Parse("e1000000-0000-4000-8000-000000000002"));
    private static readonly Vector2 Window = new(800, 400);
    private readonly Scene _scene = new();
    private readonly UISystem _system;
    private readonly InputState _input = new();
    private readonly Camera _camera;
    private readonly GameObject _hero;

    public WorldLabelTests()
    {
        _system = UISystem.Attach(_scene, new UIServices(UIHarness.Font, null, _ => Encoding.UTF8.GetBytes(
            """{ "schemaVersion": 1, "root": { "type": "ProgressBar", "name": "Hp", "properties": { "width": "60", "height": "10" }, "bind": { "value": "hp" } } }"""), null));
        _camera = _scene.CreateGameObject("Camera").AddComponent<Camera>();
        (_camera.Projection, _camera.OrthographicSize, _camera.Transform.Position) = (CameraProjection.Orthographic, 5f, new Vector3(0, 0, 10));
        _hero = _scene.CreateGameObject("Hero");
    }

    public void Dispose() => _scene.Unload();

    private WorldLabel Label(Action<WorldLabel>? set = null)
    {
        var label = _hero.AddComponent<WorldLabel>();
        (label.Text, label.Offset) = ("Bo", Vector3.Zero);
        set?.Invoke(label);
        _scene.Start();
        return label;
    }

    private void Frame(float density = 1f, ScreenInsets insets = default)
    {
        _input.BeginFrame();
        _system.Update(_input, Window, density, 1f / 60f, insets);
        _scene.Update(new Core.Timing.FrameTime(0.016f, 0.016f, 0.016f, 0.016f, 1));
        (_camera.ViewportSize, _camera.PixelsPerPoint) = (Window * density, density);
        _system.PlaceLabels();
    }

    /// <summary>Where the middle of its lower edge is drawn, in window pixels.</summary>
    private static Vector2 Foot(WorldLabel label)
    {
        var box = label.Root!.Parent!.Bounds;
        return label.Root.Parent.ToContext(new Vector2(box.Center.X, box.Y + box.Height));
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(3f)]
    public void ItStandsOverItsObject_AsDenseAsTheScreenIs(float density)
    {
        var label = Label();
        _hero.Transform.Position = new Vector3(2f, 1f, 0f);
        Frame(density);
        var foot = Foot(label);
        Assert.InRange(foot.X, 479f, 481f); // 40 pixels a unit
        Assert.InRange(foot.Y, 159f, 161f);

        _camera.OrthographicSize = 2.5f; // zoomed in, and it is in its place in the same frame
        Frame(density);
        Assert.InRange(Foot(label).X, 559f, 561f);
        Assert.Equal(1f, label.Root!.Parent!.RenderScale);
    }

    [Fact]
    public void Moving_LaysNothingOutAgain()
    {
        var label = Label();
        Frame();
        Frame();
        var passes = label.Root!.Context!.Statistics.LayoutPasses;
        for (var i = 0; i < 20; i++)
        {
            _hero.Transform.Position += new Vector3(0.1f, 0f, 0f);
            Frame();
        }

        Assert.Equal(passes, label.Root.Context.Statistics.LayoutPasses);
        var corner = label.Root.Parent!.ToContext(Vector2.Zero);
        Assert.Equal(MathF.Round(corner.X), corner.X, 3); // on whole pixels
    }

    [Fact]
    public void ItGetsSmallerWithTheZoom_WhenAsked()
    {
        var label = Label(l => (l.FullSizeAt, l.Size) = (5f, 2f));
        Frame();
        Assert.Equal(2f, label.Root!.Parent!.RenderScale, 3);
        _camera.OrthographicSize = 10f;
        Frame();
        Assert.Equal(1f, label.Root.Parent.RenderScale, 3);
    }

    [Fact]
    public void AtTheEdge_ItStopsInTheSafeArea()
    {
        var label = Label(l => l.KeepOnScreen = true);
        _hero.Transform.Position = new Vector3(-100f, 0f, 0f);
        Frame(insets: new ScreenInsets(40, 0, 0, 0));
        Assert.Equal(40f, label.Root!.Parent!.ToContext(Vector2.Zero).X, 2);
        label.KeepOnScreen = false;
        Frame();
        Assert.True(Foot(label).X < -1000f);
    }

    [Fact]
    public void BehindAPerspectiveCamera_ItHides()
    {
        (_camera.Projection, _camera.FieldOfView) = (CameraProjection.Perspective, 60f);
        var label = Label(l => l.KeepOnScreen = true);
        Frame();
        Assert.InRange(Foot(label).X, 399f, 401f);
        _hero.Transform.Position = new Vector3(0f, 0f, 20f);
        Frame();
        Assert.Equal(UISystem.Nowhere, label.Root!.Parent!.Translate);
    }

    [Fact]
    public void ItGoesWithItsObject()
    {
        var label = Label();
        Frame();
        var holder = label.Root!.Parent!;
        _hero.SetActive(false);
        Assert.False(holder.Visible);
        _hero.SetActive(true);
        Assert.True(holder.Visible);
        _hero.Destroy();
        Frame();
        Assert.Empty(_system.Contexts.Single().Root.Children);
    }

    [Fact]
    public void ALayout_ShowsWhatTheObjectHas_AndClicksGoThroughUnlessAsked()
    {
        _hero.AddComponent<Health>();
        var label = Label(l => (l.Layout, l.Values) = (Bar, [new UIValueLink { Name = "hp", Value = "Health.Share" }]));
        Frame();
        Frame();
        Assert.Equal(0.75f, Assert.IsType<ProgressBar>(label.Root).Value, 3);
        var middle = Foot(label) - new Vector2(0f, 5f);
        Assert.Null(label.Root!.Context!.HitTest(middle));
    }

    [Fact]
    public void Settings_SurviveSerialization()
    {
        Label(l => (l.Layout, l.Size, l.FullSizeAt, l.KeepOnScreen, l.TakesClicks, l.Offset) = (Bar, 2f, 7f, true, true, new Vector3(1, 2, 3)));
        var serializer = new SceneSerializer(UIComponents.Register(ComponentRegistry.CreateDefault()));
        var copy = serializer.Deserialize(serializer.Serialize(_scene)).Scene.Find("Hero")!.GetComponent<WorldLabel>()!;
        Assert.Equal((Bar, 2f, 7f, true, true, new Vector3(1, 2, 3), "Bo"), (copy.Layout, copy.Size, copy.FullSizeAt, copy.KeepOnScreen, copy.TakesClicks, copy.Offset, copy.Text));
    }

    [Fact]
    public void AHundredOfThem_ArePlacedInNoTime()
    {
        for (var i = 0; i < 100; i++)
        {
            _scene.CreateGameObject($"E{i}").AddComponent<WorldLabel>().Text = $"Enemy {i}";
        }

        _scene.Start();
        Frame();
        var best = TimeSpan.MaxValue;
        for (var i = 0; i < 50; i++)
        {
            _camera.Transform.Position += new Vector3(0.01f, 0f, 0f);
            var from = System.Diagnostics.Stopwatch.GetTimestamp();
            _system.PlaceLabels();
            var took = System.Diagnostics.Stopwatch.GetElapsedTime(from);
            best = took < best ? took : best;
        }

        Assert.True(best < TimeSpan.FromMilliseconds(1), $"{best.TotalMilliseconds} ms");
    }

    private sealed class Health : Component
    {
        public float Share { get; set; } = 0.75f;
    }
}

/// <summary>The camera in a phone's screen, its corners and its strip for gestures.</summary>
public sealed class SafeAreaTests
{
    private static readonly ScreenInsets Camera = new(40, 10, 10, 24);

    [Fact]
    public void TheMainPanelsContent_StaysOffTheCamera_AndItsBackgroundDoesNot()
    {
        using var ui = new UIContext(UIHarness.Font) { Scale = 2f };
        var panel = new Panel { Width = UIUnit.Percent(100), Height = UIUnit.Percent(100), Padding = 5f };
        ui.Root.AddChild(panel);
        void Frame(ScreenInsets insets) => ui.Update(new InputState().ForUI, new Vector2(800, 400), 1f, 0f, pointerBlocked: false, insets);
        Frame(Camera);
        Assert.Equal(new Rect(5, 5, 390, 190), panel.ContentBounds); // off by default: an old screen stays as it was

        panel.KeepsToSafeArea = true;
        Frame(Camera);
        Assert.Equal(new Rect(0, 0, 400, 200), panel.Bounds);
        Assert.Equal(new Rect(25, 10, 365, 173), panel.ContentBounds);

        Frame(new ScreenInsets(10, 10, 40, 24)); // the phone turned by half a circle
        Assert.Equal(new Rect(10, 10, 365, 173), panel.ContentBounds);
    }

    [Fact]
    public void TheSwitch_IsKeptInTheLayout()
    {
        var saved = UILayoutSerializer.Save(new Panel { KeepsToSafeArea = true });
        Assert.True(UILayoutSerializer.Load(saved, "test").KeepsToSafeArea);
        Assert.DoesNotContain("keepsToSafeArea", UILayoutSerializer.Save(new Panel()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, 408f)]
    [InlineData(false, 392f)]
    public void TouchControls_StayOffItToo(bool avoid, float jump)
    {
        var scene = new Scene();
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, null, null));
        var controls = scene.CreateGameObject("Game").AddComponent<TouchControls>();
        controls.AvoidsCutouts = avoid;
        scene.Start();
        var input = new InputState { TouchScreen = true };
        input.SetTouch(0, new Vector2(100f + (avoid ? 68f : 24f), 200f), down: true); // the stick's middle: 40 pixels a unit
        input.SetTouch(1, new Vector2(100f, jump - 100f), down: true);
        system.Update(input, new Vector2(800, 400), 1f, 0f, new ScreenInsets(100, 0, 0, 60));
        var stick = system.Contexts.Single().Root.Children[0].Children[0].Bounds;
        Assert.Equal(avoid ? 100f : 24f, stick.X, 2);
        Assert.Equal(avoid ? 340f : 376f, stick.Y + stick.Height, 2);
    }

    [Fact]
    public void Scripts_KnowIt()
    {
        Screen.SetHost((new Vector2(800, 400), Camera));
        try
        {
            Assert.Equal(new Rect(40, 10, 750, 366), Screen.SafeArea);
        }
        finally
        {
            Screen.SetHost(null);
        }
    }
}

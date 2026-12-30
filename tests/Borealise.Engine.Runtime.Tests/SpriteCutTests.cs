// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Tests;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;
using Borealise.Engine.World2D.Rendering;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Runtime.Tests;

/// <summary>A picture cut out of a texture shows the same piece wherever it is used.</summary>
[Collection(nameof(RuntimeStatics))]
public sealed class SpriteCutTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-cuts-").FullName;
    private readonly FakeGraphicsDevice _device = new();
    private readonly AssetDatabase _assets;
    private readonly ResourceCache _resources;
    private readonly Guid _sheet;

    public SpriteCutTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        using (var file = File.Create(Path.Combine(_root, "Assets", "sheet.png")))
        {
            new StbImageWriteSharp.ImageWriter().WritePng(new byte[64 * 32 * 4], 64, 32, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, file);
        }

        _assets = AssetDatabase.OpenForEditing(Path.Combine(_root, "Assets"), Path.Combine(_root, "Library"));
        _sheet = _assets.Assets.Single().Guid;
        Cut("""[{ "id": "door", "name": "Door", "rect": [16, 8, 32, 16], "pivot": [0.5, 0], "border": [4, 3, 2, 1] }]""");
        _resources = new ResourceCache(_device, _assets, NullLogger.Instance);
    }

    private AssetRef Door => new(_sheet, "sprite/door");

    public void Dispose()
    {
        _resources.Dispose();
        _device.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private void Cut(string sprites) => Assert.Empty(_assets.UpdateSettings(_sheet, new JObject { ["pixelsPerUnit"] = 16, ["sprites"] = JArray.Parse(sprites) }));

    /// <summary>The part of the texture, in texels, that the last thing drawn with it shows.</summary>
    private Rect Shown()
    {
        var at = _device.Draws.FindLastIndex(d => d.Texture?.Width == 64);
        var vertices = _device.VerticesAtDraw[at].Take(4).ToList();
        return Rect.FromMinMax(
            new Vector2(vertices.Min(v => v.TexCoord.X) * 64f, vertices.Min(v => v.TexCoord.Y) * 32f),
            new Vector2(vertices.Max(v => v.TexCoord.X) * 64f, vertices.Max(v => v.TexCoord.Y) * 32f));
    }

    private Rect Draw(AssetRef texture, Rect source = default)
    {
        using var renderer = new Renderer2D(_device);
        using var scenes = new SceneRenderer(renderer, _resources, NullLogger.Instance, ModuleIntegration.CreatePasses([new World2DModule()], renderer, _resources, NullLoggerFactory.Instance));
        var scene = new Scene();
        var camera = scene.CreateGameObject("Camera").AddComponent<Camera>();
        var sprite = scene.CreateGameObject("Sprite").AddComponent<SpriteRenderer>();
        (sprite.Texture, sprite.SourceRect) = (texture, source);
        _device.Draws.Clear();
        _device.VerticesAtDraw.Clear();
        scenes.RenderView(scene, SceneRenderer.CreateView(camera, 64, 64), Color.Black);
        return Shown();
    }

    [Fact]
    public void Sprite_ShowsItsCut_AndASourceRectInsideIt()
    {
        Assert.Equal(new Rect(0, 0, 64, 32), Draw(new AssetRef(_sheet)));
        Assert.Equal(new Rect(16, 8, 32, 16), Draw(Door));
        Assert.Equal(new Rect(20, 10, 8, 4), Draw(new AssetRef(_sheet), new Rect(20, 10, 8, 4))); // as scenes had it before there were cuts
        Assert.Equal(new Rect(20, 10, 8, 4), Draw(Door, new Rect(4, 2, 8, 4)));
    }

    [Fact]
    public void GetSprite_FollowsAChange_AndShowsACutThatIsGoneAsMissing()
    {
        var part = _resources.GetSprite(Door);
        Assert.Equal((new Vector2(0.5f, 0f), new Vector4(4, 3, 2, 1), false), (part.Pivot, part.Border, part.IsWhole));

        Cut("""[{ "id": "door", "name": "Gate", "rect": [0, 0, 8, 8] }]"""); // another name and place, the same id
        Assert.Equal(new Rect(0, 0, 8, 8), _resources.GetSprite(Door).Rect);

        Cut("[]");
        Assert.Same(_resources.MissingTexture, _resources.GetSprite(Door).Texture);
        Assert.True(_resources.GetSprite(new AssetRef(_sheet)).IsWhole);
    }

    [Fact]
    public void ShowWholeOf_TakesSizeAndPivotOfThePicture()
    {
        using var renderer = new Renderer2D(_device);
        var module = new World2DModule();
        using var scenes = new SceneRenderer(renderer, _resources, NullLogger.Instance, ModuleIntegration.CreatePasses([module], renderer, _resources, NullLoggerFactory.Instance));
        var scene = new Scene();
        var sprite = scene.CreateGameObject("Sprite").AddComponent<SpriteRenderer>();

        Assert.False(sprite.ShowWholeOf(Door)); // no renderer: nobody knows the size
        Assert.Equal((Door, Vector2.One), (sprite.Texture, sprite.Size));

        module.SceneLoaded(scene);
        Assert.True(sprite.ShowWholeOf(Door));
        Assert.Equal((new Vector2(2f, 1f), new Vector2(0.5f, 0f)), (sprite.Size, sprite.Pivot));
        Assert.True(sprite.ShowWholeOf(new AssetRef(_sheet)));
        Assert.Equal((new Vector2(4f, 2f), new Vector2(0.5f, 0.5f)), (sprite.Size, sprite.Pivot));
        Assert.False(sprite.ShowWholeOf(new AssetRef(_sheet, "sprite/none")));
    }

    [Fact]
    public void UI_ShowsTheCut_AndUsesItsBorderAsTheFrame()
    {
        var scene = new Scene();
        using var renderer = new UIRenderer(_device, new Material(_device.CreateShader(new ShaderSource("ui", "", "")), BlendMode.Alpha, "ui"));
        var system = UISystem.Attach(scene, new UIServices(Graphics.Text.Font.LoadDefault(), null, null, null) { LoadSprite = asset => _resources.GetSprite(asset) });
        var root = system.CreateContext().Root;

        void Draw()
        {
            system.Update(new InputState(), new Vector2(200, 100), 1f, 0.016f);
            system.Render(renderer, 200, 100);
        }

        var image = root.AddChild(new UI.Widgets.Image { Asset = Door });
        Draw();
        Assert.Equal(new Vector2(32, 16), image.Bounds.Size); // as large as the cut, not as the sheet
        Assert.Equal(new Rect(16, 8, 32, 16), Shown());

        image.SourceRect = new Rect(4, 2, 8, 4);
        Draw();
        Assert.Equal(new Rect(20, 10, 8, 4), Shown());

        root.ClearChildren();
        root.AddChild(new Panel { BackgroundAsset = Door, Width = 100, Height = 50 });
        Draw();
        Assert.Equal(new Rect(16, 8, 4, 3), Shown()); // the top-left corner of the frame
    }
}

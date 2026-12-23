// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Tests;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

/// <summary>How often frosted glass copies the screen, on a device that only counts.</summary>
public sealed class BackdropTests : IDisposable
{
    private const int W = 800, H = 600;
    private readonly FakeGraphicsDevice _device = new();
    private readonly UIRenderer _renderer;
    private readonly Scene _scene = new();
    private readonly UISystem _ui;

    public BackdropTests()
    {
        _renderer = new UIRenderer(_device, new Material(_device.CreateShader(new ShaderSource("ui", "", "")), BlendMode.Alpha, "ui"));
        _ui = UISystem.Attach(_scene, new UIServices(UIHarness.Font, new MemoryClipboard(), _ => [], _ => null!, (_, _) => null!));
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _device.Dispose();
    }

    private Panel Add(int order, float x, float y, float width, float height, bool glass)
    {
        var context = _ui.CreateContext();
        context.SortOrder = order;
        return context.Root.AddChild(new Panel { Left = x, Top = y, Width = width, Height = height, BackgroundColor = new Color(0f, 0f, 0f, 0.5f), Frosted = glass });
    }

    /// <summary>Copies of the screen in one frame.</summary>
    private int Captures()
    {
        _ui.Update(new InputState(), new Vector2(W, H), 1f, 1f / 60f);
        _device.Copies.Clear();
        _ui.Render(_renderer, W, H);
        return _device.Copies.Count(c => c.Source is null);
    }

    [Fact]
    public void GlassInSeveralContexts_SharesOneCopy()
    {
        Add(0, 10, 10, 200, 60, glass: true);
        Add(1, 300, 200, 60, 20, glass: false); // a name tag clear of both
        Add(2, 10, 400, 300, 150, glass: true);

        Assert.Equal(1, Captures());
        Assert.Equal(1, Captures()); // and a new one every frame: the world behind it moves
    }

    [Fact]
    public void GlassOverSomethingNewlyDrawn_CopiesAgain()
    {
        Add(0, 10, 10, 200, 60, glass: true);
        Add(1, 100, 50, 300, 300, glass: true); // over the first
        Assert.Equal(2, Captures());

        Add(2, 420, 300, 300, 200, glass: true); // 20 pixels off the second: inside its blur
        Assert.Equal(3, Captures());
    }

    [Fact]
    public void GlassNobodySees_CopiesNothing()
    {
        var panel = Add(0, 10, 10, 200, 60, glass: true);
        panel.Opacity = 0f;
        Assert.Equal(0, Captures());

        panel.Opacity = 1f;
        Assert.Equal(1, Captures());
        panel.Visible = false;
        Assert.Equal(0, Captures());
    }

    [Fact]
    public void ARipple_DoesNotFillTheAtlas()
    {
        var context = _ui.CreateContext();
        var disc = context.Root.AddChild(new Panel { Left = 0, Top = 0, BackgroundColor = Color.White });
        for (var size = 100; size <= 520; size += 4)
        {
            (disc.Width, disc.Height, disc.CornerRadius) = (size, size, size / 2f);
            Captures();
        }

        Assert.True(_renderer.Atlas.ImageCount <= 2, $"{_renderer.Atlas.ImageCount} disc images");
        Assert.Equal(1, _renderer.Atlas.PageCount);
    }
}

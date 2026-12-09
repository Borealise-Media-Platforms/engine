// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Microsoft.Extensions.Logging.Abstractions;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;
using Borealise.Engine.Graphics.Vulkan.ShaderCompilation;

namespace Borealise.Engine.UI.Tests;

/// <summary>UI drawn through the Vulkan backend (headless) with validation: panels, rounded corners, text, clipping, batching.</summary>
[Collection(nameof(UIGpuGroup))]
public sealed class UIRenderingTests
{
    private const int W = 320, H = 200;

    private static void Run(Action<VulkanGraphicsDevice, UIRenderer> body)
    {
        VulkanGraphicsDevice device;
        try
        {
            device = VulkanGraphicsDevice.CreateHeadless(W, H, NullLogger.Instance, new VulkanDeviceOptions { Validation = true }.WithShaderc());
        }
        catch (GraphicsInitializationException ex)
        {
            Assert.Skip($"No Vulkan 1.4 device available: {ex.Message}");
            throw;
        }

        try
        {
            using var renderer2D = new Renderer2D(device);
            using var ui = new UIRenderer(device, renderer2D.DefaultMaterial);
            body(device, ui);
        }
        finally
        {
            device.Dispose();
        }

        Assert.True(device.Validation.Errors == 0, $"{device.Validation.Errors} validation error(s): {device.Validation.LastError}");
    }

    private static byte[] Frame(VulkanGraphicsDevice device, UIRenderer renderer, UIHarness ui)
    {
        ui.Frame();
        device.SetRenderTarget(null);
        device.Clear(Color.Black);
        renderer.Render(ui.Context, W, H);
        var pixels = new byte[W * H * 4];
        device.ReadPixels(pixels);
        device.Present();
        return pixels;
    }

    private static Color Pixel(byte[] rgba, int x, int y)
    {
        var i = ((y * W) + x) * 4;
        return Color.FromBytes(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
    }

    [Fact]
    public void PanelButtonAndText_Render_InOneDrawCall_AndCachedGeometryIsReused()
    {
        Run((device, renderer) =>
        {
            using var ui = new UIHarness(W, H);
            var panel = ui.Context.Root.AddChild(new Panel { Left = 20, Top = 20, Width = 200, Height = 120, BackgroundColor = Color.Blue, CornerRadius = 16, Layout = LayoutMode.Column, Padding = 16 });
            panel.AddChild(new Label { Text = "Zażółć gęślą jaźń", FontSize = 20, TextColor = Color.White });
            panel.AddChild(new ProgressBar { Value = 0.5f, Height = 10, Width = UIUnit.Percent(100), Margin = new Thickness(0, 8, 0, 0) });

            var pixels = Frame(device, renderer, ui);
            Assert.True(Pixel(pixels, 120, 120).B > 0.9f, "panel interior is blue");
            Assert.True(Pixel(pixels, 21, 21).B < 0.5f, "rounded corner is cut");
            Assert.True(Pixel(pixels, 5, 5).B < 0.01f, "outside the panel is black");
            var lit = 0;
            for (var y = 36; y < 62; y++)
            {
                for (var x = 36; x < 210; x++)
                {
                    lit += Pixel(pixels, x, y).R > 0.6f ? 1 : 0;
                }
            }

            Assert.True(lit > 150, $"text pixels expected, found {lit}");
            Assert.Equal(1, ui.Context.Statistics.DrawCalls); // shapes and glyphs share the atlas page
            var rebuilds = ui.Context.Statistics.GeometryRebuilds;
            Frame(device, renderer, ui);
            Assert.Equal(rebuilds, ui.Context.Statistics.GeometryRebuilds); // nothing changed: geometry reused
        });
    }

    [Fact]
    public void AnImage_FillsItsBox_WithRoundedCorners()
    {
        Run((device, renderer) =>
        {
            using var texture = device.CreateTexture(Borealise.Engine.Graphics.Image.Solid(32, 18, Color.White), SamplerState.LinearClamp, "wide"); // 16:9 into a square
            using var ui = new UIHarness(W, H);
            ui.Context.Root.AddChild(new Borealise.Engine.UI.Widgets.Image { Texture = texture, ScaleMode = ImageScaleMode.Fill, Left = 40, Top = 40, Width = 100, Height = 100, CornerRadius = 20 });

            var pixels = Frame(device, renderer, ui);
            Assert.True(Pixel(pixels, 90, 90).R > 0.9f, "the middle is drawn");
            Assert.True(Pixel(pixels, 90, 41).R > 0.9f, "it covers the box (cropped, not letterboxed)");
            Assert.True(Pixel(pixels, 42, 42).R < 0.1f, "the corner is cut");
            Assert.True(Pixel(pixels, 30, 90).R < 0.1f, "nothing past the box");
        });
    }

    [Fact]
    public void AnImage_FadesSideways_Smoothly()
    {
        Run((device, renderer) =>
        {
            using var texture = device.CreateTexture(Borealise.Engine.Graphics.Image.Solid(8, 8, Color.White), SamplerState.LinearClamp, "white");
            using var ui = new UIHarness(W, H);
            ui.Context.Root.AddChild(new FadedImage(texture) { Left = 0, Top = 0, Width = W, Height = 40 });

            var pixels = Frame(device, renderer, ui);
            var (left, middle, right) = (Pixel(pixels, 2, 20).R, Pixel(pixels, W / 2, 20).R, Pixel(pixels, W - 3, 20).R);
            Assert.True(left > 0.95f && right < 0.05f, $"from {left} to {right}");
            Assert.InRange(middle, 0.4f, 0.6f); // blended across, not in steps
            for (var x = 1; x < W; x++)
            {
                Assert.True(Pixel(pixels, x, 20).R <= Pixel(pixels, x - 1, 20).R + 0.01f, $"brighter again at {x}");
            }
        });
    }

    [Fact]
    public void AClippingPanelWithARadius_CutsItsChildren_ToItsRoundedShape()
    {
        Run((device, renderer) =>
        {
            using var ui = new UIHarness(W, H);
            var card = ui.Context.Root.AddChild(new Panel { Left = 40, Top = 40, Width = 120, Height = 80, CornerRadius = 24, Overflow = Overflow.Clip });
            card.AddChild(new Panel { Width = UIUnit.Percent(100), Height = UIUnit.Percent(100), BackgroundColor = Color.Red });

            var pixels = Frame(device, renderer, ui);
            Assert.True(Pixel(pixels, 100, 80).R > 0.9f, "the middle is drawn");
            Assert.True(Pixel(pixels, 100, 41).R > 0.9f, "the top edge between the corners is drawn");
            Assert.True(Pixel(pixels, 42, 42).R < 0.05f, "the top-left corner is cut");
            Assert.True(Pixel(pixels, 157, 117).R < 0.05f, "the bottom-right corner is cut");
            var edge = Pixel(pixels, 47, 46).R; // on the curve: about 42% covered
            Assert.InRange(edge, 0.05f, 0.95f);
        });
    }

    [Fact]
    public void HugePills_AndFieldsShorterThanALine_Paint()
    {
        Run((device, renderer) =>
        {
            using var ui = new UIHarness(W, H);
            ui.Context.Root.AddChild(new Panel { Left = 0, Top = 0, Width = 1200, Height = 1100, CornerRadius = 999, BackgroundColor = Color.Red }); // corners past an atlas page
            var field = ui.Context.Root.AddChild(new TextField { Left = 10, Top = 10, Width = 80, Height = 4, Text = "caret" });
            field.Focus();
            var pixels = Frame(device, renderer, ui); // threw before: corner disc too big, caret clamp min > max
            Assert.True(Pixel(pixels, 160, 100).R > 0.9f);
        });
    }

    [Fact]
    public void AMovedChild_IsClippedWhereItsParentIs_NotWhereItMovedFrom()
    {
        Run((device, renderer) =>
        {
            using var ui = new UIHarness(W, H);
            var view = ui.Context.Root.AddChild(new UIElement { Left = 0, Top = 0, Width = 100, Height = 40, Overflow = Overflow.Clip });
            var strip = view.AddChild(new Panel { Width = 200, Height = 40, BackgroundColor = Color.Red });
            ui.Frame();
            strip.Translate = new Vector2(-50f, 0f); // a marquee half way along
            var pixels = Frame(device, renderer, ui);
            Assert.True(Pixel(pixels, 90, 20).R > 0.9f, "what slid in shows up to the view's right edge");
            Assert.True(Pixel(pixels, 120, 20).R < 0.01f, "nothing past the view");
        });
    }

    [Fact]
    public void AMarquee_DrawsTheTextThatSlidesIn()
    {
        Run((device, renderer) =>
        {
            using var ui = new UIHarness(W, H);
            var line = new string('M', 40);
            var marquee = ui.Context.Root.AddChild(new Marquee(new Label { Text = line }) { Left = 0, Top = 0, Width = 100, Height = 30 });
            ui.Frame();
            marquee.Label.Translate = new Vector2(-marquee.Excess, 0f); // slid to its end
            var pixels = Frame(device, renderer, ui);
            var lit = Enumerable.Range(60, 40).Count(x => Pixel(pixels, x, 12).G > 0.3f);
            Assert.True(lit > 5, "the end of the line is drawn in the view's right half");
        });
    }

    [Fact]
    public void ScrollView_ClipsItsContent()
    {
        Run((device, renderer) =>
        {
            using var ui = new UIHarness(W, H);
            var scroll = ui.Context.Root.AddChild(new ScrollView { Left = 0, Top = 0, Width = 100, Height = 50 });
            scroll.Content.AddChild(new Panel { Height = 200, BackgroundColor = Color.Red });
            var pixels = Frame(device, renderer, ui);
            Assert.True(Pixel(pixels, 40, 25).R > 0.9f);
            Assert.True(Pixel(pixels, 40, 120).R < 0.01f, "content below the view is clipped");
        });
    }

    [Fact]
    public void Gradients_BlendBetweenStops_InsideRoundedCorners_AndThroughClips()
    {
        Run((device, renderer) =>
        {
            using var ui = new UIHarness(W, H);
            var stops = new Gradient([new(0f, Color.Red), new(0.5f, Color.Green), new(1f, Color.Blue)]);
            ui.Context.Root.AddChild(new Panel { Left = 20, Top = 20, Width = 200, Height = 100, CornerRadius = 16, BackgroundGradient = stops });
            var scroll = ui.Context.Root.AddChild(new ScrollView { Left = 240, Top = 20, Width = 60, Height = 50 });
            scroll.Content.AddChild(new Panel { Height = 100, BackgroundGradient = Gradient.Linear(Color.Red, Color.Blue, 90f) });
            ui.Context.Root.AddChild(new BandBeside { Left = 120, Top = 140, Width = 40, Height = 40 });

            var pixels = Frame(device, renderer, ui);
            Assert.True(Pixel(pixels, 23, 70).R > 0.9f, "the start is the first stop");
            Assert.True(Pixel(pixels, 120, 70).G > 0.9f, "the middle stop is exact (the quads split there)");
            Assert.True(Pixel(pixels, 217, 70).B > 0.9f, "the end is the last stop");
            Assert.InRange(Pixel(pixels, 70, 70).R, 0.4f, 0.6f); // halfway between red and green
            Assert.True(Pixel(pixels, 21, 21).R < 0.5f, "rounded corner is cut");
            Assert.InRange(Pixel(pixels, 270, 68).B, 0.35f, 0.6f); // just above the clip: half way down the 100-tall gradient
            Assert.True(Pixel(pixels, 270, 90).B < 0.01f, "clipped below the view");
            Assert.True(Pixel(pixels, 100, 160).R < 0.01f && Pixel(pixels, 100, 160).G < 0.01f, "a stop beside the box paints nothing beside it");
            Assert.True(Pixel(pixels, 121, 141).R < 0.5f, "the circle's corner stays round");
        });
    }

    [Fact]
    public void Frosted_ShowsWhatEarlierLayersDrew_Blurred_InsideTheBox()
    {
        Run((device, renderer) =>
        {
            using var below = new UIHarness(W, H);
            below.Context.Root.AddChild(new Panel { Left = 0, Top = 0, Width = 160, Height = H, BackgroundColor = Color.Red });
            using var glass = new UIHarness(W, H);
            glass.Context.Root.AddChild(new Panel { Left = 100, Top = 40, Width = 120, Height = 80, CornerRadius = 12, Frosted = true });

            below.Frame();
            glass.Frame();
            device.SetRenderTarget(null);
            device.Clear(Color.Black);
            renderer.Render(below.Context, W, H);
            renderer.Render(glass.Context, W, H);
            var pixels = new byte[W * H * 4];
            device.ReadPixels(pixels);
            device.Present();

            Assert.True(Pixel(pixels, 110, 80).R > 0.8f, "red from the layer below shows through");
            Assert.True(Pixel(pixels, 210, 80).R < 0.2f, "black stays black far from the edge");
            Assert.InRange(Pixel(pixels, 162, 80).R, 0.15f, 0.85f); // the hard edge at x = 160 is blurred
            Assert.True(Pixel(pixels, 180, 30).R < 0.01f, "nothing outside the box");
        });
    }
}

/// <summary>A circle filled through the span overload with a stop far left of it, as a skeleton's shimmer band beside it.</summary>
internal sealed class FadedImage(Texture2D texture) : UIElement
{
    protected internal override void Paint(UIPainter painter, in ResolvedStyle style) => painter.DrawImage(texture, Bounds, Color.White, Color.White with { A = 0f });
}

internal sealed class BandBeside : UIElement
{
    private readonly GradientStop[] _stops = [new(-3f, Color.Green), new(0f, Color.Red), new(1f, Color.Red)];

    protected internal override void Paint(UIPainter painter, in ResolvedStyle style) => painter.FillGradient(Bounds, _stops, 0f, 20f);
}

[CollectionDefinition(nameof(UIGpuGroup), DisableParallelization = true)]
public sealed class UIGpuGroup;

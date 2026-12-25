// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Tests;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Reactivity;
using Borealise.Engine.Scenes;
using Xunit;

namespace Borealise.Engine.UI.Tests;

/// <summary>An app draws only when its interface says it changed: too seldom shows old things, too often wakes a sleeping laptop.</summary>
public sealed class NeedsDrawTests
{
    [Fact]
    public void OnlyWhatShowsAsksForADraw()
    {
        using var device = new FakeGraphicsDevice();
        using var renderer = new UIRenderer(device, new Material(device.CreateShader(new ShaderSource("ui", "", "")), BlendMode.Alpha, "ui"));
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var input = new InputState();
        var text = Signal.Create("one");
        var ui = system.CreateContext().UseDesign();
        UIElement label = null!;
        ui.Mount(() => V.Column(label = V.Text("").Text(() => text.Value)));

        bool Frame(float seconds = 1f / 60f)
        {
            system.Update(input, new Vector2(400, 300), 1f, seconds);
            input.BeginFrame();
            var needed = system.NeedsDraw;
            system.Render(renderer, 400, 300);
            return needed;
        }

        Assert.True(Frame());
        Assert.False(Frame());
        text.Value = "two";
        Assert.True(Frame());
        Assert.False(Frame());

        label.AnimateOpacity(0.5f, Motion.Tween(0.05f));
        Assert.True(Frame());
        Assert.True(Frame());
        Frame(1f);
        Assert.False(Frame());

        var rang = false;
        label.After(0.5f, () => rang = true);
        Assert.False(Frame(0.2f)); // waiting is not moving
        Assert.False(Frame(0.4f));
        Assert.True(rang);

        ui.Visible = false;
        Assert.True(Frame());
        Assert.False(Frame());
        ui.Visible = true;
        Assert.True(Frame());
        ui.Dispose();
        Assert.True(Frame());
        Assert.False(Frame());
    }
}

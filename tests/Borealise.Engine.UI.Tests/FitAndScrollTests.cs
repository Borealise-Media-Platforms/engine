// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using Borealise.Engine.UI.Widgets;
using Xunit;

namespace Borealise.Engine.UI.Tests;

public sealed class FitAndScrollTests
{
    [Theory]
    [InlineData(2048f, 1f)] // at the design width
    [InlineData(4096f, 1f)] // never grows past it by default
    [InlineData(1024f, 0.5f)] // half as wide: half as large
    [InlineData(320f, 1f / 2.2f)] // never smaller than the floor
    public void FitScale_FollowsTheWindowWidth_WithinLimits(float window, float expected) =>
        Assert.Equal(expected, UIContext.FitScale(window, 2048f, 1f / 2.2f, 1f), 3);

    [Theory]
    [InlineData(390f, 844f, 390f / 410f)] // a phone upright: its width is the short side
    [InlineData(844f, 390f, 390f / 410f)] // turned: its height is
    [InlineData(1280f, 800f, 1f)] // larger than the design: not grown
    public void FitScale_WithBothReferences_FollowsTheShortSide(float width, float height, float expected) =>
        Assert.Equal(expected, UIContext.FitScale(width, height, 410f, 410f, 1f / 2.2f, 1f), 3);

    [Fact]
    public void FitScale_WithoutReference_IsOne() => Assert.Equal(1f, UIContext.FitScale(800f, null, 0.5f, 1f));

    [Fact]
    public void Ease_ApproachesTheTarget_WithoutOvershoot_AndSettles()
    {
        var offset = 0f;
        for (var frame = 0; frame < 120 && offset != 100f; frame++)
        {
            var next = ScrollView.Ease(offset, 100f, 16f, 1f / 60f);
            Assert.InRange(next, offset, 100f);
            offset = next;
        }

        Assert.Equal(100f, offset); // snaps once it is close
    }

    [Theory]
    [InlineData(true, 60f, 0)] // a finger scrolls and does not click
    [InlineData(false, 0f, 1)] // a mouse drag only moves the pointer
    public void Swipe_ScrollsTheViewUnderAFinger(bool touch, float scrolled, int clicks)
    {
        using var ui = new UIHarness(400, 200);
        var view = ui.Context.Root.AddChild(new ScrollView { Width = 200, Height = 100 });
        var clicked = 0;
        var row = view.Content.AddChild(new UIElement { Width = 100, Height = 400, HitTestVisible = true });
        row.PointerClicked += (_, _) => clicked++;
        ui.Frame();
        ui.Input.PointerIsTouch = touch;
        ui.Input.SetMousePosition(new(50, 80));
        ui.Input.SetMouseButton(MouseButton.Left, true);
        ui.Frame();
        ui.Input.BeginFrame();
        ui.Input.SetMousePosition(new(50, 20));
        ui.Frame();
        ui.Input.BeginFrame();
        ui.Input.SetMouseButton(MouseButton.Left, false);
        ui.Frame();

        Assert.Equal(scrolled, view.ScrollOffset, 1);
        Assert.Equal(clicks, clicked);
    }

    [Fact]
    public void Marquee_RestsGlidesRestsAndReturns_AndStaysStillWhenItFits()
    {
        Assert.Equal(0f, Marquee.OffsetAt(1f, 64f, 32f)); // resting at the start
        Assert.Equal(32f, Marquee.OffsetAt(Marquee.Pause + 1f, 64f, 32f), 3); // half way out
        Assert.Equal(64f, Marquee.OffsetAt(Marquee.Pause + 2.5f, 64f, 32f), 3); // resting at the end
        Assert.Equal(32f, Marquee.OffsetAt((2f * Marquee.Pause) + 3f, 64f, 32f), 3); // half way back
        Assert.Equal(0f, Marquee.OffsetAt(99f, 0f, 32f)); // fits: never moves
    }

    [Fact]
    public void Marquee_InARowThatShrinksIt_SlidesTheWholeLine_EvenWhenItsTextComesLater()
    {
        using var ui = new UIHarness(400, 200);
        var text = new Label { Text = "" };
        var marquee = new Marquee(text) { FlexGrow = 1f, MinWidth = 0f };
        var row = ui.Context.Root.AddChild(new UIElement { Layout = LayoutMode.Row, Width = 120, Height = 30 });
        row.AddChild(marquee);
        row.AddChild(new UIElement { Width = 20, Height = 20 });
        ui.Frame();
        text.Text = "xor - REN (Official Music Video) (George Ezra cover, live at somewhere)";
        ui.Frame();

        var natural = LayoutEngine.Size(text, float.PositiveInfinity, 30f, false, false).X;
        Assert.Equal(100f, marquee.Bounds.Width, 1);
        Assert.Equal(natural - marquee.ContentBounds.Width, marquee.Excess, 1); // all of what is hidden
        Assert.True(text.Bounds.Width >= natural - 0.5f, "the label keeps its whole width inside the clip");
    }
}

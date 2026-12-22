// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.CompilerServices;

namespace Borealise.Engine.UI.Tests;

/// <summary>Every element in a context's tree ticks once a frame, whatever happened to the tree in between.</summary>
public sealed class TickingTests
{
    [Fact]
    public void ElementsTick_FromTheFrameTheyJoin_UntilTheyLeave()
    {
        using var ui = new UIHarness();
        var parent = new Ticker();
        var child = parent.AddChild(new Ticker()); // joined before its parent did
        ui.Context.Root.AddChild(parent);
        ui.Frame();
        ui.Frame();
        Assert.Equal((2, 2), (parent.Ticks, child.Ticks));

        ui.Context.Overlay.AddChild(child); // moved to another parent
        ui.Frame();
        Assert.Equal((3, 3), (parent.Ticks, child.Ticks));

        parent.RemoveFromParent();
        ui.Frame();
        Assert.Equal((3, 4), (parent.Ticks, child.Ticks));
    }

    [Fact]
    public void ATreeChangedByATick_IsWalkedAsItWas_AndTheNewOneTicksNextFrame()
    {
        using var ui = new UIHarness();
        var late = new Ticker();
        var gone = new Ticker();
        var first = ui.Context.Root.AddChild(new Ticker());
        ui.Context.Root.AddChild(gone);
        first.Ticked = () =>
        {
            gone.RemoveFromParent();
            ui.Context.Root.AddChild(late);
        };
        ui.Frame();
        Assert.Equal((1, 1, 0), (first.Ticks, gone.Ticks, late.Ticks));

        first.Ticked = null;
        ui.Frame();
        Assert.Equal((2, 1, 1), (first.Ticks, gone.Ticks, late.Ticks));
    }

    [Fact]
    public void ATick_MayDisposeItsContext()
    {
        var ui = new UIHarness();
        ui.Context.Root.AddChild(new Ticker { Ticked = ui.Context.Dispose });
        ui.Frame();
        Assert.True(ui.Context.IsDisposed);
    }

    [Fact]
    public void ARemovedElement_IsLetGo_EvenWhenItsContextRunsNoMoreFrames()
    {
        using var ui = new UIHarness();
        var element = AddTickAndRemove(ui);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(element.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AddTickAndRemove(UIHarness ui)
    {
        var element = ui.Context.Root.AddChild(new Ticker());
        ui.Frame();
        element.RemoveFromParent();
        return new WeakReference(element);
    }

    private sealed class Ticker : UIElement
    {
        public int Ticks { get; private set; }

        public Action? Ticked { get; set; }

        protected internal override bool Tick(float deltaSeconds)
        {
            Ticks++;
            Ticked?.Invoke();
            return false;
        }
    }
}

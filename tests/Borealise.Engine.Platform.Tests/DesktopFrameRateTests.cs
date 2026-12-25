// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Core.Timing;

namespace Borealise.Engine.Platform.Tests;

public class DesktopFrameRateTests
{
    [Theory]
    [InlineData(FrameRate.Unlimited, 0, 144, 0)] // the engine's defaults change nothing
    [InlineData(FrameRate.Unlimited, 30, 144, 0)]
    [InlineData(FrameRate.Display, 30, 144, 144)]
    [InlineData(FrameRate.Display, 30, 59, 60)] // 59.94 Hz as Windows reports it
    [InlineData(FrameRate.Display, 30, 0, 60)] // unknown
    [InlineData(120, 30, 60, 120)]
    public void Focused_FollowsTheLimit(int limit, int unfocused, int display, int expected) =>
        Assert.Equal(expected, DesktopFrameRate.Of(minimized: false, focused: true, limit, unfocused, display));

    [Theory]
    [InlineData(FrameRate.Unlimited, 0, 0)]
    [InlineData(FrameRate.Unlimited, 30, 30)]
    [InlineData(FrameRate.Display, 30, 30)]
    [InlineData(FrameRate.Display, 0, 144)]
    [InlineData(20, 30, 20)] // never more than with the focus
    public void Unfocused_TakesTheLowerLimit(int limit, int unfocused, int expected) =>
        Assert.Equal(expected, DesktopFrameRate.Of(minimized: false, focused: false, limit, unfocused, displayRate: 144));

    [Theory]
    [InlineData(FrameRate.Unlimited)]
    [InlineData(FrameRate.Display)]
    [InlineData(240)]
    public void Minimized_UpdatesSlowly_WhateverTheLimit(int limit)
    {
        var rate = DesktopFrameRate.Of(minimized: true, focused: false, limit, 0, 144);
        Assert.Equal(DesktopFrameRate.Minimized, rate);
        Assert.True(new FixedTimestep().MaxStepsPerFrame / 60.0 > 1.0 / rate); // the simulation keeps real time
    }

    [Fact]
    public void ANotVisibleWindow_UpdatesWithoutDrawing()
    {
        var window = new HostedWindow(new GameWindowOptions(), null);
        window.Resize(100, 100, 100, 100); // minimized windows keep their size on X11
        var loop = new CountingLoop();
        var frames = new GameFrames(window, loop);
        Assert.True(frames.Run(0));
        Assert.False(frames.Run(0.11, visible: false));
        Assert.Equal((2, 6, 1), (loop.Updates, loop.FixedUpdates, loop.Renders));
    }

    [Fact]
    public void AnIdleApp_IsUpdatedButNotDrawn()
    {
        var window = new HostedWindow(new GameWindowOptions(), null);
        window.Resize(100, 100, 100, 100);
        var loop = new CountingLoop();
        var frames = new GameFrames(window, loop);
        frames.Run(0);
        Assert.False(frames.Rested);
        loop.Idle = true;
        Assert.True(frames.Run(0.1));
        Assert.True(frames.Rested);
        loop.Idle = false;
        frames.Run(0.2);
        Assert.False(frames.Rested);
        Assert.Equal((3, 2), (loop.Updates, loop.Renders));
    }

    [Fact]
    public void AHostedWindow_LeavesThePaceToItsHost()
    {
        IGameWindow window = new HostedWindow(new GameWindowOptions(), null);
        (window.FrameRateLimit, window.UnfocusedFrameRateLimit) = (30, 10);
        Assert.Equal((FrameRate.Unlimited, 0), (window.FrameRateLimit, window.UnfocusedFrameRateLimit));
    }

    private sealed class CountingLoop : IGameLoop
    {
        public int Updates { get; private set; }

        public int FixedUpdates { get; private set; }

        public int Renders { get; private set; }

        public bool Idle { get; set; }

        public void Load(IGameWindow window)
        {
        }

        public void FixedUpdate(float fixedDeltaTime) => FixedUpdates++;

        public void Update(FrameTime time) => Updates++;

        public void Render(FrameTime time, float interpolation) => Renders++;

        public void Resize(int width, int height)
        {
        }

        public void Unload()
        {
        }
    }
}

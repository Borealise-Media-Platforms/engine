// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Core.Timing;

namespace Borealise.Engine.Core.Tests;

public class FramePacerTests
{
    private double _now = 5;
    private double _slept;
    private double _oversleep;

    private FramePacer Pacer() => new(() => _now, seconds =>
    {
        _slept += seconds;
        _now += seconds + _oversleep;
    });

    [Fact]
    public void SleepsWhatTheFrameLeftOfItsPeriod()
    {
        var pacer = Pacer();
        pacer.Wait(50);
        Assert.Equal(0, _slept); // the first frame is due at once
        _now += 0.005;
        pacer.Wait(50);
        Assert.Equal(0.015, _slept, 9);
        Assert.Equal(5.02, _now, 9);
    }

    [Fact]
    public void WithoutALimit_NeverSleeps()
    {
        var pacer = Pacer();
        for (var i = 0; i < 100; i++)
        {
            pacer.Wait(0);
        }

        Assert.Equal(0, _slept);
    }

    [Fact]
    public void SleepsThatRunOver_KeepTheAverageRate()
    {
        _oversleep = 0.004;
        var pacer = Pacer();
        pacer.Wait(60);
        for (var i = 0; i < 600; i++)
        {
            _now += 0.002; // the frame's work
            pacer.Wait(60);
        }

        Assert.InRange(_now - 5, 10, 10.005);
    }

    [Fact]
    public void ASleepThatEndsEarly_GoesOn()
    {
        var sleeps = 0;
        var pacer = new FramePacer(() => _now, seconds =>
        {
            sleeps++;
            _now += Math.Max(seconds / 2, 0.001);
        });
        pacer.Wait(10);
        pacer.Wait(10);
        Assert.True(sleeps > 1);
        Assert.InRange(_now, 5.1, 5.102);
    }

    [Fact]
    public void AfterAHitch_NoBurstOfFrames()
    {
        var pacer = Pacer();
        pacer.Wait(50);
        _now += 1; // a load, a dragged window
        pacer.Wait(50);
        Assert.Equal(0, _slept);
        pacer.Wait(50);
        Assert.Equal(0.02, _slept, 9);
    }

    [Fact]
    public void FramesSlowerThanTheLimit_AreNotHeldBack()
    {
        var pacer = Pacer();
        for (var i = 0; i < 50; i++)
        {
            pacer.Wait(60);
            _now += 0.03;
        }

        Assert.Equal(0, _slept);
    }

    [Fact]
    public void AHigherLimit_CountsFromTheLastFrame()
    {
        var pacer = Pacer();
        pacer.Wait(10);
        _now += 0.03;
        pacer.Wait(50); // the window got its focus back: due already
        Assert.Equal(0, _slept);
    }
}

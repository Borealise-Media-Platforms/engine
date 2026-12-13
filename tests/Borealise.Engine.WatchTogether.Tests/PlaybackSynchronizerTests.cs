// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

namespace Borealise.Engine.WatchTogether.Tests;

public sealed class PlaybackSynchronizerTests
{
    private static readonly PlaybackSynchronizer Sync = new();

    [Theory]
    [InlineData(0)]
    [InlineData(150)]
    [InlineData(-150)]
    public void ASmallDrift_isLeftAlone(long drift)
    {
        Assert.Equal(DriftAction.None, Sync.Correct(10_000 + drift, 10_000).Action);
    }

    [Theory]
    [InlineData(151, 1.05f)]
    [InlineData(-400, 0.95f)]
    [InlineData(500, 1.05f)]
    [InlineData(1_500, 1.10f)]
    [InlineData(-2_000, 0.90f)]
    public void AModerateDrift_isClosedByPlayingFasterOrSlower(long drift, float rate)
    {
        var correction = Sync.Correct(10_000 + drift, 10_000);
        Assert.Equal(DriftAction.AdjustRate, correction.Action);
        Assert.Equal(rate, correction.Rate, precision: 3);
    }

    [Theory]
    [InlineData(2_001)]
    [InlineData(-9_000)]
    public void ASevereDrift_isASekToTheRoom(long drift)
    {
        var correction = Sync.Correct(10_000 + drift, 10_000);
        Assert.Equal(DriftAction.Seek, correction.Action);
        Assert.Equal(10_000 + drift, correction.SeekMs);
    }

    [Fact]
    public void TheThresholdsAndTheRateStep_areConfigurable_AndOrdered()
    {
        var tight = new PlaybackSynchronizer(ignoreMs: 50, adjustMs: 20, seekMs: 10, rateStep: 5f);
        Assert.Equal(50f, tight.IgnoreMs); // adjust and seek below ignore are raised to it
        Assert.Equal(50f, tight.AdjustMs);
        Assert.Equal(50f, tight.SeekMs);
        Assert.Equal(0.2f, tight.RateStep); // clamped to what a rate change may be
    }
}

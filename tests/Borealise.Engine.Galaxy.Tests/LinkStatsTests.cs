// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Galaxy.Tests;

/// <summary>Traffic rates and packet loss from the datagram counters.</summary>
public sealed class LinkStatsTests
{
    [Fact]
    public void Gaps_InTheCounters_AreLoss_AndALateDatagram_IsTakenBack()
    {
        var stats = new LinkStats();
        stats.Sample(0);
        foreach (ulong counter in (ulong[])[10, 11, 14, 12, 15]) // 13 never comes; 12 comes late
        {
            stats.Received(counter, 100);
        }

        stats.Sent(60);
        stats.Retransmitted();
        Assert.Null(stats.LossPercent); // not a whole second yet
        stats.Sample(1000);

        Assert.Equal((5, 1, 500), (stats.PacketsReceived, stats.PacketsLost, stats.BytesReceived));
        Assert.Equal(100.0 / 6, stats.LossPercent!.Value, 6); // one of six lost
        Assert.Equal((5, 500, 1, 60, 1), (stats.PacketsReceivedPerSecond, stats.BytesReceivedPerSecond, stats.PacketsSentPerSecond, stats.BytesSentPerSecond, stats.RetransmitsPerSecond));
    }

    [Fact]
    public void Loss_IsOverTheLastFiveSeconds()
    {
        var stats = new LinkStats();
        stats.Sample(0);
        stats.Received(0, 1);
        stats.Received(2, 1); // 1 lost
        stats.Sample(1000);
        Assert.Equal(100.0 / 3, stats.LossPercent!.Value, 6);

        ulong next = 3;
        for (var second = 2; second <= LinkStats.WindowSeconds + 1; second++)
        {
            stats.Received(next++, 1);
            stats.Sample(second * 1000);
        }

        Assert.Equal(0, stats.LossPercent); // the lossy second aged out
        Assert.Equal(1, stats.PacketsLost); // the total stays
    }
}

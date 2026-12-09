// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Galaxy;

/// <summary>
/// Traffic and packet loss of one connection (docs/architecture/networking.md, "Link statistics"). Every datagram
/// carries the sender's counter, which goes up by one each datagram, so a gap in the counters that arrive is datagrams
/// lost on the way here; one arriving late (reordered) is taken back off. Loss is what this side receives: the peer
/// counts the other direction. Rates are over the last whole second, loss over the last <see cref="WindowSeconds"/>.
/// Updated on the connection's thread; pure, so it is unit-tested.
/// </summary>
public sealed class LinkStats
{
    /// <summary>How many seconds the loss is measured over.</summary>
    public const int WindowSeconds = 5;

    private readonly (long Received, long Lost)[] _seconds = new (long, long)[WindowSeconds];
    private int _filled, _next;
    private bool _any;
    private ulong _highest;
    private long _secondStartMs = -1;
    private (long Sent, long Received, long BytesSent, long BytesReceived, long Lost, long Retransmits) _atSecond;

    public long PacketsSent { get; private set; }

    public long PacketsReceived { get; private set; }

    public long BytesSent { get; private set; }

    public long BytesReceived { get; private set; }

    /// <summary>Datagrams from the peer that never arrived, since the connection opened.</summary>
    public long PacketsLost { get; private set; }

    /// <summary>Reliable frames sent again because their acknowledgement did not come in time: the peer's loss, as seen from here.</summary>
    public long Retransmits { get; private set; }

    public double PacketsSentPerSecond { get; private set; }

    public double PacketsReceivedPerSecond { get; private set; }

    public double BytesSentPerSecond { get; private set; }

    public double BytesReceivedPerSecond { get; private set; }

    public double RetransmitsPerSecond { get; private set; }

    /// <summary>Percent of the peer's datagrams lost over the last <see cref="WindowSeconds"/>; null before a whole second passed.</summary>
    public double? LossPercent { get; private set; }

    /// <summary>A datagram went out.</summary>
    internal void Sent(int bytes)
    {
        PacketsSent++;
        BytesSent += bytes;
    }

    /// <summary>A datagram from the peer was authenticated (each counter once: the replay window drops repeats).</summary>
    internal void Received(ulong counter, int bytes)
    {
        PacketsReceived++;
        BytesReceived += bytes;
        if (!_any || counter > _highest)
        {
            PacketsLost += _any ? (long)(counter - _highest - 1) : 0;
            (_highest, _any) = (counter, true);
        }
        else if (PacketsLost > 0)
        {
            PacketsLost--; // it came late, not never
        }
    }

    internal void Retransmitted() => Retransmits++;

    /// <summary>Turns the counts into rates once a second has passed. Call every tick.</summary>
    internal void Sample(long nowMs)
    {
        if (_secondStartMs < 0)
        {
            (_secondStartMs, _atSecond) = (nowMs, Totals());
            return;
        }

        var elapsed = (nowMs - _secondStartMs) / 1000.0;
        if (elapsed < 1)
        {
            return;
        }

        var (now, then) = (Totals(), _atSecond);
        PacketsSentPerSecond = (now.Sent - then.Sent) / elapsed;
        PacketsReceivedPerSecond = (now.Received - then.Received) / elapsed;
        BytesSentPerSecond = (now.BytesSent - then.BytesSent) / elapsed;
        BytesReceivedPerSecond = (now.BytesReceived - then.BytesReceived) / elapsed;
        RetransmitsPerSecond = (now.Retransmits - then.Retransmits) / elapsed;
        _seconds[_next] = (now.Received - then.Received, now.Lost - then.Lost);
        (_next, _filled) = ((_next + 1) % WindowSeconds, Math.Min(_filled + 1, WindowSeconds));
        long received = 0, lost = 0;
        for (var i = 0; i < _filled; i++)
        {
            (received, lost) = (received + _seconds[i].Received, lost + _seconds[i].Lost);
        }

        lost = Math.Max(0, lost);
        LossPercent = received + lost > 0 ? lost * 100.0 / (received + lost) : 0;
        (_secondStartMs, _atSecond) = (nowMs, now);
    }

    private (long Sent, long Received, long BytesSent, long BytesReceived, long Lost, long Retransmits) Totals() => (PacketsSent, PacketsReceived, BytesSent, BytesReceived, PacketsLost, Retransmits);
}

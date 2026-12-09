// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Diagnostics;
using Borealise.Engine.Galaxy;

namespace Borealise.Engine;

/// <summary>
/// The <c>net.*</c> metrics: traffic and loss of every Galaxy client connected in this process (with a
/// <see cref="NetworkClient"/> or a game's own <see cref="GalaxyClient"/>). Rates add up; ping and loss are the worst
/// connection's. Without a connection the metrics are not set, so they read as n/a.
/// </summary>
internal sealed class NetworkMetrics : IMetricsProvider
{
    public string Name => "Network";

    public void Collect(MetricsSnapshot metrics)
    {
        var clients = GalaxyClient.ConnectedClients;
        if (clients.Count == 0)
        {
            return;
        }

        double packetsIn = 0, packetsOut = 0, bytesIn = 0, bytesOut = 0, resends = 0;
        double? ping = null, loss = null;
        foreach (var client in clients)
        {
            if (client.Link is not { } link)
            {
                continue;
            }

            (packetsIn, packetsOut) = (packetsIn + link.PacketsReceivedPerSecond, packetsOut + link.PacketsSentPerSecond);
            (bytesIn, bytesOut, resends) = (bytesIn + link.BytesReceivedPerSecond, bytesOut + link.BytesSentPerSecond, resends + link.RetransmitsPerSecond);
            ping = Math.Max(ping ?? 0, client.RoundTripMs ?? 0);
            loss = link.LossPercent is { } l ? Math.Max(loss ?? 0, l) : loss;
        }

        metrics.Set(Metrics.NetConnections, clients.Count);
        metrics.Set(Metrics.NetPacketsIn, packetsIn);
        metrics.Set(Metrics.NetPacketsOut, packetsOut);
        metrics.Set(Metrics.NetBytesIn, bytesIn);
        metrics.Set(Metrics.NetBytesOut, bytesOut);
        metrics.Set(Metrics.NetRetransmits, resends);
        SetIfKnown(metrics, Metrics.NetRoundTrip, ping);
        SetIfKnown(metrics, Metrics.NetLoss, loss);
    }

    private static void SetIfKnown(MetricsSnapshot metrics, string id, double? value)
    {
        if (value is { } v)
        {
            metrics.Set(id, v);
        }
    }
}

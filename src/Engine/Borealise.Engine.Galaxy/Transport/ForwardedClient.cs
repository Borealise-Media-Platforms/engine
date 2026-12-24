// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Net;
using System.Net.Sockets;

namespace Borealise.Engine.Galaxy.Transport;

/// <summary>Who a proxied connection is for. Only a proxy on this machine or network is believed; anyone can send the header.</summary>
internal static class ForwardedClient
{
    /// <summary>
    /// <paramref name="peer"/> itself when it is a public address; else the last public address in
    /// <paramref name="forwarded"/> (<c>X-Forwarded-For</c>): each proxy adds at the end who it heard from, so whatever
    /// the client wrote itself stands before it. Null when the proxy names nobody.
    /// </summary>
    public static IPAddress? Of(IPAddress peer, string forwarded)
    {
        if (!IsLocal(peer))
        {
            return peer;
        }

        foreach (var hop in forwarded.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            if (!IPAddress.TryParse(hop, out var address))
            {
                return null;
            }

            if (!IsLocal(address))
            {
                return address.AddressFamily == AddressFamily.InterNetwork ? address.MapToIPv6() : address;
            }
        }

        return null;
    }

    private static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.IsIPv6UniqueLocal || address.IsIPv6LinkLocal)
        {
            return true;
        }

        return address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() is var b
            && (b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168));
    }
}

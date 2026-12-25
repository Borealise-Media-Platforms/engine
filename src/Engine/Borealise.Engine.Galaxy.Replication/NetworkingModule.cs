// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>Registers the networking components so a host that opens any project (the editor, the Player, the headless
/// server, the build) knows them. The components drive themselves from their own <c>Update</c>; the module starts no
/// process-wide services. Its metrics (<see cref="NetworkMetrics"/>) show every connected Galaxy client.</summary>
public sealed class NetworkingModule : IEngineModule, IDiagnosticsIntegration
{
    public string Id => "networking";

    public void Register(ComponentRegistry components)
    {
        ArgumentNullException.ThrowIfNull(components);
        components.Register<NetworkObject>();
        components.Register<NetworkTransform>();
        components.Register<NetworkClient>();
        components.Register<NetworkServer>();
        components.Register<SharedObject>();
        components.Register<RoomPlayers>();
    }

    public IEnumerable<Diagnostics.IMetricsProvider> CreateMetricsProviders(Func<Scene?> scene) => [new NetworkMetrics()];
}

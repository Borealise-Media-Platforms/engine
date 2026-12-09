// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>Registers <see cref="DiscordPresence"/>. The component runs its own connection; the module starts no services.</summary>
public sealed class DiscordModule : IEngineModule
{
    public string Id => "discord";

    public void Register(ComponentRegistry components)
    {
        ArgumentNullException.ThrowIfNull(components);
        components.Register<DiscordPresence>();
    }
}

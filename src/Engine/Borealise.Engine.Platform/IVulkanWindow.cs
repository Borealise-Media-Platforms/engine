// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Silk.NET.Core.Contexts;

namespace Borealise.Engine.Platform;

/// <summary>A desktop window a Vulkan device can present to: its own (<see cref="GameWindow"/>) or a host's (<see cref="HostedWindow"/>).</summary>
public interface IVulkanWindow : IGameWindow
{
    /// <summary>Creates the window's Vulkan surface and names the instance extensions it needs; null without a Vulkan loader.</summary>
    IVkSurface? VulkanSurface { get; }
}

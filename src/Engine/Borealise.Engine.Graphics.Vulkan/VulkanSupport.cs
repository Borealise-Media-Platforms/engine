// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-12.

using Borealise.Engine.Graphics.Vulkan.Device;
using Borealise.Engine.Graphics.Vulkan.Instance;
using Microsoft.Extensions.Logging;
using Silk.NET.Vulkan;

namespace Borealise.Engine.Graphics.Vulkan;

/// <summary>Whether this machine can render with Vulkan, asked before a window is opened for it.</summary>
public static class VulkanSupport
{
    /// <summary>
    /// The GPU Vulkan would render on: a real one (discrete, integrated or virtual) meeting the engine's requirements,
    /// or null when there is none, no Vulkan loader, or only a CPU implementation (lavapipe, SwiftShader), which would
    /// draw every frame on the processor. Present support is not checked: there is no window yet.
    /// </summary>
    public static string? HardwareGpu(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        try
        {
            var vk = Vk.GetApi();
            using var instance = new VulkanInstance(vk, "Borealise.Engine probe", [], validation: false, validationRequested: false, logger);
            var devices = VulkanContext.EnumeratePhysicalDevices(vk, instance.Handle);
            var candidates = devices.Select((device, i) => VulkanContext.Inspect(vk, device, i, default, null)).ToList();
            return PhysicalDeviceSelector.Select(candidates, null) is { Type: not PhysicalDeviceType.Cpu } chosen ? chosen.Name : null;
        }
        catch (Exception ex) when (ex is GraphicsInitializationException or DllNotFoundException or FileNotFoundException or EntryPointNotFoundException
            or InvalidOperationException or Silk.NET.Core.Loader.SymbolLoadingException)
        {
            return null; // no loader, a Vulkan 1.0 loader (no vkEnumerateInstanceVersion), no 1.3 instance, or a driver that fails to start
        }
    }
}

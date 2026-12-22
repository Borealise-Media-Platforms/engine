// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Graphics.Vulkan.Device;
using Borealise.Engine.Graphics.Vulkan.Instance;
using Borealise.Engine.Graphics.Vulkan.Resources;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using VkSemaphore = Silk.NET.Vulkan.Semaphore;

namespace Borealise.Engine.Graphics.Vulkan.Swapchain;

/// <summary>
/// The window's swapchain. Format: B8G8R8A8 or R8G8B8A8 UNORM in sRGB-nonlinear color space (values are written as is,
/// like GL's default framebuffer). Present mode: FIFO (always supported); without VSync IMMEDIATE when the surface offers
/// it, on Linux else MAILBOX: Wayland compositors without tearing offer no IMMEDIATE, and FIFO there blocks the game for as
/// long as its window is hidden. Not MAILBOX elsewhere: it renders frames only to throw them away. Each image has its own
/// render-finished semaphore.
/// </summary>
internal sealed unsafe partial class VulkanSwapchain : IDisposable
{
    private readonly VulkanContext _context;
    private readonly ILogger _logger;

    private VulkanSwapchain(VulkanContext context, ILogger logger)
    {
        _context = context;
        _logger = logger;
    }

    public SwapchainKHR Handle { get; private set; }

    public Format Format { get; private set; }

    public Extent2D Extent { get; private set; }

    public PresentModeKHR PresentMode { get; private set; }

    public VulkanImage[] Images { get; private set; } = [];

    public VkSemaphore[] RenderFinished { get; private set; } = [];

    /// <summary>The compositor rotates the images to the display (Android): a suboptimal present means nothing then.</summary>
    public bool RotatedByCompositor { get; private set; }

    /// <summary>The images can be copied from (screenshots, ReadPixels of the back buffer).</summary>
    public bool SupportsReadback { get; private set; }

    /// <returns>Null when the surface currently has a zero extent (minimized).</returns>
    public static VulkanSwapchain? Create(VulkanContext context, SurfaceKHR surface, int width, int height, bool vsync, VulkanSwapchain? old, ILogger logger)
    {
        var khr = context.KhrSurface!;
        SurfaceCapabilitiesKHR caps;
        VulkanInstance.Check(khr.GetPhysicalDeviceSurfaceCapabilities(context.PhysicalDevice, surface, &caps), "vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
        var extent = caps.CurrentExtent.Width != uint.MaxValue
            ? caps.CurrentExtent
            : new Extent2D(
                Math.Clamp((uint)Math.Max(width, 1), caps.MinImageExtent.Width, caps.MaxImageExtent.Width),
                Math.Clamp((uint)Math.Max(height, 1), caps.MinImageExtent.Height, caps.MaxImageExtent.Height));
        if (extent.Width == 0 || extent.Height == 0)
        {
            return null;
        }

        var format = ChooseFormat(Formats(khr, context.PhysicalDevice, surface));
        var mode = ChoosePresentMode(PresentModes(khr, context.PhysicalDevice, surface), vsync, OperatingSystem.IsLinux());
        var imageCount = caps.MinImageCount + 1;
        if (caps.MaxImageCount > 0)
        {
            imageCount = Math.Min(imageCount, caps.MaxImageCount);
        }

        var usage = ImageUsageFlags.ColorAttachmentBit;
        var readback = (caps.SupportedUsageFlags & ImageUsageFlags.TransferSrcBit) != 0;
        if (readback)
        {
            usage |= ImageUsageFlags.TransferSrcBit;
        }

        // Android reports the display's rotation as the current transform. Drawing pre-rotated would mean rotating every
        // projection, so the compositor rotates the image instead (identity); Android then calls each present suboptimal.
        var transform = (caps.SupportedTransforms & SurfaceTransformFlagsKHR.IdentityBitKhr) != 0 ? SurfaceTransformFlagsKHR.IdentityBitKhr : caps.CurrentTransform;
        var families = stackalloc uint[] { context.GraphicsFamily, context.PresentFamily };
        var info = new SwapchainCreateInfoKHR
        {
            SType = StructureType.SwapchainCreateInfoKhr,
            Surface = surface,
            MinImageCount = imageCount,
            ImageFormat = format.Format,
            ImageColorSpace = format.ColorSpace,
            ImageExtent = extent,
            ImageArrayLayers = 1,
            ImageUsage = usage,
            ImageSharingMode = context.GraphicsFamily == context.PresentFamily ? SharingMode.Exclusive : SharingMode.Concurrent,
            QueueFamilyIndexCount = context.GraphicsFamily == context.PresentFamily ? 0u : 2u,
            PQueueFamilyIndices = families,
            PreTransform = transform,
            CompositeAlpha = (caps.SupportedCompositeAlpha & CompositeAlphaFlagsKHR.OpaqueBitKhr) != 0 ? CompositeAlphaFlagsKHR.OpaqueBitKhr : CompositeAlphaFlagsKHR.InheritBitKhr,
            PresentMode = mode,
            Clipped = true,
            OldSwapchain = old?.Handle ?? default,
        };

        var swapchain = new VulkanSwapchain(context, logger) { Format = format.Format, Extent = extent, PresentMode = mode, SupportsReadback = readback, RotatedByCompositor = transform != caps.CurrentTransform };
        SwapchainKHR handle;
        VulkanInstance.Check(context.Swapchain!.CreateSwapchain(context.Device, &info, null, &handle), "vkCreateSwapchainKHR");
        swapchain.Handle = handle;
        try
        {
            swapchain.CreateImages();
        }
        catch
        {
            swapchain.Dispose();
            throw;
        }

        swapchain.LogCreated(extent.Width, extent.Height, format.Format, mode, swapchain.Images.Length);
        return swapchain;
    }

    public void Dispose()
    {
        var vk = _context.Vk;
        foreach (var semaphore in RenderFinished)
        {
            vk.DestroySemaphore(_context.Device, semaphore, null);
        }

        foreach (var image in Images)
        {
            vk.DestroyImageView(_context.Device, image.View, null);
        }

        if (Handle.Handle != 0)
        {
            _context.Swapchain!.DestroySwapchain(_context.Device, Handle, null);
        }

        Images = [];
        RenderFinished = [];
    }

    internal static SurfaceFormatKHR ChooseFormat(IReadOnlyList<SurfaceFormatKHR> formats)
    {
        foreach (var preferred in (ReadOnlySpan<Format>)[Format.B8G8R8A8Unorm, Format.R8G8B8A8Unorm])
        {
            foreach (var format in formats)
            {
                if (format.Format == preferred && format.ColorSpace == ColorSpaceKHR.SpaceSrgbNonlinearKhr)
                {
                    return format;
                }
            }
        }

        return formats.Count > 0 ? formats[0] : throw new GraphicsInitializationException("The window surface reports no formats.");
    }

    /// <param name="mailbox">Without VSync and IMMEDIATE, take MAILBOX, which never blocks, rather than FIFO.</param>
    internal static PresentModeKHR ChoosePresentMode(IReadOnlyList<PresentModeKHR> modes, bool vsync, bool mailbox = false)
    {
        if (!vsync && modes.Contains(PresentModeKHR.ImmediateKhr))
        {
            return PresentModeKHR.ImmediateKhr;
        }

        if (!vsync && mailbox && modes.Contains(PresentModeKHR.MailboxKhr))
        {
            return PresentModeKHR.MailboxKhr;
        }

        return PresentModeKHR.FifoKhr; // the only mode every implementation must support
    }

    private void CreateImages()
    {
        var vk = _context.Vk;
        uint count = 0;
        _context.Swapchain!.GetSwapchainImages(_context.Device, Handle, &count, null);
        var images = new Silk.NET.Vulkan.Image[count];
        fixed (Silk.NET.Vulkan.Image* p = images)
        {
            _context.Swapchain.GetSwapchainImages(_context.Device, Handle, &count, p);
        }

        Images = new VulkanImage[count];
        RenderFinished = new VkSemaphore[count];
        for (var i = 0; i < count; i++)
        {
            Images[i] = new VulkanImage
            {
                Handle = images[i],
                View = VulkanImage.CreateView(vk, _context.Device, images[i], Format, 1),
                Format = Format,
                Width = (int)Extent.Width,
                Height = (int)Extent.Height,
                IsSwapchainImage = true,
            };
            _context.SetName(ObjectType.Image, images[i].Handle, $"Swapchain[{i}]");
            var semaphoreInfo = new SemaphoreCreateInfo { SType = StructureType.SemaphoreCreateInfo };
            VkSemaphore semaphore;
            VulkanInstance.Check(vk.CreateSemaphore(_context.Device, &semaphoreInfo, null, &semaphore), "vkCreateSemaphore");
            RenderFinished[i] = semaphore;
        }
    }

    private static SurfaceFormatKHR[] Formats(KhrSurface khr, PhysicalDevice device, SurfaceKHR surface)
    {
        uint count = 0;
        khr.GetPhysicalDeviceSurfaceFormats(device, surface, &count, null);
        var formats = new SurfaceFormatKHR[count];
        fixed (SurfaceFormatKHR* p = formats)
        {
            khr.GetPhysicalDeviceSurfaceFormats(device, surface, &count, p);
        }

        return formats;
    }

    private static PresentModeKHR[] PresentModes(KhrSurface khr, PhysicalDevice device, SurfaceKHR surface)
    {
        uint count = 0;
        khr.GetPhysicalDeviceSurfacePresentModes(device, surface, &count, null);
        var modes = new PresentModeKHR[count];
        fixed (PresentModeKHR* p = modes)
        {
            khr.GetPhysicalDeviceSurfacePresentModes(device, surface, &count, p);
        }

        return modes;
    }

    [LoggerMessage(EventId = 1105, Level = LogLevel.Information, Message = "Swapchain {Width}x{Height} {Format}, {Mode}, {Count} images")]
    private partial void LogCreated(uint width, uint height, Format format, PresentModeKHR mode, int count);
}

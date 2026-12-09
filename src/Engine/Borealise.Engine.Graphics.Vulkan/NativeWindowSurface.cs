// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Runtime.InteropServices;
using Silk.NET.Core.Contexts;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace Borealise.Engine.Graphics.Vulkan;

/// <summary>
/// A Vulkan surface on a window someone else made: a UI toolkit's native child window (the editor's view inside its
/// Avalonia shell), or an Android <c>ANativeWindow</c>. On Windows the handle is an HWND; on Linux an X11 window id,
/// reached through a display connection of its own (window ids are the X server's, so any connection can present to
/// it). Android replaces its window whenever the app comes back to the screen: the host sets <see cref="Window"/> to the
/// new one after <see cref="VulkanGraphicsDevice.ReleaseSurface"/>, and the next frame makes a surface on it.
/// </summary>
public sealed unsafe partial class NativeWindowSurface : IVkSurface, IDisposable
{
    private readonly nint _display;
    private readonly byte** _extensions;

    public NativeWindowSurface(nint window)
    {
        if (window == 0)
        {
            throw new ArgumentException("No native window.", nameof(window));
        }

        Window = window;
        if (OperatingSystem.IsLinux())
        {
            _display = XOpenDisplay(0);
            if (_display == 0)
            {
                throw new GraphicsInitializationException("The X server could not be reached (DISPLAY is not set?).");
            }
        }
        else if (!OperatingSystem.IsWindows() && !OperatingSystem.IsAndroid())
        {
            throw new PlatformNotSupportedException("A native window surface needs Windows, Linux (X11) or Android.");
        }

        var platform = OperatingSystem.IsWindows() ? KhrWin32Surface.ExtensionName
            : OperatingSystem.IsAndroid() ? KhrAndroidSurface.ExtensionName
            : KhrXlibSurface.ExtensionName;
        _extensions = (byte**)SilkMarshal.StringArrayToPtr([KhrSurface.ExtensionName, platform]);
    }

    /// <summary>The native window surfaces are made on (an HWND, an X11 window id or an <c>ANativeWindow*</c>).</summary>
    public nint Window { get; set; }

    public byte** GetRequiredExtensions(out uint count)
    {
        count = 2;
        return _extensions;
    }

    public VkNonDispatchableHandle Create<T>(VkHandle instance, T* allocator) where T : unmanaged
    {
        var vk = Vk.GetApi();
        var handle = new Silk.NET.Vulkan.Instance(instance.Handle);
        SurfaceKHR surface;
        Result result;
        if (OperatingSystem.IsWindows())
        {
            if (!vk.TryGetInstanceExtension(handle, out KhrWin32Surface win32))
            {
                throw new GraphicsInitializationException("VK_KHR_win32_surface could not be loaded.");
            }

            var info = new Win32SurfaceCreateInfoKHR(hinstance: GetModuleHandleW(0), hwnd: Window);
            result = win32.CreateWin32Surface(handle, &info, (AllocationCallbacks*)allocator, &surface);
        }
        else if (OperatingSystem.IsAndroid())
        {
            if (!vk.TryGetInstanceExtension(handle, out KhrAndroidSurface android))
            {
                throw new GraphicsInitializationException("VK_KHR_android_surface could not be loaded.");
            }

            var info = new AndroidSurfaceCreateInfoKHR(window: (nint*)Window);
            result = android.CreateAndroidSurface(handle, &info, (AllocationCallbacks*)allocator, &surface);
        }
        else
        {
            if (!vk.TryGetInstanceExtension(handle, out KhrXlibSurface xlib))
            {
                throw new GraphicsInitializationException("VK_KHR_xlib_surface could not be loaded.");
            }

            var info = new XlibSurfaceCreateInfoKHR(dpy: (nint*)_display, window: Window);
            result = xlib.CreateXlibSurface(handle, &info, (AllocationCallbacks*)allocator, &surface);
        }

        return result == Result.Success
            ? new VkNonDispatchableHandle(surface.Handle)
            : throw new GraphicsInitializationException($"The window's Vulkan surface could not be created ({result}).");
    }

    public void Dispose()
    {
        SilkMarshal.Free((nint)_extensions);
        if (_display != 0)
        {
            _ = XCloseDisplay(_display); // the connection is gone either way
        }
    }

    [LibraryImport("kernel32")]
    private static partial nint GetModuleHandleW(nint moduleName);

    [LibraryImport("libX11.so.6")]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport("libX11.so.6")]
    private static partial int XCloseDisplay(nint display);
}

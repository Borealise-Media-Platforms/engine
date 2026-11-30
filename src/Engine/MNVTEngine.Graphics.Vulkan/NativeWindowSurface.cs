// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-30.

using System.Runtime.InteropServices;
using Silk.NET.Core.Contexts;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;

namespace MNVTEngine.Graphics.Vulkan;

/// <summary>
/// A Vulkan surface on a window someone else made: a UI toolkit's native child window (the editor's view inside its
/// Avalonia shell). On Windows the handle is an HWND; on Linux an X11 window id, reached through a display connection
/// of its own (window ids are the X server's, so any connection can present to it).
/// </summary>
public sealed unsafe partial class NativeWindowSurface : IVkSurface, IDisposable
{
    private readonly nint _window;
    private readonly nint _display;
    private readonly byte** _extensions;

    public NativeWindowSurface(nint window)
    {
        if (window == 0)
        {
            throw new ArgumentException("No native window.", nameof(window));
        }

        _window = window;
        if (OperatingSystem.IsLinux())
        {
            _display = XOpenDisplay(0);
            if (_display == 0)
            {
                throw new GraphicsInitializationException("The X server could not be reached (DISPLAY is not set?).");
            }
        }
        else if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("A native window surface needs Windows or Linux (X11).");
        }

        _extensions = (byte**)SilkMarshal.StringArrayToPtr([KhrSurface.ExtensionName, OperatingSystem.IsWindows() ? KhrWin32Surface.ExtensionName : KhrXlibSurface.ExtensionName]);
    }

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

            var info = new Win32SurfaceCreateInfoKHR(hinstance: GetModuleHandleW(0), hwnd: _window);
            result = win32.CreateWin32Surface(handle, &info, (AllocationCallbacks*)allocator, &surface);
        }
        else
        {
            if (!vk.TryGetInstanceExtension(handle, out KhrXlibSurface xlib))
            {
                throw new GraphicsInitializationException("VK_KHR_xlib_surface could not be loaded.");
            }

            var info = new XlibSurfaceCreateInfoKHR(dpy: (nint*)_display, window: _window);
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

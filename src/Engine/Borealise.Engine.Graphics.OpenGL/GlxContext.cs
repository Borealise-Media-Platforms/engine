// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>OpenGL on an X11 window through GLX, on a connection to the X server of its own.</summary>
internal sealed unsafe partial class GlxContext : NativeWindowContext
{
    private const string X11 = "libX11.so.6", Gl = "libGL.so.1";
    private const int DoubleBuffer = 5, SampleCount = 100001, VisualId = 0x800B, RgbaType = 0x8014;
    private static bool s_failed;
    private readonly nint _display, _window, _context;
    private bool _disposed;

    public GlxContext(nint window)
    {
        _window = window;
        _display = XOpenDisplay(0);
        if (_display == 0)
        {
            throw new GraphicsInitializationException("The X server could not be reached (DISPLAY is not set?).");
        }

        // Xlib ends the process on an error nobody handles, and a driver without 3.3 answers with one.
        var before = XSetErrorHandler(&OnError);
        try
        {
            s_failed = false;
            _context = CreateContext();
            _ = XSync(_display, 0);
            if (_context == 0 || s_failed || glXMakeCurrent(_display, _window, _context) == 0)
            {
                throw new GraphicsInitializationException("The graphics driver has no OpenGL 3.3 for this window.");
            }

            _ = XSync(_display, 0);
            if (s_failed)
            {
                throw new GraphicsInitializationException("OpenGL cannot draw on this window.");
            }
        }
        catch
        {
            Release();
            throw;
        }
        finally
        {
            _ = XSetErrorHandler(before);
        }

        // The display's rate, as Vulkan's FIFO.
        if (GetProcAddress("glXSwapIntervalEXT") is not 0 and var ext && Extensions().Contains("GLX_EXT_swap_control", StringComparison.Ordinal))
        {
            ((delegate* unmanaged<nint, nint, int, void>)ext)(_display, _window, 1);
        }
        else if (GetProcAddress("glXSwapIntervalMESA") is not 0 and var mesa && Extensions().Contains("GLX_MESA_swap_control", StringComparison.Ordinal))
        {
            _ = ((delegate* unmanaged<uint, int>)mesa)(1);
        }
    }

    public override void MakeCurrent()
    {
        if (glXGetCurrentContext() != _context)
        {
            _ = glXMakeCurrent(_display, _window, _context);
        }
    }

    public override void SwapBuffers() => glXSwapBuffers(_display, _window);

    public override nint GetProcAddress(string name) => glXGetProcAddressARB(name);

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            Release();
        }
    }

    private void Release()
    {
        if (_context != 0)
        {
            if (glXGetCurrentContext() == _context)
            {
                _ = glXMakeCurrent(_display, 0, 0);
            }

            glXDestroyContext(_display, _context);
        }

        _ = XCloseDisplay(_display);
    }

    /// <summary>The window has its visual already, so the configuration must be one of that visual.</summary>
    private nint CreateContext()
    {
        var attributes = stackalloc byte[256]; // XWindowAttributes: six ints, then the visual
        if (XGetWindowAttributes(_display, _window, attributes) == 0)
        {
            throw new GraphicsInitializationException("The window is gone.");
        }

        var visual = (int)XVisualIDFromVisual(*(nint*)(attributes + 24));
        var configs = glXGetFBConfigs(_display, XDefaultScreen(_display), out var count);
        if (configs == null)
        {
            return 0;
        }

        nint chosen = 0;
        for (var i = 0; i < count && chosen == 0; i++)
        {
            int Of(int attribute) => glXGetFBConfigAttrib(_display, configs[i], attribute, out var value) == 0 ? value : 0;
            if (Of(VisualId) == visual && Of(DoubleBuffer) == 1 && Of(SampleCount) == 0)
            {
                chosen = configs[i];
            }
        }

        _ = XFree(configs);
        var create = (delegate* unmanaged<nint, nint, nint, int, int*, nint>)GetProcAddress("glXCreateContextAttribsARB");
        if (chosen == 0 || create == null || !Extensions().Contains("GLX_ARB_create_context_profile", StringComparison.Ordinal))
        {
            return 0;
        }

        var wanted = stackalloc int[] { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0x2094, 2, 0x8011, RgbaType, 0 }; // 3.3, core, forward compatible
        return create(_display, chosen, 0, 1, wanted);
    }

    private string Extensions() => Marshal.PtrToStringUTF8(glXQueryExtensionsString(_display, XDefaultScreen(_display))) ?? "";

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int OnError(nint display, nint error)
    {
        s_failed = true;
        return 0;
    }

    [LibraryImport(X11)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(X11)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(X11)]
    private static partial int XDefaultScreen(nint display);

    [LibraryImport(X11)]
    private static partial int XSync(nint display, int discard);

    [LibraryImport(X11)]
    private static partial int XFree(void* data);

    [LibraryImport(X11)]
    private static partial int XGetWindowAttributes(nint display, nint window, byte* attributes);

    [LibraryImport(X11)]
    private static partial nuint XVisualIDFromVisual(nint visual);

    [LibraryImport(X11)]
    private static partial delegate* unmanaged[Cdecl]<nint, nint, int> XSetErrorHandler(delegate* unmanaged[Cdecl]<nint, nint, int> handler);

    [LibraryImport(Gl)]
    private static partial nint* glXGetFBConfigs(nint display, int screen, out int count);

    [LibraryImport(Gl)]
    private static partial int glXGetFBConfigAttrib(nint display, nint config, int attribute, out int value);

    [LibraryImport(Gl)]
    private static partial nint glXQueryExtensionsString(nint display, int screen);

    [LibraryImport(Gl)]
    private static partial int glXMakeCurrent(nint display, nint drawable, nint context);

    [LibraryImport(Gl)]
    private static partial nint glXGetCurrentContext();

    [LibraryImport(Gl)]
    private static partial void glXDestroyContext(nint display, nint context);

    [LibraryImport(Gl)]
    private static partial void glXSwapBuffers(nint display, nint drawable);

    [LibraryImport(Gl, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint glXGetProcAddressARB(string name);
}

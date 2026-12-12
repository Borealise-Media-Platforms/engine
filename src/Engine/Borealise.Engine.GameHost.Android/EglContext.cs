// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-12.

using System.Runtime.InteropServices;
using Borealise.Engine.Graphics;

namespace Borealise.Engine.GameHost;

/// <summary>
/// An OpenGL ES 3.0 context on the app's window, for phones without Vulkan 1.3 (most of Android 8 to 10). Android takes
/// the window away when the app leaves the screen: the context then stays current on a 1x1 offscreen surface, so the
/// textures and buffers made meanwhile survive, and draws on the next window (<see cref="SetWindow"/>).
/// Lives on the game thread, where it is current.
/// </summary>
internal sealed partial class EglContext : IDisposable
{
    private const int None = 0x3038, RedSize = 0x3024, GreenSize = 0x3023, BlueSize = 0x3022, AlphaSize = 0x3021, DepthSize = 0x3025;
    private const int RenderableType = 0x3040, Es3Bit = 0x40, SurfaceType = 0x3033, WindowBit = 0x4, PbufferBit = 0x1;
    private const int ClientVersion = 0x3098, Width = 0x3057, Height = 0x3056;
    private readonly nint _display, _config, _context, _offscreen, _gles;
    private nint _surface;

    public EglContext(nint window)
    {
        _display = eglGetDisplay(0);
        if (_display == 0 || eglInitialize(_display, out _, out _) == 0)
        {
            throw new GraphicsInitializationException("EGL could not start.");
        }

        int[] attributes = [RenderableType, Es3Bit, SurfaceType, WindowBit | PbufferBit, RedSize, 8, GreenSize, 8, BlueSize, 8, AlphaSize, 8, DepthSize, 16, None];
        if (eglChooseConfig(_display, attributes, out _config, 1, out var found) == 0 || found == 0)
        {
            throw new GraphicsInitializationException("The phone has no OpenGL ES 3.0 configuration with 8-bit colour.");
        }

        _context = eglCreateContext(_display, _config, 0, [ClientVersion, 3, None]);
        _offscreen = eglCreatePbufferSurface(_display, _config, [Width, 1, Height, 1, None]);
        if (_context == 0 || _offscreen == 0)
        {
            throw new GraphicsInitializationException($"No OpenGL ES 3.0 context (EGL error 0x{eglGetError():X}).");
        }

        _gles = NativeLibrary.Load("libGLESv3.so");
        SetWindow(window);
    }

    /// <summary>Draws on <paramref name="window"/> (an ANativeWindow*) from now on.</summary>
    public void SetWindow(nint window)
    {
        ReleaseWindow();
        _surface = eglCreateWindowSurface(_display, _config, window, 0);
        if (_surface == 0 || eglMakeCurrent(_display, _surface, _surface, _context) == 0)
        {
            throw new GraphicsInitializationException($"OpenGL ES could not draw on the window (EGL error 0x{eglGetError():X}).");
        }

        _ = eglSwapInterval(_display, 1); // the display's rate, as Vulkan's FIFO
    }

    /// <summary>Lets go of the window; the context stays current offscreen.</summary>
    public void ReleaseWindow()
    {
        _ = eglMakeCurrent(_display, _offscreen, _offscreen, _context);
        if (_surface != 0)
        {
            _ = eglDestroySurface(_display, _surface);
            _surface = 0;
        }
    }

    // shortcut: a lost context (EGL_CONTEXT_LOST, rare since Android 3) is not recreated; the game would need a restart.
    public void SwapBuffers()
    {
        if (_surface != 0)
        {
            _ = eglSwapBuffers(_display, _surface);
        }
    }

    /// <summary>The GL ES library's exports first: eglGetProcAddress may not return core functions on older drivers.</summary>
    public nint GetProcAddress(string name) => NativeLibrary.TryGetExport(_gles, name, out var address) ? address : eglGetProcAddress(name);

    public void Dispose()
    {
        _ = eglMakeCurrent(_display, 0, 0, 0);
        if (_surface != 0)
        {
            _ = eglDestroySurface(_display, _surface);
        }

        _ = eglDestroySurface(_display, _offscreen);
        _ = eglDestroyContext(_display, _context);
        _ = eglTerminate(_display);
        NativeLibrary.Free(_gles);
    }

    [LibraryImport("EGL")]
    private static partial nint eglGetDisplay(nint displayId);

    [LibraryImport("EGL")]
    private static partial int eglInitialize(nint display, out int major, out int minor);

    [LibraryImport("EGL")]
    private static partial int eglChooseConfig(nint display, int[] attributes, out nint config, int size, out int count);

    [LibraryImport("EGL")]
    private static partial nint eglCreateContext(nint display, nint config, nint share, int[] attributes);

    [LibraryImport("EGL")]
    private static partial nint eglCreatePbufferSurface(nint display, nint config, int[] attributes);

    [LibraryImport("EGL")]
    private static partial nint eglCreateWindowSurface(nint display, nint config, nint window, nint attributes);

    [LibraryImport("EGL")]
    private static partial int eglMakeCurrent(nint display, nint draw, nint read, nint context);

    [LibraryImport("EGL")]
    private static partial int eglSwapInterval(nint display, int interval);

    [LibraryImport("EGL")]
    private static partial int eglSwapBuffers(nint display, nint surface);

    [LibraryImport("EGL")]
    private static partial int eglDestroySurface(nint display, nint surface);

    [LibraryImport("EGL")]
    private static partial int eglDestroyContext(nint display, nint context);

    [LibraryImport("EGL")]
    private static partial int eglTerminate(nint display);

    [LibraryImport("EGL")]
    private static partial int eglGetError();

    [LibraryImport("EGL", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint eglGetProcAddress(string name);
}

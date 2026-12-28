// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Runtime.InteropServices;

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>OpenGL on an HWND through WGL.</summary>
internal sealed unsafe partial class WglContext : NativeWindowContext
{
    private readonly nint _window, _dc, _context, _library;
    private bool _disposed;

    public WglContext(nint window)
    {
        _window = window;
        _dc = GetDC(window);
        _library = NativeLibrary.Load("opengl32.dll");
        try
        {
            // PIXELFORMATDESCRIPTOR: a window with two buffers, 32 bits of colour, 24 of depth, 8 of stencil.
            var format = stackalloc byte[40];
            new Span<byte>(format, 40).Clear();
            *(short*)format = 40;
            *(short*)(format + 2) = 1;
            *(int*)(format + 4) = 0x4 | 0x20 | 0x1;
            (format[9], format[23], format[24]) = (32, 24, 8);
            var chosen = ChoosePixelFormat(_dc, format);
            if (chosen == 0 || SetPixelFormat(_dc, chosen, format) == 0)
            {
                throw new GraphicsInitializationException("OpenGL cannot draw on this window.");
            }

            // Only a context can say where the function is that makes one of a version.
            var first = wglCreateContext(_dc);
            if (first == 0 || wglMakeCurrent(_dc, first) == 0)
            {
                throw new GraphicsInitializationException("The graphics driver has no OpenGL.");
            }

            var create = (delegate* unmanaged<nint, nint, int*, nint>)GetProcAddress("wglCreateContextAttribsARB");
            var wanted = stackalloc int[] { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0x2094, 2, 0 }; // 3.3, core, forward compatible
            _context = create == null ? 0 : create(_dc, 0, wanted);
            _ = wglMakeCurrent(_dc, _context);
            _ = wglDeleteContext(first);
            if (_context == 0)
            {
                throw new GraphicsInitializationException("The graphics driver has no OpenGL 3.3.");
            }
        }
        catch
        {
            Release();
            throw;
        }

        if (GetProcAddress("wglSwapIntervalEXT") is not 0 and var interval)
        {
            _ = ((delegate* unmanaged<int, int>)interval)(1); // the display's rate, as Vulkan's FIFO
        }
    }

    public override void MakeCurrent()
    {
        if (wglGetCurrentContext() != _context)
        {
            _ = wglMakeCurrent(_dc, _context);
        }
    }

    public override void SwapBuffers() => _ = SwapBuffersOf(_dc);

    /// <summary>What OpenGL 1.1 had comes from the library itself; for that the driver answers with 0, 1, 2, 3 or -1.</summary>
    public override nint GetProcAddress(string name) =>
        wglGetProcAddress(name) is var address && address is < -1 or > 3 ? address : NativeLibrary.TryGetExport(_library, name, out var export) ? export : 0;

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
            if (wglGetCurrentContext() == _context)
            {
                _ = wglMakeCurrent(0, 0);
            }

            _ = wglDeleteContext(_context);
        }

        _ = ReleaseDC(_window, _dc);
        NativeLibrary.Free(_library);
    }

    [LibraryImport("user32")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("gdi32")]
    private static partial int ChoosePixelFormat(nint dc, byte* format);

    [LibraryImport("gdi32")]
    private static partial int SetPixelFormat(nint dc, int number, byte* format);

    [LibraryImport("gdi32", EntryPoint = "SwapBuffers")]
    private static partial int SwapBuffersOf(nint dc);

    [LibraryImport("opengl32")]
    private static partial nint wglCreateContext(nint dc);

    [LibraryImport("opengl32")]
    private static partial int wglDeleteContext(nint context);

    [LibraryImport("opengl32")]
    private static partial int wglMakeCurrent(nint dc, nint context);

    [LibraryImport("opengl32")]
    private static partial nint wglGetCurrentContext();

    [LibraryImport("opengl32", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint wglGetProcAddress(string name);
}

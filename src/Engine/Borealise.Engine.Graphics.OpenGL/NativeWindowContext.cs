// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>
/// An OpenGL 3.3 core context on a window somebody else made (the editor's view is a child of its shell's window), current on
/// the thread that creates it. A game's own window brings its context along instead.
/// </summary>
public abstract class NativeWindowContext : IDisposable
{
    /// <param name="window">An HWND, or an X11 window id.</param>
    /// <exception cref="GraphicsInitializationException">The driver has no OpenGL 3.3, or it cannot draw on that window.</exception>
    public static NativeWindowContext Create(nint window)
    {
        try
        {
            return OperatingSystem.IsWindows() ? new WglContext(window)
                : OperatingSystem.IsLinux() ? new GlxContext(window)
                : throw new GraphicsInitializationException("OpenGL on a window of another toolkit needs Windows or Linux (X11).");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new GraphicsInitializationException($"There is no OpenGL here: {ex.Message}");
        }
    }

    /// <summary>The 2D and 3D device on this context.</summary>
    public IGraphicsDevice CreateDevice(int width, int height) => OpenGLGraphicsDevice.Create(GetProcAddress, SwapBuffers, width, height);

    /// <summary>Makes it the thread's context again, after a toolkit that draws with OpenGL as well had its turn.</summary>
    public abstract void MakeCurrent();

    public abstract void SwapBuffers();

    /// <summary>A function of the driver by its name; 0 when it has none.</summary>
    public abstract nint GetProcAddress(string name);

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected abstract void Dispose(bool disposing);
}

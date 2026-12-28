// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Runtime.InteropServices;
using Borealise.Engine.Graphics.OpenGL;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Graphics.Tests;

/// <summary>OpenGL on a window somebody else made, as the editor's view is one; skipped where there is no window system or GL.</summary>
public partial class NativeWindowContextTests
{
    [Fact]
    public void DrawsAndGoesTwice_OnTheSameWindow()
    {
        var window = Window();
        for (var i = 0; i < 2; i++)
        {
            NativeWindowContext context;
            try
            {
                context = NativeWindowContext.Create(window);
            }
            catch (GraphicsInitializationException ex)
            {
                Assert.Skip(ex.Message);
                throw;
            }

            using (context)
            {
                using var device = context.CreateDevice(64, 64);
                device.Clear(Color.Blue);
                var pixels = new byte[64 * 64 * 4];
                device.ReadPixels(pixels);
                Assert.Equal([0, 0, 255, 255], pixels.AsSpan(0, 4).ToArray());
                context.SwapBuffers();
                context.MakeCurrent();
                Assert.NotEqual(0, context.GetProcAddress("glCreateShader"));
            }
        }
    }

    [Fact]
    public void AWindowThatIsNotThere_IsAnErrorToCatch() => Assert.Throws<GraphicsInitializationException>(() => { Window(); NativeWindowContext.Create(0x7FFFFFF1).Dispose(); });

    private static nint Window()
    {
        if (OperatingSystem.IsWindows())
        {
            return CreateWindowExW(0, "STATIC", "", 0, 0, 0, 64, 64, 0, 0, 0, 0);
        }

        try
        {
            if (OperatingSystem.IsLinux() && XOpenDisplay(0) is not 0 and var display)
            {
                var window = XCreateSimpleWindow(display, XDefaultRootWindow(display), 0, 0, 64, 64, 0, 0, 0);
                _ = XMapWindow(display, window);
                _ = XSync(display, 0);
                return window;
            }
        }
        catch (DllNotFoundException)
        {
        }

        Assert.Skip("No window system.");
        return 0;
    }

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(int ex, string type, string name, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);

    [LibraryImport("libX11.so.6")]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport("libX11.so.6")]
    private static partial nint XDefaultRootWindow(nint display);

    [LibraryImport("libX11.so.6")]
    private static partial nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, nuint borderColor, nuint background);

    [LibraryImport("libX11.so.6")]
    private static partial int XMapWindow(nint display, nint window);

    [LibraryImport("libX11.so.6")]
    private static partial int XSync(nint display, int discard);
}

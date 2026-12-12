// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using Borealise.Engine.Graphics.WebGL;
using Silk.NET.Core.Contexts;
using Silk.NET.OpenGL;

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>
/// The 2D device on OpenGL: the fallback for GPUs without Vulkan 1.3, which would otherwise render on the processor
/// (a desktop OpenGL 3.3 core context) or not at all (an OpenGL ES 3.0 context on older phones). It is the WebGL device
/// with a native executor, so 3D (instanced and skinned draws) is not supported.
/// </summary>
public static class OpenGLGraphicsDevice
{
    /// <summary>Creates the device on <paramref name="context"/>, made current on the calling thread.</summary>
    /// <exception cref="GraphicsInitializationException">The context is older than OpenGL 3.3.</exception>
    public static IGraphicsDevice Create(IGLContext context, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.MakeCurrent();
        return Create(name => context.GetProcAddress(name), context.SwapBuffers, width, height);
    }

    /// <summary>Creates the device on the context current on the calling thread, desktop OpenGL or OpenGL ES.</summary>
    /// <param name="getProcAddress">Finds a GL function by name (eglGetProcAddress, the GL library's exports).</param>
    /// <exception cref="GraphicsInitializationException">The context is older than OpenGL 3.3 or OpenGL ES 3.0.</exception>
    public static IGraphicsDevice Create(Func<string, nint> getProcAddress, Action swapBuffers, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(getProcAddress);
        ArgumentNullException.ThrowIfNull(swapBuffers);
        var gl = GL.GetApi(getProcAddress);
        var es = gl.GetStringS(StringName.Version)?.StartsWith("OpenGL ES", StringComparison.Ordinal) == true;
        gl.GetInteger(GetPName.MajorVersion, out var major);
        gl.GetInteger(GetPName.MinorVersion, out var minor);
        var (api, required) = es ? ("OpenGL ES", 30) : ("OpenGL", 33);
        if (major * 10 + minor < required)
        {
            throw new GraphicsInitializationException($"{api} {major}.{minor} found; {required / 10}.{required % 10} is required. Update the GPU driver.");
        }

        var renderer = $"{api} {major}.{minor}: {gl.GetStringS(StringName.Renderer)} ({gl.GetStringS(StringName.Vendor)})";
        return WebGLGraphicsDevice.Create(new DesktopGl(gl, swapBuffers, width, height, es), renderer, width, height);
    }
}

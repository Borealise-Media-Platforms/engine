// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using Borealise.Engine.Graphics.WebGL;
using Silk.NET.Core.Contexts;
using Silk.NET.OpenGL;

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>
/// The 2D device on a desktop OpenGL 3.3 core context: the fallback for GPUs without Vulkan 1.3, which would
/// otherwise render on the processor. It is the WebGL device with a desktop executor, so 3D (instanced and skinned
/// draws) is not supported.
/// </summary>
public static class OpenGLGraphicsDevice
{
    /// <summary>Creates the device on <paramref name="context"/>, made current on the calling thread.</summary>
    /// <exception cref="GraphicsInitializationException">The context is older than OpenGL 3.3.</exception>
    public static IGraphicsDevice Create(IGLContext context, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.MakeCurrent();
        var gl = GL.GetApi(context);
        gl.GetInteger(GetPName.MajorVersion, out var major);
        gl.GetInteger(GetPName.MinorVersion, out var minor);
        if (major * 10 + minor < 33)
        {
            throw new GraphicsInitializationException($"OpenGL {major}.{minor} found; 3.3 is required. Update the GPU driver.");
        }

        var renderer = $"OpenGL {major}.{minor}: {gl.GetStringS(StringName.Renderer)} ({gl.GetStringS(StringName.Vendor)})";
        var device = WebGLGraphicsDevice.Create(new DesktopGl(gl, context.SwapBuffers, width, height), renderer, width, height);
        return device;
    }
}

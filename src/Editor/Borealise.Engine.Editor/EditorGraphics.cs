// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.OpenGL;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Graphics.Vulkan.ShaderCompilation;
using Borealise.Engine.Platform;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor;

/// <summary>
/// The editor's graphics device: Vulkan on a graphics card that has it, else OpenGL 3.3, as exported games choose. When the first of
/// them does not start on this window, the other one is tried, so an old or broken driver does not keep the editor shut.
/// </summary>
internal sealed class EditorGraphics : IDisposable
{
    private NativeWindowContext? _context;

    /// <param name="view">The shell's native window to draw on; 0: <paramref name="window"/> has its own.</param>
    /// <exception cref="GraphicsInitializationException">Neither starts.</exception>
    public IGraphicsDevice Create(IVulkanWindow window, nint view, ILogger logger)
    {
        IGraphicsDevice Vulkan() => VulkanGraphicsDevice.Create(window.VulkanSurface, window.FramebufferWidth, window.FramebufferHeight, logger, VulkanDeviceOptions.ForApplication("Editor", window.Options.VSync, window.Options.GraphicsValidation).WithShaderc());
        IGraphicsDevice OpenGL()
        {
            _context = NativeWindowContext.Create(view);
            return _context.CreateDevice(window.FramebufferWidth, window.FramebufferHeight);
        }

        IGraphicsDevice device;
        if (view == 0)
        {
            device = window is GameWindow { GLContext: { } context } ? OpenGLGraphicsDevice.Create(context, window.FramebufferWidth, window.FramebufferHeight) : Vulkan(); // chosen with the window
        }
        else
        {
            var (first, second) = VulkanSupport.PrefersOpenGL(logger) ? ((Func<IGraphicsDevice>)OpenGL, (Func<IGraphicsDevice>)Vulkan) : (Vulkan, OpenGL);
            try
            {
                device = first();
            }
            catch (GraphicsInitializationException ex)
            {
                Dispose();
                EditorLog.GraphicsRetried(logger, ex.Message);
                try
                {
                    device = second();
                }
                catch (GraphicsInitializationException other)
                {
                    Dispose();
                    throw new GraphicsInitializationException($"{ex.Message} {other.Message}");
                }
            }
        }

        EditorLog.GraphicsChosen(logger, device.Description);
        if (device.IsSoftware)
        {
            EditorLog.SoftwareGraphics(logger, device.Description);
        }

        return device;
    }

    public void MakeCurrent() => _context?.MakeCurrent();

    public void Dispose()
    {
        _context?.Dispose();
        _context = null;
    }
}

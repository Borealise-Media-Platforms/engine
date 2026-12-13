// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

using System.Runtime.ExceptionServices;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Graphics.OpenGL;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform;

namespace Borealise.Engine.Graphics.Tests;

/// <summary>The desktop OpenGL 3.3 fallback on a real context (a hidden window); skipped where there is no GL.</summary>
public class OpenGLTests
{
    private const int Size = 64;

    [Fact]
    public void SpritesDrawAndReadBack()
    {
        var width = 0;
        var pixels = Run((device, w, h) =>
        {
            width = w;
            using var renderer = new Renderer2D(device);
            device.Clear(Color.Blue);
            renderer.Batch.Begin(Matrix4x4.OrthoZeroToOne(0f, w, h, 0f, -1f, 1f));
            renderer.Batch.Draw(renderer.Batch.WhitePixel, new Vector2(w / 4f, h / 4f), new Vector2(w / 2f, h / 2f), Color.Red); // the top-left quarter; pivot: the center
            renderer.Batch.End();
            var read = new byte[w * h * 4];
            device.ReadPixels(read);
            return read;
        });

        var height = pixels.Length / 4 / width;
        byte[] At(int x, int y) => pixels.AsSpan(((y * width) + x) * 4, 4).ToArray();
        Assert.Equal([255, 0, 0, 255], At(4, 4)); // the sprite, top-left as in Vulkan: y = 0 is the top
        Assert.Equal([0, 0, 255, 255], At(width - 4, 4));
        Assert.Equal([0, 0, 255, 255], At(4, height - 4));
    }

    [Fact]
    public void BuiltinShadersCompile()
    {
        Run((device, _, _) =>
        {
            using var sprite = device.CreateShader(BuiltinShaders.Sprite);
            using var post = device.CreateShader(BuiltinShaders.PostProcess2D);
            return Array.Empty<byte>();
        });
    }

    private static byte[] Run(Func<IGraphicsDevice, int, int, byte[]> body)
    {
        GameWindow window;
        try
        {
            window = new GameWindow(new GameWindowOptions { Hidden = true, Width = Size, Height = Size, VSync = false, OpenGL = true });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Assert.Skip($"No window system available: {ex.Message}");
            throw;
        }

        using (window)
        {
            var loop = new Loop(body);
            try
            {
                window.Run(loop);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // The window is made (and its GL context created) inside Run, so a machine without OpenGL — a CI runner's
                // WGL driver — fails here, past the constructor. Whatever the body threw is in loop.Failure by now.
                Assert.Skip($"No OpenGL window available: {ex.Message}");
                throw;
            }

            if (loop.Skipped is { } reason)
            {
                Assert.Skip(reason);
            }

            loop.Failure?.Throw();
            return loop.Result;
        }
    }

    private sealed class Loop(Func<IGraphicsDevice, int, int, byte[]> body) : IGameLoop
    {
        public string? Skipped { get; private set; }

        public ExceptionDispatchInfo? Failure { get; private set; }

        public byte[] Result { get; private set; } = [];

        public void Load(IGameWindow loaded)
        {
            var window = (GameWindow)loaded;
            try
            {
                if (window.GLContext is not { } context)
                {
                    Skipped = "The window has no OpenGL context.";
                    return;
                }

                var (width, height) = (window.FramebufferWidth, window.FramebufferHeight); // a window may be wider than asked
                using var device = OpenGLGraphicsDevice.Create(context, width, height);
                Result = body(device, width, height);
            }
            catch (GraphicsInitializationException ex)
            {
                Skipped = ex.Message;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                window.Close();
            }
        }

        public void FixedUpdate(float fixedDeltaTime)
        {
        }

        public void Update(FrameTime time)
        {
        }

        public void Render(FrameTime time, float interpolation)
        {
        }

        public void Resize(int width, int height)
        {
        }

        public void Unload()
        {
        }
    }
}

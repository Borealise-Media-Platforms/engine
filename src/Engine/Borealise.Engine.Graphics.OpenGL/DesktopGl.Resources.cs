// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Silk.NET.OpenGL;

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>Textures, render targets and buffers, by the ids the device gave them (web/src/webgl/resources.ts).</summary>
internal sealed unsafe partial class DesktopGl
{
    /// <summary>An RGBA8 texture; filter 0 nearest, 1 linear; wrap 0 clamp, 1 repeat, 2 mirror; empty pixels leave it undefined.</summary>
    private GlTexture Texture(int width, int height, int filter, int wrap, int mips, Span<byte> pixels)
    {
        var handle = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, handle);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* p = pixels)
        {
            gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)width, (uint)height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, pixels.IsEmpty ? null : p);
        }

        var min = filter == 0 ? (mips != 0 ? GLEnum.NearestMipmapNearest : GLEnum.Nearest) : (mips != 0 ? GLEnum.LinearMipmapLinear : GLEnum.Linear);
        var repeat = wrap switch { 1 => GLEnum.Repeat, 2 => GLEnum.MirroredRepeat, _ => GLEnum.ClampToEdge };
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)min);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)(filter == 0 ? GLEnum.Nearest : GLEnum.Linear));
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)repeat);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)repeat);
        if (mips != 0 && !pixels.IsEmpty)
        {
            gl.GenerateMipmap(TextureTarget.Texture2D);
        }

        return new GlTexture(handle, width, height, filter, wrap, mips);
    }

    private void CreateTexture(ref StreamReader s)
    {
        var (id, width, height, filter, wrap, mips) = (s.Next(), s.Next(), s.Next(), s.Next(), s.Next(), s.Next());
        _textures[id] = Texture(width, height, filter, wrap, mips, s.Data());
    }

    private void UpdateTexture(ref StreamReader s)
    {
        var (texture, x, y, width, height) = (_textures[s.Next()], s.Next(), s.Next(), s.Next(), s.Next());
        var data = s.Data();
        gl.BindTexture(TextureTarget.Texture2D, texture.Handle);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* p = data)
        {
            gl.TexSubImage2D(TextureTarget.Texture2D, 0, x, y, (uint)width, (uint)height, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        }
    }

    /// <summary>A new size, keeping the sampling.</summary>
    private void ReplaceTexture(ref StreamReader s)
    {
        var id = s.Next();
        var old = _textures[id];
        var (width, height) = (s.Next(), s.Next());
        gl.DeleteTexture(old.Handle);
        _textures[id] = Texture(width, height, old.Filter, old.Wrap, old.Mips, s.Data());
    }

    private void DeleteTexture(int id)
    {
        gl.DeleteTexture(_textures[id].Handle);
        _textures.Remove(id);
    }

    /// <summary>A texture (sampled like any other, by the same id) and, if asked, a depth buffer.</summary>
    private void CreateTarget(ref StreamReader s)
    {
        var (id, width, height, filter, wrap, depth) = (s.Next(), s.Next(), s.Next(), s.Next(), s.Next(), s.Next());
        var texture = Texture(width, height, filter, wrap, 0, []);
        var framebuffer = gl.GenFramebuffer();
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, framebuffer);
        gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, texture.Handle, 0);
        uint renderbuffer = 0;
        if (depth != 0)
        {
            renderbuffer = gl.GenRenderbuffer();
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, renderbuffer);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)width, (uint)height);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, renderbuffer);
        }

        Rebind();
        _textures[id] = texture;
        _targets[id] = new GlTarget(framebuffer, renderbuffer, width, height);
    }

    private void DeleteTarget(int id)
    {
        var target = _targets[id];
        gl.DeleteFramebuffer(target.Framebuffer);
        if (target.Depth != 0)
        {
            gl.DeleteRenderbuffer(target.Depth);
        }

        _targets.Remove(id);
        DeleteTexture(id);
    }

    /// <summary>Binds target <paramref name="id"/> (0: the back buffer) and sets the viewport to all of it.</summary>
    private void BindTarget(int id)
    {
        _bound = id == 0 ? null : _targets[id];
        Rebind();
        gl.Viewport(0, 0, (uint)(_bound?.Width ?? _width), (uint)(_bound?.Height ?? _height));
    }

    private void Rebind() => gl.BindFramebuffer(FramebufferTarget.Framebuffer, _bound?.Framebuffer ?? 0);

    /// <summary>Copies a target (-1: the bound one, 0: the back buffer) into another, scaled to fit.</summary>
    private void CopyTarget(ref StreamReader s)
    {
        var source = s.Next();
        var destination = _targets[s.Next()];
        var from = source == -1 ? _bound : source == 0 ? null : _targets[source];
        gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, from?.Framebuffer ?? 0);
        gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, destination.Framebuffer);
        gl.Disable(EnableCap.ScissorTest);
        gl.BlitFramebuffer(0, 0, from?.Width ?? _width, from?.Height ?? _height, 0, 0, destination.Width, destination.Height, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Linear);
        Rebind();
    }

    private void CreateBuffer(ref StreamReader s)
    {
        var (id, index, dynamic, capacity) = (s.Next(), s.Next() != 0, s.Next() != 0, s.Next());
        var data = s.Data();
        var target = index ? BufferTargetARB.ElementArrayBuffer : BufferTargetARB.ArrayBuffer;
        var handle = gl.GenBuffer();
        gl.BindBuffer(target, handle);
        fixed (byte* p = data)
        {
            gl.BufferData(target, (nuint)(data.IsEmpty ? capacity : data.Length), data.IsEmpty ? null : p, dynamic ? BufferUsageARB.DynamicDraw : BufferUsageARB.StaticDraw);
        }

        _buffers[id] = handle;
    }

    private void BufferData(ref StreamReader s)
    {
        var (handle, index) = (_buffers[s.Next()], s.Next() != 0);
        var data = s.Data();
        var target = index ? BufferTargetARB.ElementArrayBuffer : BufferTargetARB.ArrayBuffer;
        gl.BindBuffer(target, handle);
        fixed (byte* p = data)
        {
            // New storage each time, not a write into the old: the same buffer is filled several times a frame, and a
            // driver would wait for the draws before (or copy megabytes) to keep what they read.
            gl.BufferData(target, (nuint)data.Length, p, BufferUsageARB.StreamDraw);
        }
    }
}

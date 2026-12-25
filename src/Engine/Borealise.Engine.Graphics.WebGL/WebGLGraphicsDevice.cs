// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>
/// <see cref="IGraphicsDevice"/> on WebGL2 or desktop OpenGL 3.3, for 2D: sprites, text, UI, render targets. Every
/// call is recorded into a <see cref="WebGLStream"/> the executor runs at <see cref="Present"/> (and before
/// <see cref="ReadPixels"/>): the browser's script, or a desktop GL context (Borealise.Engine.Graphics.OpenGL, for
/// GPUs without Vulkan 1.3). Only shader creation runs at once (its errors are the caller's). Instanced and skinned
/// draws (3D) are not supported.
/// </summary>
public sealed partial class WebGLGraphicsDevice : IGraphicsDevice
{
    private readonly WebGLStream _stream = new();
    private readonly IGlExecutor _gl;
    private int _nextId;
    private RenderTarget2D? _target;
    private bool _disposed;

    private WebGLGraphicsDevice(IGlExecutor gl, string renderer, int width, int height)
    {
        (_gl, Description) = (gl, renderer);
        (BackBufferWidth, BackBufferHeight) = (width, height);
        _stream.Op(WebGLOp.Resize);
        _stream.Ints(width, height);
    }

    /// <summary>Imports the executor from <paramref name="moduleUrl"/> (relative to <c>_framework/dotnet.js</c>) and creates the context on the canvas.</summary>
    /// <exception cref="GraphicsInitializationException">The browser has no WebGL2.</exception>
    [SupportedOSPlatform("browser")]
    public static async Task<WebGLGraphicsDevice> CreateAsync(string canvasId, int width, int height, string moduleUrl = "../brls.js")
    {
        await ImportAsync(moduleUrl).ConfigureAwait(true);
        return Create(canvasId, width, height);
    }

    /// <summary>Imports the executor (relative to <c>_framework/dotnet.js</c>), so <see cref="Create"/> can run where code cannot wait, as in <c>IGameLoop.Load</c>.</summary>
    [SupportedOSPlatform("browser")]
    public static Task ImportAsync(string moduleUrl = "../brls.js") => JSHost.ImportAsync(WebGLInterop.Module, moduleUrl);

    /// <summary>Creates the context on the canvas; the executor must be imported (<see cref="ImportAsync"/>).</summary>
    /// <exception cref="GraphicsInitializationException">The browser has no WebGL2.</exception>
    [SupportedOSPlatform("browser")]
    public static WebGLGraphicsDevice Create(string canvasId, int width, int height)
    {
        var renderer = WebGLInterop.Init(canvasId);
        return renderer.Length > 0 ? new WebGLGraphicsDevice(new BrowserGl(), renderer, width, height)
            : throw new GraphicsInitializationException("This browser has no WebGL2 (or it is turned off).");
    }

    /// <summary>The device on another executor (desktop GL), whose context is current.</summary>
    internal static WebGLGraphicsDevice Create(IGlExecutor gl, string description, int width, int height) => new(gl, description, width, height);

    public GraphicsResourceTracker Resources { get; } = new();

    public string Description { get; }

    public int BackBufferWidth { get; private set; }

    public int BackBufferHeight { get; private set; }

    public long FrameNumber { get; private set; } = 1;

    public bool CanCopyColor => true;

    /// <summary>Always on: the host's swap interval, or the browser's frame clock, paces the frames.</summary>
    public bool VSync
    {
        get => true;
        set
        {
        }
    }

    public void ResizeBackBuffer(int width, int height)
    {
        (BackBufferWidth, BackBufferHeight) = (width, height);
        _stream.Op(WebGLOp.Resize);
        _stream.Ints(width, height);
    }

    /// <summary>No: a phone's vertex shader may have room for 256 vectors, and the arrays alone need that or more.</summary>
    public bool SupportsMatrixArrays => false;

    public Texture2D CreateTexture(int width, int height, ReadOnlySpan<byte> rgba, SamplerState sampler, string debugName = "Texture")
    {
        CheckPixels(width, height, rgba);
        var texture = new WebGLTexture(this, ++_nextId, width, height, sampler, debugName);
        _stream.Op(WebGLOp.CreateTexture);
        _stream.Ints(texture.Id, width, height, (int)sampler.Filter, (int)sampler.Wrap, sampler.GenerateMipmaps ? 1 : 0);
        Upload(rgba[..(width * height * 4)]);
        Resources.Statistics.RecordTextureUpload((long)width * height * 4);
        return texture;
    }

    public RenderTarget2D CreateRenderTarget(int width, int height, SamplerState sampler, string debugName = "RenderTarget", bool depth = false)
    {
        var target = new WebGLRenderTarget(this, ++_nextId, width, height, sampler, debugName, depth);
        _stream.Op(WebGLOp.CreateRenderTarget);
        _stream.Ints(target.Id, width, height, (int)sampler.Filter, (int)sampler.Wrap, depth ? 1 : 0);
        return target;
    }

    public void UpdateTexture(Texture2D texture, int x, int y, int width, int height, ReadOnlySpan<byte> rgba)
    {
        var own = Own<WebGLTexture>(texture);
        CheckPixels(width, height, rgba);
        if (x < 0 || y < 0 || x + width > texture.Width || y + height > texture.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"The rectangle {x},{y} {width}x{height} is outside texture '{texture.DebugName}'.");
        }

        _stream.Op(WebGLOp.UpdateTexture);
        _stream.Ints(own.Id, x, y, width, height);
        Upload(rgba[..(width * height * 4)]);
        Resources.Statistics.RecordTextureUpload((long)width * height * 4);
    }

    public bool SupportsTextureStreaming => true;

    public Texture2D CreateStreamingTexture(int logicalWidth, int logicalHeight, int width, int height, ReadOnlySpan<byte> rgba, SamplerState sampler, string debugName)
    {
        CheckPixels(width, height, rgba);
        var texture = new WebGLTexture(this, ++_nextId, logicalWidth, logicalHeight, sampler, debugName);
        texture.SetResident(width, height);
        _stream.Op(WebGLOp.CreateTexture);
        _stream.Ints(texture.Id, width, height, (int)sampler.Filter, (int)sampler.Wrap, sampler.GenerateMipmaps ? 1 : 0);
        Upload(rgba[..(width * height * 4)]);
        return texture;
    }

    public void ReplaceTexture(Texture2D texture, int width, int height, ReadOnlySpan<byte> rgba)
    {
        var own = Own<WebGLTexture>(texture);
        CheckPixels(width, height, rgba);
        own.SetResident(width, height);
        _stream.Op(WebGLOp.ReplaceTexture);
        _stream.Ints(own.Id, width, height);
        Upload(rgba[..(width * height * 4)]);
        Resources.Statistics.RecordTextureUpload((long)width * height * 4);
    }

    /// <exception cref="ShaderCompilationException">Compilation or linking failed (the log is the browser's).</exception>
    public Shader CreateShader(ShaderSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var id = ++_nextId;
        var result = _gl.CreateProgram(id, GlslEs.Translate(source.VertexGlsl, _gl.Desktop), GlslEs.Translate(source.FragmentGlsl, _gl.Desktop));
        if (result.StartsWith("E\t", StringComparison.Ordinal))
        {
            var parts = result.Split('\t', 3);
            throw new ShaderCompilationException(source.Name, parts[1], parts.Length > 2 ? parts[2] : "");
        }

        return new WebGLShader(this, id, source.Name, result);
    }

    public VertexBuffer CreateVertexBuffer(VertexLayout layout, int capacity, string debugName = "VertexBuffer")
    {
        ArgumentNullException.ThrowIfNull(layout);
        var buffer = new WebGLVertexBuffer(this, ++_nextId, layout, capacity, debugName, isStatic: false);
        CreateBuffer(buffer.Id, index: false, dynamic: true, layout.Stride * capacity, []);
        return buffer;
    }

    public VertexBuffer CreateStaticVertexBuffer(VertexLayout layout, ReadOnlySpan<byte> vertices, string debugName = "StaticVertexBuffer")
    {
        ArgumentNullException.ThrowIfNull(layout);
        var buffer = new WebGLVertexBuffer(this, ++_nextId, layout, Math.Max(1, vertices.Length / layout.Stride), debugName, isStatic: true);
        CreateBuffer(buffer.Id, index: false, dynamic: false, vertices.Length, vertices);
        return buffer;
    }

    public IndexBuffer CreateIndexBuffer(ReadOnlySpan<ushort> indices, string debugName = "IndexBuffer")
    {
        var buffer = new WebGLIndexBuffer(this, ++_nextId, indices.Length, debugName, isDynamic: false, IndexFormat.UInt16);
        CreateBuffer(buffer.Id, index: true, dynamic: false, indices.Length * 2, MemoryMarshal.AsBytes(indices));
        return buffer;
    }

    public IndexBuffer CreateIndexBuffer(ReadOnlySpan<uint> indices, string debugName = "IndexBuffer")
    {
        var buffer = new WebGLIndexBuffer(this, ++_nextId, indices.Length, debugName, isDynamic: false, IndexFormat.UInt32);
        CreateBuffer(buffer.Id, index: true, dynamic: false, indices.Length * 4, MemoryMarshal.AsBytes(indices));
        return buffer;
    }

    public IndexBuffer CreateDynamicIndexBuffer(int capacity, string debugName = "DynamicIndexBuffer")
    {
        var buffer = new WebGLIndexBuffer(this, ++_nextId, capacity, debugName, isDynamic: true, IndexFormat.UInt16);
        CreateBuffer(buffer.Id, index: true, dynamic: true, capacity * 2, []);
        return buffer;
    }

    /// <summary>
    /// Records an upload and, once a burst of them fills the stream, runs what is recorded: loading a scene then needs
    /// memory for a few textures at a time, not for all of them at once.
    /// </summary>
    private void Upload(ReadOnlySpan<byte> pixels)
    {
        _stream.Data(pixels);
        if (_stream.Count > WebGLStream.KeptWords)
        {
            Flush();
        }
    }

    internal void BufferData(int id, bool index, ReadOnlySpan<byte> data)
    {
        _stream.Op(WebGLOp.BufferData);
        _stream.Ints(id, index ? 1 : 0);
        _stream.Data(data);
    }

    internal void Delete(WebGLOp op, int id)
    {
        if (!_disposed)
        {
            _stream.Op(op);
            _stream.Int(id);
        }
    }

    private void CreateBuffer(int id, bool index, bool dynamic, int capacity, ReadOnlySpan<byte> data)
    {
        _stream.Op(WebGLOp.CreateBuffer);
        _stream.Ints(id, index ? 1 : 0, dynamic ? 1 : 0, capacity);
        _stream.Data(data);
    }

    private static T Own<T>(Texture2D texture)
        where T : Texture2D
    {
        ArgumentNullException.ThrowIfNull(texture);
        ObjectDisposedException.ThrowIf(texture.IsDisposed, texture);
        return texture as T ?? throw new ArgumentException($"Texture '{texture.DebugName}' was not created by this device (or is a render target).", nameof(texture));
    }

    private static void CheckPixels(int width, int height, ReadOnlySpan<byte> rgba)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(rgba.Length, width * height * 4, nameof(rgba));
    }
}

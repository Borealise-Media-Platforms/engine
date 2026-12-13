// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.WatchTogether.Rendering.Tests;

/// <summary>A device that records texture creation and uploads instead of talking to a GPU.</summary>
internal sealed class RecordingDevice : IGraphicsDevice
{
    public GraphicsResourceTracker Resources { get; } = new();

    public string Description => "Recording";

    public int BackBufferWidth => 1;

    public int BackBufferHeight => 1;

    /// <summary>Textures made, with the pixels they were created from.</summary>
    public List<(Texture2D Texture, byte[] Pixels)> Created { get; } = [];

    public List<(Texture2D Texture, int Width, int Height, byte[] Pixels)> Uploads { get; } = [];

    public void ResizeBackBuffer(int width, int height)
    {
    }

    public Texture2D CreateTexture(int width, int height, ReadOnlySpan<byte> rgba, SamplerState sampler, string debugName = "Texture")
    {
        var texture = new FakeTexture(Resources, debugName, width, height, sampler);
        Created.Add((texture, rgba.ToArray()));
        return texture;
    }

    public void UpdateTexture(Texture2D texture, int x, int y, int width, int height, ReadOnlySpan<byte> rgba) =>
        Uploads.Add((texture, width, height, rgba.ToArray()));

    public RenderTarget2D CreateRenderTarget(int width, int height, SamplerState sampler, string debugName = "RenderTarget", bool depth = false) =>
        throw new NotSupportedException();

    public Shader CreateShader(ShaderSource source) => throw new NotSupportedException();

    public VertexBuffer CreateVertexBuffer(VertexLayout layout, int capacity, string debugName = "VertexBuffer") => throw new NotSupportedException();

    public VertexBuffer CreateStaticVertexBuffer(VertexLayout layout, ReadOnlySpan<byte> vertices, string debugName = "StaticVertexBuffer") => throw new NotSupportedException();

    public IndexBuffer CreateIndexBuffer(ReadOnlySpan<ushort> indices, string debugName = "IndexBuffer") => throw new NotSupportedException();

    public IndexBuffer CreateIndexBuffer(ReadOnlySpan<uint> indices, string debugName = "IndexBuffer") => throw new NotSupportedException();

    public IndexBuffer CreateDynamicIndexBuffer(int capacity, string debugName = "DynamicIndexBuffer") => throw new NotSupportedException();

    public void SetRenderTarget(RenderTarget2D? target)
    {
    }

    public void SetViewport(int x, int y, int width, int height)
    {
    }

    public void Clear(Color color)
    {
    }

    public void ClearDepth(float depth = 1f)
    {
    }

    public void Draw(in DrawCommand command) => throw new NotSupportedException();

    public void ReadPixels(Span<byte> destination) => destination.Clear();

    public void Dispose() => Resources.DisposeAll();

    private sealed class FakeTexture(GraphicsResourceTracker tracker, string name, int width, int height, SamplerState sampler)
        : Texture2D(tracker, name, width, height, sampler)
    {
        protected override void ReleaseCore()
        {
        }
    }
}

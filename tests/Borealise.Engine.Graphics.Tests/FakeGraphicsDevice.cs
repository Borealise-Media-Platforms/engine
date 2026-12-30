// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.InteropServices;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Graphics.Tests;

/// <summary>Records draw commands and buffer uploads instead of talking to a GPU.</summary>
internal sealed class FakeGraphicsDevice : IGraphicsDevice
{
    public GraphicsResourceTracker Resources { get; } = new();

    /// <summary>Off for measuring: what is drawn then goes nowhere and leaves no garbage. Set before anything is made.</summary>
    public bool Records { get; init; } = true;

    public string Description => "Fake";

    public int BackBufferWidth { get; private set; } = 800;

    public int BackBufferHeight { get; private set; } = 600;

    public List<DrawCommand> Draws { get; } = [];

    /// <summary>Vertex data snapshot taken at each draw (the buffer is overwritten per chunk).</summary>
    public List<SpriteVertex[]> VerticesAtDraw { get; } = [];

    public RenderTarget2D? CurrentTarget { get; private set; }

    /// <summary>Texture regions uploaded after creation, with their pixels.</summary>
    public List<(Texture2D Texture, int Y, byte[] Pixels)> Updates { get; } = [];

    /// <summary>Copies between targets (a null source is the screen).</summary>
    public List<(RenderTarget2D? Source, RenderTarget2D Destination)> Copies { get; } = [];

    public bool CanCopyColor => true;

    public void CopyColor(RenderTarget2D? source, RenderTarget2D destination) => Copies.Add((source, destination));

    public void UpdateTexture(Texture2D texture, int x, int y, int width, int height, ReadOnlySpan<byte> rgba) => Updates.Add((texture, y, rgba.ToArray()));

    public void ResizeBackBuffer(int width, int height) => (BackBufferWidth, BackBufferHeight) = (width, height);

    public Texture2D CreateTexture(int width, int height, ReadOnlySpan<byte> rgba, SamplerState sampler, string debugName = "Texture") =>
        new FakeTexture(Resources, debugName, width, height, sampler);

    public RenderTarget2D CreateRenderTarget(int width, int height, SamplerState sampler, string debugName = "RenderTarget", bool depth = false) =>
        new FakeRenderTarget(Resources, debugName, width, height, sampler);

    public Shader CreateShader(ShaderSource source) => new FakeShader(Resources, source.Name);

    public VertexBuffer CreateVertexBuffer(VertexLayout layout, int capacity, string debugName = "VertexBuffer") =>
        new FakeVertexBuffer(Resources, debugName, layout, capacity) { Keeps = Records };

    public IndexBuffer CreateIndexBuffer(ReadOnlySpan<ushort> indices, string debugName = "IndexBuffer") =>
        new FakeIndexBuffer(Resources, debugName, indices.Length);

    public VertexBuffer CreateStaticVertexBuffer(VertexLayout layout, ReadOnlySpan<byte> vertices, string debugName = "StaticVertexBuffer") =>
        new FakeVertexBuffer(Resources, debugName, layout, vertices.Length / layout.Stride, isStatic: true);

    public IndexBuffer CreateIndexBuffer(ReadOnlySpan<uint> indices, string debugName = "IndexBuffer") =>
        new FakeIndexBuffer(Resources, debugName, indices.Length, IndexFormat.UInt32);

    public IndexBuffer CreateDynamicIndexBuffer(int capacity, string debugName = "DynamicIndexBuffer") =>
        new FakeIndexBuffer(Resources, debugName, capacity);

    public void SetRenderTarget(RenderTarget2D? target) => CurrentTarget = target;

    public void SetViewport(int x, int y, int width, int height)
    {
    }

    public void Clear(Color color)
    {
    }

    public void ClearDepth(float depth = 1f)
    {
    }

    public void Draw(in DrawCommand command)
    {
        if (Records)
        {
            Draws.Add(command);
            VerticesAtDraw.Add(((FakeVertexBuffer)command.Vertices).Data);
        }
    }

    public void ReadPixels(Span<byte> destination) => destination.Clear();

    public void Dispose() => Resources.DisposeAll();

    public sealed class FakeTexture(GraphicsResourceTracker t, string n, int w, int h, SamplerState s) : Texture2D(t, n, w, h, s)
    {
        protected override void ReleaseCore()
        {
        }
    }

    public sealed class FakeRenderTarget(GraphicsResourceTracker t, string n, int w, int h, SamplerState s) : RenderTarget2D(t, n, w, h, s)
    {
        protected override void ReleaseCore()
        {
        }
    }

    public sealed class FakeShader(GraphicsResourceTracker t, string n) : Shader(t, n)
    {
        public override bool HasUniform(string name) => true;

        public override IReadOnlyList<ShaderProperty> Properties { get; } = [];

        protected override void ReleaseCore()
        {
        }
    }

    public sealed class FakeVertexBuffer(GraphicsResourceTracker t, string n, VertexLayout l, int c, bool isStatic = false) : VertexBuffer(t, n, l, c, isStatic)
    {
        public SpriteVertex[] Data { get; private set; } = [];

        public bool Keeps { get; init; } = true;

        protected override void SetDataCore(ReadOnlySpan<byte> data)
        {
            if (Keeps)
            {
                Data = MemoryMarshal.Cast<byte, SpriteVertex>(data).ToArray();
            }
        }

        protected override void ReleaseCore()
        {
        }
    }

    public sealed class FakeIndexBuffer(GraphicsResourceTracker t, string n, int c, IndexFormat format = IndexFormat.UInt16) : IndexBuffer(t, n, c, format: format)
    {
        protected override void ReleaseCore()
        {
        }
    }
}

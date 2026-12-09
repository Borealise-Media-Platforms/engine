// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>A WebGL object: its id in the browser's tables (mnvt.js (web/src/webgl)), freed through the stream.</summary>
internal interface IWebGLObject
{
    int Id { get; }
}

[System.Runtime.Versioning.SupportedOSPlatform("browser")]
internal sealed class WebGLTexture(WebGLGraphicsDevice device, int id, int width, int height, SamplerState sampler, string debugName)
    : Texture2D(device.Resources, debugName, width, height, sampler), IWebGLObject
{
    private (int Width, int Height) _resident = (width, height);

    public int Id { get; } = id;

    public override (int Width, int Height) ResidentSize => _resident;

    public void SetResident(int width, int height) => _resident = (width, height);

    public void MarkDrawn(long frame) => LastDrawnFrame = frame;

    protected override void ReleaseCore() => device.Delete(WebGLOp.DeleteTexture, Id);
}

/// <summary>A texture with a framebuffer; rows are bottom-up as GL renders them (<see cref="Texture2D.IsFlippedVertically"/>).</summary>
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
internal sealed class WebGLRenderTarget(WebGLGraphicsDevice device, int id, int width, int height, SamplerState sampler, string debugName, bool depth)
    : RenderTarget2D(device.Resources, debugName, width, height, sampler), IWebGLObject
{
    public int Id { get; } = id;

    public override bool HasDepth => depth;

    public void MarkDrawn(long frame) => LastDrawnFrame = frame;

    protected override void ReleaseCore() => device.Delete(WebGLOp.DeleteRenderTarget, Id);
}

[System.Runtime.Versioning.SupportedOSPlatform("browser")]
internal sealed class WebGLVertexBuffer(WebGLGraphicsDevice device, int id, VertexLayout layout, int capacity, string debugName, bool isStatic)
    : VertexBuffer(device.Resources, debugName, layout, capacity, isStatic), IWebGLObject
{
    public int Id { get; } = id;

    protected override void SetDataCore(ReadOnlySpan<byte> data) => device.BufferData(Id, index: false, data);

    protected override void ReleaseCore() => device.Delete(WebGLOp.DeleteBuffer, Id);
}

[System.Runtime.Versioning.SupportedOSPlatform("browser")]
internal sealed class WebGLIndexBuffer(WebGLGraphicsDevice device, int id, int count, string debugName, bool isDynamic, IndexFormat format)
    : IndexBuffer(device.Resources, debugName, count, isDynamic, format), IWebGLObject
{
    public int Id { get; } = id;

    protected override void SetDataCore(ReadOnlySpan<ushort> indices) =>
        device.BufferData(Id, index: true, System.Runtime.InteropServices.MemoryMarshal.AsBytes(indices));

    protected override void ReleaseCore() => device.Delete(WebGLOp.DeleteBuffer, Id);
}

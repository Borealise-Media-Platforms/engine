// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.InteropServices;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>Targets, clears, draws and the end of the frame.</summary>
public sealed partial class WebGLGraphicsDevice
{
    public void SetRenderTarget(RenderTarget2D? target)
    {
        _stream.Op(WebGLOp.SetTarget);
        _stream.Int(target is null ? 0 : Own<WebGLRenderTarget>(target).Id);

        _target = target;
        Resources.Statistics.RecordRenderTargetSwitch();
    }

    public void SetViewport(int x, int y, int width, int height)
    {
        _stream.Op(WebGLOp.Viewport);
        _stream.Ints(x, y, width, height);
    }

    public void Clear(Color color)
    {
        _stream.Op(WebGLOp.Clear);
        _stream.Floats([color.R, color.G, color.B, color.A]);
    }

    public void ClearDepth(float depth = 1f)
    {
        if (_target is { HasDepth: false })
        {
            throw new InvalidOperationException($"Render target '{_target.DebugName}' has no depth buffer.");
        }

        _stream.Op(WebGLOp.ClearDepth);
        _stream.Float(depth);
    }

    /// <summary>
    /// Records a draw: program, blend, depth and cull state, topology; the vertex buffer and its layout; the index
    /// buffer and range; the scissor; the samplers (unit, uniform, texture) and the uniforms (index, kind, values).
    /// </summary>
    public void Draw(in DrawCommand command)
    {
        var shader = command.Material.Shader as WebGLShader ?? throw new ArgumentException("The material's shader was not created by this device.", nameof(command));
        var vertices = command.Vertices as WebGLVertexBuffer ?? throw new ArgumentException("The vertex buffer was not created by this device.", nameof(command));
        var indices = command.Indices as WebGLIndexBuffer ?? throw new ArgumentException("The index buffer was not created by this device.", nameof(command));
        if (command.IndexOffset < 0 || command.IndexCount <= 0 || command.IndexOffset + command.IndexCount > indices.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(command), $"Index range {command.IndexOffset}+{command.IndexCount} exceeds buffer of {indices.Count}.");
        }

        if (!command.Joints.IsEmpty || !command.Instances.IsEmpty)
        {
            throw new NotSupportedException("OpenGL and WebGL rendering has no skinned or instanced draws (SupportsMatrixArrays is false).");
        }

        if ((command.State.DepthTest || command.State.DepthWrite) && _target is { HasDepth: false })
        {
            throw new InvalidOperationException($"Draw with depth testing into '{_target.DebugName}', which has no depth buffer; create render targets with depth: true.");
        }

        var s = _stream;
        s.Op(WebGLOp.Draw);
        s.Ints(shader.Id, (int)command.Material.BlendMode, (command.State.DepthTest ? 1 : 0) | (command.State.DepthWrite ? 2 : 0), (int)command.State.Cull,
            command.Topology == PrimitiveTopology.Lines ? 1 : 0, vertices.Id, vertices.Layout.Stride, vertices.Layout.Elements.Count);
        for (var i = 0; i < vertices.Layout.Elements.Count; i++) // indexed, here and below: an enumerator a draw is garbage every frame
        {
            var element = vertices.Layout.Elements[i];
            s.Ints(element.Location, element.Components, element.Type == VertexElementType.Float32 ? 0 : 1, element.Offset);
        }

        s.Ints(indices.Id, indices.Format == IndexFormat.UInt32 ? 1 : 0, command.IndexOffset, command.IndexCount);
        WriteScissor(command.Scissor);
        s.Int(shader.Samplers.Count);
        for (var unit = 0; unit < shader.Samplers.Count; unit++)
        {
            var sampler = shader.Samplers[unit];
            s.Ints(unit, sampler.Index, SampledId(sampler.Name == "uTexture" ? command.Texture : command.Material.GetTexture(sampler.Name), sampler.Name, command));
        }

        WriteUniforms(shader, command);
        Resources.Statistics.RecordDraw(command.Topology, command.IndexCount);
    }

    public void ReadPixels(Span<byte> destination)
    {
        var (width, height) = _target is { } target ? (target.Width, target.Height) : (BackBufferWidth, BackBufferHeight);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, width * height * 4, nameof(destination));
        Flush();
        _gl.ReadPixels(destination[..(width * height * 4)], width, height);
    }

    public void CopyColor(RenderTarget2D? source, RenderTarget2D destination)
    {
        var to = Own<WebGLRenderTarget>(destination);
        _stream.Op(WebGLOp.CopyColor);
        _stream.Ints(source is null ? -1 : Own<WebGLRenderTarget>(source).Id, to.Id);
    }

    /// <summary>Runs the frame's commands and shows it (a browser shows the canvas when the frame's callback returns).</summary>
    public void Present()
    {
        Flush();
        _gl.Present();
        Resources.Statistics.RecordSubmit();
        Resources.Statistics.EndFrame();
        FrameNumber++;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true; // the context goes with the page; resources still alive are not freed one by one
        _stream.Clear();
    }

    private void Flush()
    {
        if (_stream.Count > 0)
        {
            _gl.Flush(_stream.Bytes);
            _stream.Clear();
        }
    }

    private void WriteScissor(Rect? scissor)
    {
        if (scissor is not { } r)
        {
            _stream.Int(0);
            return;
        }

        var (x, y) = ((int)MathF.Floor(r.X), (int)MathF.Floor(r.Y));
        _stream.Ints(1, x, y, (int)Math.Max(0f, MathF.Ceiling(r.Width)), (int)Math.Max(0f, MathF.Ceiling(r.Height)));
    }

    private int SampledId(Texture2D? texture, string sampler, in DrawCommand command)
    {
        var source = texture ?? throw new InvalidOperationException($"Material '{command.Material.Name}' has no texture for sampler '{sampler}'.");
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        if (ReferenceEquals(source, _target))
        {
            throw new InvalidOperationException($"Cannot sample render target '{source.DebugName}' while drawing into it.");
        }

        switch (source)
        {
            case WebGLTexture t:
                t.MarkDrawn(FrameNumber);
                return t.Id;
            case WebGLRenderTarget rt:
                rt.MarkDrawn(FrameNumber);
                return rt.Id;
            default:
                throw new ArgumentException($"Texture '{source.DebugName}' was not created by this device.", nameof(command));
        }
    }

    /// <summary>The inverse transpose, so that uneven scale keeps normals perpendicular to their surfaces.</summary>
    private static Matrix4x4 NormalMatrix(Matrix4x4? world) => world is { } w && Matrix4x4.TryInvert(w, out var inverse) ? inverse.Transposed : Matrix4x4.Identity;

    /// <summary>
    /// The value uniforms that differ from what the program holds: the renderer's own, the material's, zero for the rest
    /// (as a uniform block would be). Objects of one material send little more than where they are.
    /// </summary>
    private void WriteUniforms(WebGLShader shader, in DrawCommand command)
    {
        var s = _stream;
        var values = shader.Values;
        var material = command.Material;
        var same = ReferenceEquals(shader.Holds.Material, material) && shader.Holds.Version == material.Version;
        shader.Holds = (material, material.Version);
        var count = s.Reserve();
        var written = 0;
        Span<float> matrix = stackalloc float[16];

        // The engine's depth range is Vulkan's, 0 to 1. GL's is -1 to 1, and it maps that to the same values in the depth buffer.
        var viewProjection = command.ViewProjection;
        if (command.State.DepthTest || command.State.DepthWrite)
        {
            viewProjection.M20 = (2f * viewProjection.M20) - viewProjection.M30;
            viewProjection.M21 = (2f * viewProjection.M21) - viewProjection.M31;
            viewProjection.M22 = (2f * viewProjection.M22) - viewProjection.M32;
            viewProjection.M23 = (2f * viewProjection.M23) - viewProjection.M33;
        }

        for (var i = 0; i < values.Count; i++)
        {
            if (same && !shader.PerDraw[i])
            {
                continue;
            }

            var uniform = values[i];
            var kind = uniform.Kind!.Value;
            var value = uniform.Name switch
            {
                "uViewProjection" => UniformValue.FromMatrix(viewProjection),
                "uModel" => UniformValue.FromMatrix(command.World ?? Matrix4x4.Identity),
                "uNormalMatrix" => UniformValue.FromMatrix(NormalMatrix(command.World)),
                _ => material.TryGetUniform(uniform.Name, out var v) && v.Kind == kind ? v : default,
            };
            if (shader.Sent[i] is { } sent && sent.IsSame(value))
            {
                continue;
            }

            shader.Sent[i] = value;
            written++;
            s.Ints(uniform.Index, (int)kind);
            switch (kind)
            {
                case UniformKind.Int:
                    s.Int(value.Integer);
                    break;
                case UniformKind.Matrix4x4:
                    var m = value.Matrix;
                    MemoryMarshal.Write(MemoryMarshal.AsBytes(matrix), in m);
                    s.Floats(matrix);
                    break;
                default:
                    var vector = value.Vector;
                    ReadOnlySpan<float> parts = [vector.X, vector.Y, vector.Z, vector.W];
                    s.Floats(parts[..(kind switch { UniformKind.Float => 1, UniformKind.Vector2 => 2, _ => 4 })]);
                    break;
            }
        }

        s.Set(count, written);
    }
}

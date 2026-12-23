// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Silk.NET.OpenGL;

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>One draw call (web/src/webgl/draw.ts): program, blend, depth, cull, vertex layout, scissor, textures, uniforms.</summary>
internal sealed unsafe partial class DesktopGl
{
    /// <summary>Blend modes by number: none, alpha, premultiplied, additive, multiply (src rgb, dst rgb, src a, dst a).</summary>
    private static readonly GLEnum[][] Blends =
    [
        [],
        [GLEnum.SrcAlpha, GLEnum.OneMinusSrcAlpha, GLEnum.One, GLEnum.OneMinusSrcAlpha],
        [GLEnum.One, GLEnum.OneMinusSrcAlpha, GLEnum.One, GLEnum.OneMinusSrcAlpha],
        [GLEnum.SrcAlpha, GLEnum.One, GLEnum.Zero, GLEnum.One],
        [GLEnum.DstColor, GLEnum.Zero, GLEnum.Zero, GLEnum.One],
    ];

    private uint _attributes; // the vertex attributes switched on, a bit each: nearly every draw wants the same

    private void Draw(ref StreamReader s)
    {
        var program = _programs[s.Next()];
        var (blend, flags, cull, topology) = (s.Next(), s.Next(), s.Next(), s.Next());
        gl.UseProgram(program.Handle);
        if (blend == 0)
        {
            gl.Disable(EnableCap.Blend);
        }
        else
        {
            var b = Blends[blend];
            gl.Enable(EnableCap.Blend);
            gl.BlendFuncSeparate(b[0], b[1], b[2], b[3]);
        }

        if ((flags & 1) != 0)
        {
            gl.Enable(EnableCap.DepthTest);
            gl.DepthFunc(DepthFunction.Lequal);
        }
        else
        {
            gl.Disable(EnableCap.DepthTest);
        }

        gl.DepthMask((flags & 2) != 0);
        if (cull == 0)
        {
            gl.Disable(EnableCap.CullFace);
        }
        else
        {
            gl.Enable(EnableCap.CullFace);
            gl.CullFace(cull == 1 ? GLEnum.Back : GLEnum.Front);
        }

        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _buffers.GetValueOrDefault(s.Next()));
        var (stride, elements) = ((uint)s.Next(), s.Next());
        var wanted = 0u;
        for (var i = 0; i < elements; i++)
        {
            var (location, components, type, offset) = ((uint)s.Next(), s.Next(), s.Next(), s.Next());
            wanted |= 1u << (int)location;
            if ((_attributes & (1u << (int)location)) == 0)
            {
                gl.EnableVertexAttribArray(location);
            }

            gl.VertexAttribPointer(location, components, type == 0 ? GLEnum.Float : GLEnum.UnsignedByte, type != 0, stride, (void*)offset);
        }

        for (var off = _attributes & ~wanted; off != 0; off &= off - 1)
        {
            gl.DisableVertexAttribArray((uint)System.Numerics.BitOperations.TrailingZeroCount(off));
        }

        _attributes = wanted;
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _buffers.GetValueOrDefault(s.Next()));
        var (wide, first, count) = (s.Next() != 0, s.Next(), (uint)s.Next());
        if (s.Next() != 0)
        {
            gl.Enable(EnableCap.ScissorTest);
            gl.Scissor(s.Next(), s.Next(), (uint)s.Next(), (uint)s.Next());
        }
        else
        {
            gl.Disable(EnableCap.ScissorTest);
        }

        var samplers = s.Next();
        for (var i = 0; i < samplers; i++)
        {
            var (unit, uniform, texture) = (s.Next(), s.Next(), _textures[s.Next()]);
            gl.ActiveTexture(GLEnum.Texture0 + unit);
            gl.BindTexture(TextureTarget.Texture2D, texture.Handle);
            gl.Uniform1(program.Locations[uniform], unit);
        }

        Uniforms(ref s, program);
        var size = wide ? 4 : 2;
        gl.DrawElements(topology == 0 ? GLEnum.Triangles : GLEnum.Lines, count, wide ? GLEnum.UnsignedInt : GLEnum.UnsignedShort, (void*)(first * size));
    }

    private void Uniforms(ref StreamReader s, GlProgram program)
    {
        var uniforms = s.Next();
        Span<float> matrix = stackalloc float[16];
        for (var i = 0; i < uniforms; i++)
        {
            var location = program.Locations[s.Next()];
            switch (s.Next())
            {
                case 0: gl.Uniform1(location, s.NextF()); break;
                case 1: gl.Uniform1(location, s.Next()); break;
                case 2: gl.Uniform2(location, s.NextF(), s.NextF()); break;
                case 3: gl.Uniform4(location, s.NextF(), s.NextF(), s.NextF(), s.NextF()); break;
                case 4:
                    for (var k = 0; k < 16; k++)
                    {
                        matrix[k] = s.NextF();
                    }

                    fixed (float* m = matrix)
                    {
                        gl.UniformMatrix4(location, 1, false, m);
                    }

                    break;
                default: throw new InvalidOperationException("Unknown uniform kind in the GL stream.");
            }
        }
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-12.

using System.Runtime.InteropServices;
using System.Text;
using Borealise.Engine.Graphics.WebGL;
using Silk.NET.OpenGL;

namespace Borealise.Engine.Graphics.OpenGL;

/// <summary>
/// Runs the WebGL device's command stream on a desktop OpenGL 3.3 core context, or an OpenGL ES 3.0 one on phones
/// (<paramref name="es"/>: shaders stay GLSL ES, as in WebGL 2): the same work as the browser's executor
/// (web/src/webgl), op for op, so all draw alike. The context must be current on the calling thread.
/// </summary>
internal sealed unsafe partial class DesktopGl(GL gl, Action swapBuffers, int width, int height, bool es = false) : IGlExecutor
{
    private readonly Dictionary<int, GlTexture> _textures = [];
    private readonly Dictionary<int, GlTarget> _targets = [];
    private readonly Dictionary<int, uint> _buffers = [];
    private readonly Dictionary<int, GlProgram> _programs = [];
    private uint _vao;
    private GlTarget? _bound;
    private int _width = width, _height = height;

    public bool Desktop => !es;

    public string CreateProgram(int id, string vertex, string fragment)
    {
        uint Stage(GLEnum type, string source, string name)
        {
            var shader = gl.CreateShader(type);
            gl.ShaderSource(shader, source);
            gl.CompileShader(shader);
            gl.GetShader(shader, GLEnum.CompileStatus, out var ok);
            if (ok == 0)
            {
                var log = gl.GetShaderInfoLog(shader);
                gl.DeleteShader(shader);
                throw new ShaderCompilationException("", name, log);
            }

            return shader;
        }

        uint vs = 0, fs = 0;
        try
        {
            vs = Stage(GLEnum.VertexShader, vertex, "vertex");
            fs = Stage(GLEnum.FragmentShader, fragment, "fragment");
        }
        catch (ShaderCompilationException ex)
        {
            gl.DeleteShader(vs);
            return string.Join('\t', "E", ex.Stage, ex.Log);
        }

        var program = gl.CreateProgram();
        gl.AttachShader(program, vs);
        gl.AttachShader(program, fs);
        gl.LinkProgram(program);
        gl.DeleteShader(vs);
        gl.DeleteShader(fs);
        gl.GetProgram(program, GLEnum.LinkStatus, out var linked);
        if (linked == 0)
        {
            var log = gl.GetProgramInfoLog(program);
            gl.DeleteProgram(program);
            return string.Join('\t', "E", "link", log);
        }

        gl.GetProgram(program, GLEnum.ActiveUniforms, out var count);
        var list = new StringBuilder();
        var locations = new int[count];
        for (var i = 0; i < count; i++)
        {
            var name = gl.GetActiveUniform(program, (uint)i, out var size, out UniformType type);
            locations[i] = gl.GetUniformLocation(program, name);
            list.Append(name).Append('\t').Append((int)type).Append('\t').Append(size).Append('\n');
        }

        _programs[id] = new GlProgram(program, locations);
        return list.ToString();
    }

    public void Flush(Span<byte> stream)
    {
        if (_vao == 0)
        {
            _vao = gl.GenVertexArray(); // core profile draws need one; it stays bound
            gl.BindVertexArray(_vao);
        }

        var s = new StreamReader(stream);
        while (!s.Done)
        {
            switch ((WebGLOp)s.Next())
            {
                case WebGLOp.CreateTexture: CreateTexture(ref s); break;
                case WebGLOp.UpdateTexture: UpdateTexture(ref s); break;
                case WebGLOp.ReplaceTexture: ReplaceTexture(ref s); break;
                case WebGLOp.DeleteTexture: DeleteTexture(s.Next()); break;
                case WebGLOp.CreateRenderTarget: CreateTarget(ref s); break;
                case WebGLOp.CreateBuffer: CreateBuffer(ref s); break;
                case WebGLOp.BufferData: BufferData(ref s); break;
                case WebGLOp.DeleteBuffer:
                    var buffer = s.Next();
                    gl.DeleteBuffer(_buffers[buffer]);
                    _buffers.Remove(buffer);
                    break;
                case WebGLOp.DeleteProgram:
                    var program = s.Next();
                    gl.DeleteProgram(_programs[program].Handle);
                    _programs.Remove(program);
                    break;
                case WebGLOp.SetTarget: BindTarget(s.Next()); break;
                case WebGLOp.Viewport: gl.Viewport(s.Next(), s.Next(), (uint)s.Next(), (uint)s.Next()); break;
                case WebGLOp.Clear:
                    gl.Disable(EnableCap.ScissorTest);
                    gl.ClearColor(s.NextF(), s.NextF(), s.NextF(), s.NextF());
                    gl.Clear(ClearBufferMask.ColorBufferBit);
                    break;
                case WebGLOp.ClearDepth:
                    gl.Disable(EnableCap.ScissorTest);
                    gl.DepthMask(true);
                    var depth = s.NextF();
                    if (es)
                    {
                        gl.ClearDepth(depth); // glClearDepthf: ES has no double version
                    }
                    else
                    {
                        gl.ClearDepth((double)depth); // glClearDepth: the float one is GL 4.1
                    }

                    gl.Clear(ClearBufferMask.DepthBufferBit);
                    break;
                case WebGLOp.Draw: Draw(ref s); break;
                case WebGLOp.Resize:
                    (_width, _height) = (s.Next(), s.Next());
                    if (_bound is null)
                    {
                        gl.Viewport(0, 0, (uint)_width, (uint)_height);
                    }

                    break;
                case WebGLOp.CopyColor: CopyTarget(ref s); break;
                case WebGLOp.DeleteRenderTarget: DeleteTarget(s.Next()); break;
                default: throw new InvalidOperationException($"Unknown GL op at word {s.At - 1}.");
            }
        }
    }

    public void ReadPixels(Span<byte> destination, int width, int height)
    {
        var row = width * 4;
        var bottomUp = new byte[row * height];
        fixed (byte* p = bottomUp)
        {
            gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
            gl.ReadPixels(0, 0, (uint)width, (uint)height, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        }

        for (var y = 0; y < height; y++)
        {
            bottomUp.AsSpan((height - 1 - y) * row, row).CopyTo(destination[(y * row)..]);
        }
    }

    public void Present() => swapBuffers();

    /// <summary>Reads the stream: Int32 words, floats as their bits, byte data padded to whole words.</summary>
    private ref struct StreamReader(Span<byte> bytes)
    {
        private readonly Span<byte> _bytes = bytes;
        private readonly Span<int> _words = MemoryMarshal.Cast<byte, int>(bytes);

        public int At { get; private set; }

        public readonly bool Done => At >= _words.Length;

        public int Next() => _words[At++];

        public float NextF() => BitConverter.Int32BitsToSingle(_words[At++]);

        /// <summary>The byte count, then that many bytes; the stream continues at the next whole word.</summary>
        public Span<byte> Data()
        {
            var n = Next();
            var data = _bytes.Slice(At * 4, n);
            At += (n + 3) >> 2;
            return data;
        }
    }

    private sealed record GlTexture(uint Handle, int Width, int Height, int Filter, int Wrap, int Mips);

    private sealed record GlTarget(uint Framebuffer, uint Depth, int Width, int Height);

    private sealed record GlProgram(uint Handle, int[] Locations);
}

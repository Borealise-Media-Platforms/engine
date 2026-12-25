// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Borealise.Engine.Graphics.Materials;
using Borealise.Engine.Graphics.WebGL;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Graphics.Tests;

/// <summary>The browser-free parts of the WebGL backend; drawing itself runs in a browser (docs/platforms/web.md).</summary>
public class WebGLTests
{
    [Fact]
    public void GlslEs_ReplacesVersionAndDropsBindings()
    {
        var es = GlslEs.Translate(BuiltinShaders.Sprite.FragmentGlsl);

        Assert.StartsWith("#version 300 es\nprecision highp float;", es.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("450", es, StringComparison.Ordinal);
        Assert.DoesNotContain("binding", es, StringComparison.Ordinal);
        Assert.Contains("uniform sampler2D uTexture;", es, StringComparison.Ordinal);
    }

    [Fact]
    public void GlslEs_Desktop_Uses330CoreWithoutPrecisions()
    {
        var gl = GlslEs.Translate(BuiltinShaders.Sprite.FragmentGlsl, desktop: true);

        Assert.StartsWith("#version 330 core\n", gl.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("precision", gl, StringComparison.Ordinal);
        Assert.DoesNotContain("binding", gl, StringComparison.Ordinal);
    }

    [Fact]
    public void GlslEs_KeepsLocationsBesideABinding()
    {
        var es = GlslEs.Translate("#version 450 core\nlayout(location = 0, binding = 2) uniform sampler2D a;\nlayout(binding = 1, location = 3) uniform sampler2D b;\nlayout(location = 1) in vec2 c;\n");

        Assert.Contains("layout(location = 0) uniform sampler2D a;", es, StringComparison.Ordinal);
        Assert.Contains("layout(location = 3) uniform sampler2D b;", es, StringComparison.Ordinal);
        Assert.Contains("layout(location = 1) in vec2 c;", es, StringComparison.Ordinal);
    }

    [Fact]
    public void Stream_PadsDataToWholeWordsAndGrows()
    {
        var stream = new WebGLStream();
        stream.Op(WebGLOp.Clear);
        stream.Data([1, 2, 3, 4, 5]);
        stream.Float(1.5f);
        for (var i = 0; i < 20_000; i++)
        {
            stream.Int(i);
        }

        var words = MemoryMarshal.Cast<byte, int>(stream.Bytes);
        Assert.Equal((int)WebGLOp.Clear, words[0]);
        Assert.Equal(5, words[1]);
        Assert.Equal([1, 2, 3, 4, 5, 0, 0, 0], stream.Bytes.Slice(8, 8).ToArray());
        Assert.Equal(1.5f, BitConverter.Int32BitsToSingle(words[4]));
        Assert.Equal(19_999, words[^1]);
        Assert.Equal(5 + 20_000, stream.Count);
    }

    [Fact]
    public void Stream_LetsGoOfABurst_ButKeepsWhatAFrameNeeds()
    {
        var stream = new WebGLStream();
        stream.Data(new byte[8 * 1024 * 1024]);
        Assert.InRange(stream.Capacity, 2 * 1024 * 1024, (2 * 1024 * 1024) + 16);
        stream.Clear();
        Assert.True(stream.Capacity < WebGLStream.KeptWords);

        stream.Data(new byte[400 * 1024]);
        var busy = stream.Capacity;
        stream.Clear();
        Assert.Equal(busy, stream.Capacity); // no new array every frame
    }

    [Fact]
    public void A3DDraw_GetsTheNormalMatrix_AndGLsDepthRange()
    {
        var gl = new RecordingGl();
        using var device = WebGLGraphicsDevice.Create(gl, "test", 64, 64);
        var layout = new VertexLayout(12, [new VertexElement(0, 3, VertexElementType.Float32, 0)]);
        var material = new Material(device.CreateShader(MaterialShaders.Unlit), BlendMode.Opaque, "test");
        var texture = device.CreateTexture(1, 1, new byte[4], SamplerState.PointClamp);
        var vertices = device.CreateStaticVertexBuffer(layout, new byte[36]);
        var indices = device.CreateIndexBuffer((ushort[])[0, 1, 2]);
        var projection = Matrix4x4.PerspectiveZeroToOne(60f, 1f, 0.5f, 100f);
        var world = Matrix4x4.TRS(new Vector3(1f, 2f, 3f), Quaternion.Identity, new Vector3(2f, 1f, 1f));

        Matrix4x4[] Draw(RenderState state, int sent)
        {
            device.Present();
            device.Draw(new DrawCommand(material, texture, vertices, indices, 0, 3, projection, State: state, World: world));
            device.Present();
            Assert.Equal(sent, gl.Last[^((sent * 18) + 1)]);
            return [.. Enumerable.Range(1, sent).Reverse().Select(i => MemoryMarshal.Cast<int, Matrix4x4>(gl.Last.AsSpan(gl.Last.Length - (i * 18) + 2, 16))[0])];
        }

        var flat = Draw(default, 3);
        Assert.Equal(projection, flat[0]); // 2D has no depth to map
        Assert.Equal(world, flat[1]);
        Assert.Equal(0.5f, flat[2].M00, 5); // a surface stretched along x has its normals squeezed along x

        var deep = Draw(RenderState.Opaque3D, 1)[0]; // what the program holds already is not sent again
        Draw(RenderState.Opaque3D, 0);
        foreach (var (z, expected) in new[] { (-0.5f, -1f), (-100f, 1f) })
        {
            var clip = deep * new Vector4(0f, 0f, z, 1f);
            Assert.Equal(expected, clip.Z / clip.W, 3);
        }
    }

    [Fact]
    public void The3DShaders_AvoidWordsOlderGlslKeepsForItself()
    {
        foreach (var source in new[] { MaterialShaders.Standard, MaterialShaders.Unlit, MaterialShaders.ShadowCaster, MaterialShaders.Sky, MaterialShaders.TerrainSplat })
        {
            foreach (var stage in new[] { source.VertexGlsl, source.FragmentGlsl })
            {
                var code = Regex.Replace(stage, "//[^\n]*", "");
                Assert.DoesNotMatch(@"\b(packed|common|partition|active|filter|input|output|sample|half|fixed|superp|noinline|resource|template|this|union|using|namespace|external|interface|hvec\d|dvec\d|gl_InstanceIndex)\b", code);
            }
        }
    }

    /// <summary>Links every program with the three matrices of a mesh, and keeps the last commands.</summary>
    private sealed class RecordingGl : IGlExecutor
    {
        public int[] Last { get; private set; } = [];

        public bool Desktop => true;

        public string CreateProgram(int id, string vertex, string fragment) => "uViewProjection\t35676\t1\nuModel\t35676\t1\nuNormalMatrix\t35676\t1\n";

        public void Flush(Span<byte> stream) => Last = MemoryMarshal.Cast<byte, int>(stream).ToArray();

        public void ReadPixels(Span<byte> destination, int width, int height) => throw new NotSupportedException();

        public void Present()
        {
        }
    }
}

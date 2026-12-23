// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.InteropServices;
using Borealise.Engine.Graphics.WebGL;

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
}

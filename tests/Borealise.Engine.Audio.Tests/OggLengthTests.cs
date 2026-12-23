// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Buffers.Binary;
using Borealise.Engine.Audio;

namespace Borealise.Engine.Audio.Tests;

public class OggLengthTests
{
    /// <summary>A page of <paramref name="bodyBytes"/>, all of it the bytes "OggS" over and over: a body may look like a header.</summary>
    private static byte[] Page(long frames, int bodyBytes, int serial = 7)
    {
        var segments = Enumerable.Repeat((byte)255, bodyBytes / 255).Append((byte)(bodyBytes % 255)).ToArray();
        var page = new byte[27 + segments.Length + bodyBytes];
        "OggS"u8.CopyTo(page);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), frames);
        BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(14), serial);
        page[26] = (byte)segments.Length;
        segments.CopyTo(page, 27);
        for (var i = 0; i < bodyBytes; i++)
        {
            page[27 + segments.Length + i] = "OggS"u8[i % 4];
        }

        return page;
    }

    [Fact]
    public void TheLastPageSaysTheLength_AndTheStreamStaysWhereItWas()
    {
        using var stream = new MemoryStream([.. Page(0, 30), .. Page(48_000, 60_000), .. Page(96_000, 60_000), .. Page(100_123, 300)]);

        Assert.Equal(100_123, OggLength.Of(stream));
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void AnEndThatDoesNotSay_IsLeftToTheDecoder()
    {
        byte[] whole = [.. Page(0, 30), .. Page(48_000, 4000)];

        Assert.Null(OggLength.Of(new MemoryStream(whole[..^10]))); // cut short
        Assert.Null(OggLength.Of(new MemoryStream([.. whole, .. Page(500, 40, serial: 8)]))); // another stream after it
        Assert.Null(OggLength.Of(new MemoryStream([.. whole, .. Page(-1, 40)]))); // no packet ends on the last page
        Assert.Null(OggLength.Of(new MemoryStream(new byte[100])));
        Assert.Null(OggLength.Of(new MemoryStream()));
    }
}

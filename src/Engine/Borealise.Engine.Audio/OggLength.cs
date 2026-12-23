// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Buffers.Binary;

namespace Borealise.Engine.Audio;

/// <summary>How long an Ogg stream is, from its last page: every page says how many frames have ended by it.</summary>
internal static class OggLength
{
    private const int HeaderBytes = 27, MaxPageBytes = HeaderBytes + 255 + (255 * 255);

    /// <summary>The frames in <paramref name="stream"/>, which stays where it was; null when its end does not say (cut short, or several streams in one file).</summary>
    public static long? Of(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            return null;
        }

        var start = stream.Position;
        try
        {
            Span<byte> first = stackalloc byte[HeaderBytes];
            if (stream.ReadAtLeast(first, HeaderBytes, throwOnEndOfStream: false) < HeaderBytes || !IsPage(first))
            {
                return null;
            }

            // The last page starts within one page's length of the end.
            stream.Position = Math.Max(start, stream.Length - MaxPageBytes);
            var tail = new byte[(int)(stream.Length - stream.Position)];
            var read = stream.ReadAtLeast(tail, tail.Length, throwOnEndOfStream: false);
            for (var at = read - HeaderBytes; at >= 0; at--)
            {
                var page = tail.AsSpan(at, HeaderBytes);
                if (IsPage(page) && at + PageBytes(tail.AsSpan(at, read - at)) == read)
                {
                    var frames = BinaryPrimitives.ReadInt64LittleEndian(page[6..]);
                    return page.Slice(14, 4).SequenceEqual(first.Slice(14, 4)) && frames >= 0 ? frames : null; // the same logical stream
                }
            }

            return null;
        }
        finally
        {
            stream.Position = start;
        }
    }

    private static bool IsPage(ReadOnlySpan<byte> header) => header[..4].SequenceEqual("OggS"u8) && header[4] == 0;

    /// <summary>A page's length from its segment table; 0 when the table is cut off.</summary>
    private static int PageBytes(ReadOnlySpan<byte> page)
    {
        int segments = page[26];
        if (page.Length < HeaderBytes + segments)
        {
            return 0;
        }

        var bytes = HeaderBytes + segments;
        foreach (var segment in page.Slice(HeaderBytes, segments))
        {
            bytes += segment;
        }

        return bytes;
    }
}

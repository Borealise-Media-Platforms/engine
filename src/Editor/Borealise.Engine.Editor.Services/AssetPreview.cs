// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>The picture that stands for a file: of an animation its first frame, of a tile set its sheet, of a prefab its first sprite.</summary>
/// <param name="Texture">The texture it is in.</param>
/// <param name="Part">The part of it, in texels from the left top; null: all of it.</param>
/// <param name="Cut">The picture cut out of the texture it shows (<c>sprite/...</c>); null: none.</param>
public sealed record AssetPreview(Guid Texture, Rect? Part, string? Cut = null)
{
    /// <summary>The longest side of a preview kept in memory.</summary>
    public const int Most = 128;

    private const int LargestFile = 4 << 20; // a prefab larger than this is not read for a small picture

    /// <summary>Whether <see cref="Of"/> can find a picture for files of this type.</summary>
    public static bool IsFor(string? type) => type is AssetTypes.Animation or AssetTypes.TileSet or AssetTypes.Prefab;

    /// <summary>Reads a file for its picture; null when it has none or cannot be read. Safe on any thread.</summary>
    public static AssetPreview? Of(string? type, string file)
    {
        try
        {
            if (!IsFor(type) || new FileInfo(file) is not { Exists: true, Length: < LargestFile })
            {
                return null;
            }

            var text = File.ReadAllText(file);
            switch (type)
            {
                case AssetTypes.Animation:
                    var clip = SpriteAnimationClip.Parse(text, file);
                    return new AssetPreview(clip.Texture, clip.FrameRect(0));
                case AssetTypes.TileSet:
                    return TileSet.Parse(text, file).Texture is { IsNone: false } sheet ? new AssetPreview(sheet.Guid, null) : null;
                default:
                    return FirstSprite(JObject.Parse(text));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SerializationException or JsonException or ArgumentException or InvalidCastException or FormatException)
        {
            return null; // the import says what is wrong with it; here it is only a picture less
        }
    }

    private static AssetPreview? FirstSprite(JObject prefab)
    {
        foreach (var data in prefab["gameObjects"]?.SelectMany(o => o["components"] ?? new JArray()).Where(c => c.Value<string>("type") == typeof(SpriteRenderer).FullName).Select(c => c["data"]) ?? [])
        {
            if (AssetRef.TryParse(data?.Value<string>("texture"), out var texture) && !texture.IsNone)
            {
                float Of(string side) => data!["sourceRect"]?.Value<float?>(side) ?? 0f;
                var part = new Rect(Of("x"), Of("y"), Of("width"), Of("height"));
                return new AssetPreview(texture.Guid, part.Width >= 1 && part.Height >= 1 ? part : null, texture.SubAsset);
            }
        }

        return null;
    }

    /// <summary>
    /// Cuts the part out and makes it fit <see cref="Most"/>. A small one keeps its size: the panel draws it larger with hard edges, as pixel
    /// art wants it. The bytes are RGBA, multiplied by their alpha.
    /// </summary>
    public static (int Width, int Height, byte[] Pixels) Small(Image image, Rect? part)
    {
        ArgumentNullException.ThrowIfNull(image);
        var (left, top, width, height) = part is { } p ? ((int)p.X, (int)p.Y, (int)p.Width, (int)p.Height) : (0, 0, image.Width, image.Height);
        (left, top) = (Math.Clamp(left, 0, image.Width - 1), Math.Clamp(top, 0, image.Height - 1));
        (width, height) = (Math.Clamp(width, 1, image.Width - left), Math.Clamp(height, 1, image.Height - top));
        var scale = Math.Min(1.0, (double)Most / Math.Max(width, height));
        var (w, h) = (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
        var pixels = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            var (y0, y1) = Span(y, h, height);
            for (var x = 0; x < w; x++)
            {
                var (x0, x1) = Span(x, w, width);
                long r = 0, g = 0, b = 0, a = 0;
                for (var sy = y0; sy < y1; sy++)
                {
                    var at = ((((top + sy) * image.Width) + left + x0) * 4);
                    for (var sx = x0; sx < x1; sx++, at += 4)
                    {
                        long alpha = image.Pixels[at + 3];
                        (r, g, b, a) = (r + (image.Pixels[at] * alpha), g + (image.Pixels[at + 1] * alpha), b + (image.Pixels[at + 2] * alpha), a + alpha);
                    }
                }

                var count = (long)(y1 - y0) * (x1 - x0);
                var to = ((y * w) + x) * 4;
                (pixels[to], pixels[to + 1], pixels[to + 2], pixels[to + 3]) = ((byte)(r / (count * 255)), (byte)(g / (count * 255)), (byte)(b / (count * 255)), (byte)(a / count));
            }
        }

        return (w, h, pixels);
    }

    private static (int From, int To) Span(int index, int count, int length)
    {
        var from = (int)((long)index * length / count);
        return (from, Math.Max(from + 1, (int)((long)(index + 1) * length / count)));
    }
}

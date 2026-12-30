// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>Text with marks in it (<see cref="RichText"/>), and content that fades out at the edges of a list.</summary>
public sealed partial class UIPainter
{
    private const float Slant = 0.2f, WaveHeight = 0.12f, ShakeWidth = 0.06f;
    private readonly Stack<(Rect Box, float Before, float After, bool Sideways)?> _fades = new();
    private (Rect Box, float Before, float After, bool Sideways)? _fade; // framebuffer pixels

    /// <summary>Until <see cref="PopFade"/> what is drawn fades out towards the first and the last edge of a box, over so many logical pixels.</summary>
    internal void PushFade(Rect logical, float before, float after, bool sideways)
    {
        _fades.Push(_fade);
        _fade = (Transform(Scale(logical)), before * PixelScale * _scale, after * PixelScale * _scale, sideways);
    }

    internal void PopFade() => _fade = _fades.Pop();

    private static float Seen((Rect Box, float Before, float After, bool Sideways) fade, float x, float y)
    {
        var (from, to) = fade.Sideways ? (x - fade.Box.X, fade.Box.X + fade.Box.Width - x) : (y - fade.Box.Y, fade.Box.Y + fade.Box.Height - y);
        return MathF.Min(fade.Before > 0f ? Math.Clamp(from / fade.Before, 0f, 1f) : 1f, fade.After > 0f ? Math.Clamp(to / fade.After, 0f, 1f) : 1f);
    }

    /// <summary>Cuts a piece where a fade begins, since a color goes evenly from corner to corner; false when there is nothing to cut.</summary>
    private bool Faded((Rect Box, float Before, float After, bool Sideways) fade, Texture2D texture, Rect dest, Rect src, Color tl, Color tr, Color br, Color bl, float x0, float y0, float x1, float y1, float coverage)
    {
        var (start, length) = fade.Sideways ? (fade.Box.X, fade.Box.Width) : (fade.Box.Y, fade.Box.Height);
        var (from, to) = fade.Sideways ? (x0, x1) : (y0, y1);
        foreach (var at in (ReadOnlySpan<float>)[start + fade.Before, start + length - fade.After])
        {
            if (at > from + 0.01f && at < to - 0.01f)
            {
                Piece(texture, dest, src, tl, tr, br, bl, x0, y0, fade.Sideways ? at : x1, fade.Sideways ? y1 : at, coverage);
                Piece(texture, dest, src, tl, tr, br, bl, fade.Sideways ? at : x0, fade.Sideways ? y0 : at, x1, y1, coverage);
                return true;
            }
        }

        return false;
    }

    /// <summary>Draws text with marks: every letter in its own color and way, pictures in the line.</summary>
    /// <param name="time">Seconds, for what moves; 0 keeps it still.</param>
    /// <param name="picture">The picture of a name; null: there is none.</param>
    internal void DrawText(TextLayout layout, RichText text, Vector2 logicalTopLeft, Color color, Color accent, double time, Func<string, TexturePart?> picture, int letters = int.MaxValue)
    {
        var origin = new Vector2(MathF.Round(logicalTopLeft.X * PixelScale), MathF.Round(logicalTopLeft.Y * PixelScale));
        var size = layout.Style.Size;
        var glyphs = layout.Glyphs;
        for (var i = 0; i < glyphs.Count; i++)
        {
            var glyph = glyphs[i];
            if (glyph.CharIndex >= letters)
            {
                break;
            }

            var look = text.LookAt(glyph.CharIndex);
            var own = glyph.Size > 0f ? glyph.Size : size;
            var region = _atlas.GetGlyph(glyph.Font, glyph.Glyph, own);
            if (region.IsEmpty)
            {
                continue;
            }

            var by = Moved(look, glyph.CharIndex, own, time);
            var x = origin.X + MathF.Round(glyph.X + by.X) + region.Offset.X;
            var y = origin.Y + MathF.Round(glyph.Baseline + by.Y) + region.Offset.Y;
            var ink = look.Accent ? accent : look.Color is { } painted ? painted with { A = painted.A * color.A } : color;
            var box = new Rect(x, y, region.Size.X, region.Size.Y);
            for (var pass = 0; pass < (look.Bold ? 2 : 1); pass++)
            {
                var at = pass == 0 ? box : box with { X = box.X + Thicker(own) };
                if (look.Italic)
                {
                    Slanted(region, at, origin.Y + glyph.Baseline + by.Y, ink);
                }
                else
                {
                    Quad(region.Page, at, region.Source, ink);
                }
            }
        }

        foreach (var icon in text.Icons)
        {
            if (icon.Index >= letters || picture(icon.Name) is not { } part || part.Rect.Height <= 0f)
            {
                continue;
            }

            var (top, height) = layout.CaretPosition(icon.Index);
            var high = size * icon.Scale;
            var wide = MathF.Min(high * part.Rect.Width / part.Rect.Height, high * RichText.WidestIcon);
            var by = Moved(text.LookAt(icon.Index), icon.Index, high, time);
            var place = new Rect(origin.X + top.X + by.X, origin.Y + top.Y + ((height - high) / 2f) + by.Y, wide, high);
            var source = part.Rect;
            Quad(part.Texture, place, part.Texture.IsFlippedVertically ? new Rect(source.X, part.Texture.Height - source.Y, source.Width, -source.Height) : source, Color.White with { A = color.A });
        }
    }

    /// <summary>How much wider a bold letter is than a plain one, in pixels.</summary>
    internal static float Thicker(float size) => MathF.Max(1f, MathF.Round(size / 22f));

    private static Vector2 Moved(in TextLook look, int index, float size, double time)
    {
        if (time <= 0d || !(look.Wave || look.Shake))
        {
            return Vector2.Zero;
        }

        var by = Vector2.Zero;
        if (look.Wave)
        {
            by.Y += MathF.Sin((float)((time * 6d) - (index * 0.6d))) * size * WaveHeight;
        }

        if (look.Shake)
        {
            var step = (int)(time * 20d); // the same all through a twentieth of a second
            by += new Vector2(Noise(index, step), Noise(index + 911, step)) * size * ShakeWidth;
        }

        return by;
    }

    private static float Noise(int index, int step)
    {
        var n = unchecked((uint)((index * 374761393) + (step * 668265263)));
        n = unchecked((n ^ (n >> 13)) * 1274126177u);
        return ((n ^ (n >> 16)) % 2001 / 1000f) - 1f;
    }

    /// <summary>A letter leaning to the right in rows a pixel high, each moved by its height above the line: so it is clipped as any other.</summary>
    private void Slanted(AtlasRegion region, Rect box, float baseline, Color color)
    {
        var rows = (int)MathF.Ceiling(box.Height);
        for (var row = 0; row < rows; row++)
        {
            var height = MathF.Min(1f, box.Height - row);
            var lean = (baseline - (box.Y + row + (height / 2f))) * Slant;
            var part = region.Source.Height / box.Height;
            Quad(region.Page, new Rect(box.X + lean, box.Y + row, box.Width, height), new Rect(region.Source.X, region.Source.Y + (row * part), region.Source.Width, height * part), color);
        }
    }
}

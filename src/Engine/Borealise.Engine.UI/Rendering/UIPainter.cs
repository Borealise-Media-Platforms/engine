// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Records UI drawing as textured quads in framebuffer pixels: boxes with rounded corners and borders, lines and
/// polylines, images and text. Quads are clipped on the CPU (rectangle and UVs trimmed), so clipping never splits a batch. Solid shapes,
/// corner pieces and glyphs all come from the <see cref="GlyphAtlas"/>, so a typical UI is one texture and one draw.
/// Elements receive logical coordinates; the painter scales them by <see cref="PixelScale"/>.
/// </summary>
public sealed partial class UIPainter
{
    private readonly GlyphAtlas _atlas;
    private readonly List<SpriteVertex> _vertices;
    private readonly List<UIDrawRun> _runs;
    private readonly Stack<(Rect Clip, Rect Round, float Radius)> _clips = new();
    private readonly Stack<float> _opacity = new();
    private readonly Stack<(float Scale, Vector2 Offset)> _transforms = new();
    private Rect _clip;
    private float _alpha = 1f;

    // Visual transform in framebuffer pixels: p' = p * _scale + _offset (element Translate and RenderScale).
    private float _scale = 1f;
    private Vector2 _offset;

    internal UIPainter(GlyphAtlas atlas, float pixelScale, List<SpriteVertex> vertices, List<UIDrawRun> runs, Rect viewport)
    {
        _atlas = atlas;
        PixelScale = pixelScale;
        _vertices = vertices;
        _runs = runs;
        _clip = Scale(viewport);
    }

    /// <summary>Framebuffer pixels per logical pixel.</summary>
    public float PixelScale { get; }

    public GlyphAtlas Atlas => _atlas;

    /// <summary>Restricts drawing to <paramref name="logical"/> (intersected with the current clip) until <see cref="PopClip"/>.</summary>
    public void PushClip(Rect logical)
    {
        _clips.Push((_clip, _round, _roundRadius));
        _clip = LayoutEngine.Intersect(_clip, Transform(Scale(logical)));
    }

    public void PopClip() => (_clip, _round, _roundRadius) = _clips.Pop();

    /// <summary>
    /// Moves and scales everything drawn (and clips pushed) until <see cref="PopTransform"/>: by
    /// <paramref name="logicalOffset"/>, then by <paramref name="scale"/> around <paramref name="logicalPivot"/>.
    /// Composes with the transforms already pushed.
    /// </summary>
    public void PushTransform(Vector2 logicalOffset, float scale, Vector2 logicalPivot)
    {
        _transforms.Push((_scale, _offset));
        var pivot = logicalPivot * PixelScale;
        var own = ((pivot * (1f - scale)) + (logicalOffset * PixelScale), scale);
        _offset = (own.Item1 * _scale) + _offset;
        _scale *= scale;
    }

    public void PopTransform() => (_scale, _offset) = _transforms.Pop();

    /// <summary>Multiplies the alpha of everything drawn until <see cref="PopOpacity"/>.</summary>
    public void PushOpacity(float opacity)
    {
        _opacity.Push(_alpha);
        _alpha *= opacity;
    }

    public void PopOpacity() => _alpha = _opacity.Pop();

    /// <summary>Shadow, background and border of a style.</summary>
    public void DrawBox(Rect bounds, in ResolvedStyle style)
    {
        if (style.Shadow.A > 0f)
        {
            FillRect(new Rect(bounds.X + style.ShadowOffset.X, bounds.Y + style.ShadowOffset.Y, bounds.Width, bounds.Height), style.Shadow, style.CornerRadius);
        }

        if (style.Backdrop)
        {
            FillBackdrop(bounds, style.CornerRadius);
        }

        if (style.BackgroundGradient is { } gradient)
        {
            FillGradient(bounds, gradient, style.CornerRadius);
        }
        else if (style.Background.A > 0f)
        {
            FillRect(bounds, style.Background, style.CornerRadius);
        }

        if (style.BorderWidth > 0f && style.BorderColor.A > 0f)
        {
            StrokeRect(bounds, style.BorderColor, style.BorderWidth, style.CornerRadius);
        }
    }

    public void FillRect(Rect logical, Color color, float cornerRadius = 0f)
    {
        var r = Snap(Scale(logical));
        var radius = CornerPixels(r, cornerRadius);
        if (radius <= 0)
        {
            Solid(r, color);
            return;
        }

        Corners(r, radius, Circle(DiscPixels(radius), 0), color);
        Solid(new Rect(r.X + radius, r.Y, r.Width - (2 * radius), r.Height), color);
        Solid(new Rect(r.X, r.Y + radius, radius, r.Height - (2 * radius)), color);
        Solid(new Rect(r.X + r.Width - radius, r.Y + radius, radius, r.Height - (2 * radius)), color);
    }

    public void StrokeRect(Rect logical, Color color, float width, float cornerRadius = 0f)
    {
        var r = Snap(Scale(logical));
        var t = Math.Max(1, (int)MathF.Round(width * PixelScale));
        var radius = CornerPixels(r, cornerRadius);
        if (radius < t)
        {
            Solid(new Rect(r.X, r.Y, r.Width, t), color);
            Solid(new Rect(r.X, r.Y + r.Height - t, r.Width, t), color);
            Solid(new Rect(r.X, r.Y + t, t, r.Height - (2 * t)), color);
            Solid(new Rect(r.X + r.Width - t, r.Y + t, t, r.Height - (2 * t)), color);
            return;
        }

        Corners(r, radius, Circle(radius, t), color);
        Solid(new Rect(r.X + radius, r.Y, r.Width - (2 * radius), t), color);
        Solid(new Rect(r.X + radius, r.Y + r.Height - t, r.Width - (2 * radius), t), color);
        Solid(new Rect(r.X, r.Y + radius, t, r.Height - (2 * radius)), color);
        Solid(new Rect(r.X + r.Width - t, r.Y + radius, t, r.Height - (2 * radius)), color);
    }

    /// <summary>
    /// Draws a texture into <paramref name="logical"/>; <paramref name="source"/> in texels (top-left origin), null for
    /// all. A <paramref name="cornerRadius"/> rounds it, cut in strips as <see cref="FillBackdrop"/> is (no
    /// anti-aliasing on the curve).
    /// </summary>
    public void DrawImage(Texture2D texture, Rect logical, Color tint, Rect? source = null, float cornerRadius = 0f)
    {
        ArgumentNullException.ThrowIfNull(texture);
        var src = source ?? new Rect(0, 0, texture.Width, texture.Height);
        if (texture.IsFlippedVertically)
        {
            src = new Rect(src.X, texture.Height - src.Y, src.Width, -src.Height);
        }

        var r = Scale(logical);
        var radius = MathF.Max(0f, MathF.Min(MathF.Round(cornerRadius * PixelScale), MathF.Floor(MathF.Min(r.Width, r.Height) / 2f)));
        if (radius <= 0f || r.Width <= 0f || r.Height <= 0f)
        {
            Quad(texture, r, src, tint);
            return;
        }

        void Piece(float x0, float y0, float x1, float y1) => Quad(texture, new Rect(x0, y0, x1 - x0, y1 - y0),
            new Rect(src.X + ((x0 - r.X) / r.Width * src.Width), src.Y + ((y0 - r.Y) / r.Height * src.Height),
                (x1 - x0) / r.Width * src.Width, (y1 - y0) / r.Height * src.Height), tint);

        var (right, bottom) = (r.X + r.Width, r.Y + r.Height);
        Piece(r.X, r.Y + radius, right, bottom - radius);
        const float Step = 1f;
        for (var y = 0f; y < radius; y += Step)
        {
            var h = MathF.Min(Step, radius - y);
            var dy = radius - (y + (h / 2f));
            var inset = radius - MathF.Sqrt(MathF.Max(0f, (radius * radius) - (dy * dy)));
            Piece(r.X + inset, r.Y + y, right - inset, r.Y + y + h);
            Piece(r.X + inset, bottom - y - h, right - inset, bottom - y);
        }
    }

    /// <summary>
    /// Draws a texture tinted <paramref name="left"/> at its left edge and <paramref name="right"/> at its right, blended
    /// smoothly across it (a picture fading out sideways: the same color, alpha down to 0).
    /// </summary>
    public void DrawImage(Texture2D texture, Rect logical, Color left, Color right, Rect? source = null)
    {
        ArgumentNullException.ThrowIfNull(texture);
        var src = source ?? new Rect(0, 0, texture.Width, texture.Height);
        if (texture.IsFlippedVertically)
        {
            src = new Rect(src.X, texture.Height - src.Y, src.Width, -src.Height);
        }

        Quad(texture, Scale(logical), src, left, right, right, left);
    }

    /// <summary>
    /// Draws a texture nine-sliced into <paramref name="logical"/> (<see cref="NineSlice"/>): <paramref name="slice"/>
    /// is the frame in texels, <paramref name="scale"/> logical pixels per texel of the frame.
    /// </summary>
    public void DrawNineSlice(Texture2D texture, Rect logical, Thickness slice, float scale, Color tint)
    {
        ArgumentNullException.ThrowIfNull(texture);
        DrawNineSlice(TexturePart.Whole(texture), logical, slice, scale, tint);
    }

    /// <summary>The same for a picture that may be cut out of a texture; without a <paramref name="slice"/> its own border is used.</summary>
    public void DrawNineSlice(in TexturePart picture, Rect logical, Thickness slice, float scale, Color tint)
    {
        var frame = slice == default ? new Thickness(picture.Border.X, picture.Border.Y, picture.Border.Z, picture.Border.W) : slice;
        Span<AxisPiece> across = stackalloc AxisPiece[3], down = stackalloc AxisPiece[3]; // no list for every frame that is drawn
        across = across[..SliceAxis.Cut(across, logical.Width, picture.Rect.Width, frame.Left, frame.Right, scale)];
        down = down[..SliceAxis.Cut(down, logical.Height, picture.Rect.Height, frame.Top, frame.Bottom, scale)];
        foreach (var y in down)
        {
            foreach (var x in across)
            {
                var (dest, source) = NineSlice.Piece(logical, x, y);
                DrawImage(picture.Texture, dest, tint, picture.Source(source));
            }
        }
    }

    /// <summary>Draws text laid out at this painter's pixel scale (see <see cref="TextBlock"/>) with its top-left at <paramref name="logicalTopLeft"/>.</summary>
    public void DrawText(TextLayout layout, Vector2 logicalTopLeft, Color color)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var origin = new Vector2(MathF.Round(logicalTopLeft.X * PixelScale), MathF.Round(logicalTopLeft.Y * PixelScale));
        var glyphs = layout.Glyphs;
        for (var i = 0; i < glyphs.Count; i++) // indexed: no enumerator per text per repaint
        {
            var glyph = glyphs[i];
            var region = _atlas.GetGlyph(glyph.Font, glyph.Glyph, glyph.Size > 0f ? glyph.Size : layout.Style.Size);
            if (region.IsEmpty)
            {
                continue;
            }

            var x = origin.X + MathF.Round(glyph.X) + region.Offset.X;
            var y = origin.Y + MathF.Round(glyph.Baseline) + region.Offset.Y;
            Quad(region.Page, new Rect(x, y, region.Size.X, region.Size.Y), region.Source, color);
        }
    }

    /// <summary>A solid rectangle in logical coordinates, without rounding (selections, carets).</summary>
    public void FillSolid(Rect logical, Color color) => Solid(Scale(logical), color);

    internal Rect Scale(Rect r) => new(r.X * PixelScale, r.Y * PixelScale, r.Width * PixelScale, r.Height * PixelScale);

    private static Rect Snap(Rect r)
    {
        var x0 = MathF.Round(r.X);
        var y0 = MathF.Round(r.Y);
        return new Rect(x0, y0, MathF.Round(r.X + r.Width) - x0, MathF.Round(r.Y + r.Height) - y0);
    }

    private void Solid(Rect r, Color color)
    {
        if (r.Width > 0 && r.Height > 0)
        {
            var white = _atlas.White;
            Quad(white.Page, r, white.Source, color);
        }
    }

    private void Corners(Rect r, int radius, AtlasRegion circle, Color color)
    {
        var s = circle.Source;
        var q = s.Width / 2f; // a quarter of the image, which a large disc stretches (DiscPixels)
        Quad(circle.Page, new Rect(r.X, r.Y, radius, radius), new Rect(s.X, s.Y, q, q), color);
        Quad(circle.Page, new Rect(r.X + r.Width - radius, r.Y, radius, radius), new Rect(s.X + q, s.Y, q, q), color);
        Quad(circle.Page, new Rect(r.X, r.Y + r.Height - radius, radius, radius), new Rect(s.X, s.Y + q, q, q), color);
        Quad(circle.Page, new Rect(r.X + r.Width - radius, r.Y + r.Height - radius, radius, radius), new Rect(s.X + q, s.Y + q, q, q), color);
    }

    /// <summary>Largest corner in pixels: its disc must fit an atlas page (a pill 1000 pixels tall gets 256-pixel corners).</summary>
    private const int MaxCornerPixels = 256;

    /// <summary>A corner radius in pixels: at most half the rectangle's shorter side and <see cref="MaxCornerPixels"/>.</summary>
    private int CornerPixels(Rect r, float cornerRadius) =>
        (int)MathF.Max(0f, MathF.Min(MathF.Min(MathF.Round(cornerRadius * PixelScale), MathF.Floor(MathF.Min(r.Width, r.Height) / 2f)), MaxCornerPixels));

    /// <summary>
    /// The disc image a corner radius is drawn from: its own up to 48 pixels, above that one of two, stretched. A button's
    /// ripple grows through a different radius every frame, and an image for each filled atlas pages within one press.
    /// </summary>
    internal static int DiscPixels(int radius) => radius <= 48 ? radius : radius <= 96 ? 64 : 128;

    /// <summary>An anti-aliased disc (thickness 0) or ring of a pixel radius, generated once into the atlas.</summary>
    private AtlasRegion Circle(int radius, int thickness)
    {
        var key = ((long)radius << 16) | (uint)thickness;
        return _atlas.TryGetImage(key, out var region) ? region : DrawCircle(key, radius, thickness);
    }

    private AtlasRegion DrawCircle(long key, int radius, int thickness) =>
        _atlas.GetImage(key, 2 * radius, 2 * radius, (pixels, stride) =>
        {
            for (var y = 0; y < 2 * radius; y++)
            {
                for (var x = 0; x < 2 * radius; x++)
                {
                    var dx = x + 0.5f - radius;
                    var dy = y + 0.5f - radius;
                    var d = MathF.Sqrt((dx * dx) + (dy * dy));
                    var alpha = Math.Clamp(radius - d + 0.5f, 0f, 1f);
                    if (thickness > 0)
                    {
                        alpha *= Math.Clamp(d - (radius - thickness) + 0.5f, 0f, 1f);
                    }

                    var o = (y * stride) + (x * 4);
                    pixels[o] = pixels[o + 1] = pixels[o + 2] = 255;
                    pixels[o + 3] = (byte)(alpha * 255f);
                }
            }
        });

    /// <summary>Appends a quad, clipped to the current clip (trimming its texture coordinates to match).</summary>
    private Rect Transform(Rect r) => _scale == 1f && _offset == Vector2.Zero
        ? r
        : new Rect((r.X * _scale) + _offset.X, (r.Y * _scale) + _offset.Y, r.Width * _scale, r.Height * _scale);

    private void Quad(Texture2D texture, Rect dest, Rect src, Color color) => Quad(texture, dest, src, color, color, color, color);

    /// <summary>A quad with a color per corner (top-left, top-right, bottom-right, bottom-left), blended across it.</summary>
    private void Quad(Texture2D texture, Rect dest, Rect src, Color tl, Color tr, Color br, Color bl)
    {
        dest = Transform(dest);
        var x0 = MathF.Max(dest.X, _clip.X);
        var y0 = MathF.Max(dest.Y, _clip.Y);
        var x1 = MathF.Min(dest.X + dest.Width, _clip.X + _clip.Width);
        var y1 = MathF.Min(dest.Y + dest.Height, _clip.Y + _clip.Height);
        if (x1 <= x0 || y1 <= y0 || dest.Width <= 0 || dest.Height <= 0)
        {
            return;
        }

        Clipped(texture, dest, src, tl, tr, br, bl, x0, y0, x1, y1);
    }

    /// <summary>
    /// Appends the part <paramref name="x0"/>..<paramref name="y1"/> (framebuffer pixels, inside the clip) of a quad
    /// placed at <paramref name="dest"/>, its alpha times <paramref name="coverage"/> (a pixel a rounded clip half cuts).
    /// </summary>
    private void Piece(Texture2D texture, Rect dest, Rect src, Color tl, Color tr, Color br, Color bl, float x0, float y0, float x1, float y1, float coverage)
    {
        if (_fade is { } fade && Faded(fade, texture, dest, src, tl, tr, br, bl, x0, y0, x1, y1, coverage))
        {
            return;
        }

        var alpha = _alpha * coverage;
        float U(float x) => (src.X + ((x - dest.X) / dest.Width * src.Width)) / texture.Width;
        float V(float y) => (src.Y + ((y - dest.Y) / dest.Height * src.Height)) / texture.Height;
        var solid = tl == tr && tl == br && tl == bl ? new Color(tl.R, tl.G, tl.B, tl.A * alpha).ToRgba32() : 0u; // glyphs and boxes skip the blend
        uint At(float x, float y)
        {
            if (_fade is { } edge && Seen(edge, x, y) is var seen and < 1f)
            {
                var (ax, ay) = ((x - dest.X) / dest.Width, (y - dest.Y) / dest.Height);
                var m = Color.Lerp(Color.Lerp(tl, tr, ax), Color.Lerp(bl, br, ax), ay);
                return new Color(m.R, m.G, m.B, m.A * alpha * seen).ToRgba32();
            }

            if (solid != 0u)
            {
                return solid;
            }

            var (fx, fy) = ((x - dest.X) / dest.Width, (y - dest.Y) / dest.Height); // clipping trims the blend too
            var c = Color.Lerp(Color.Lerp(tl, tr, fx), Color.Lerp(bl, br, fx), fy);
            return new Color(c.R, c.G, c.B, c.A * alpha).ToRgba32();
        }

        _vertices.Add(new SpriteVertex(new Vector2(x0, y0), new Vector2(U(x0), V(y0)), At(x0, y0)));
        _vertices.Add(new SpriteVertex(new Vector2(x1, y0), new Vector2(U(x1), V(y0)), At(x1, y0)));
        _vertices.Add(new SpriteVertex(new Vector2(x1, y1), new Vector2(U(x1), V(y1)), At(x1, y1)));
        _vertices.Add(new SpriteVertex(new Vector2(x0, y1), new Vector2(U(x0), V(y1)), At(x0, y1)));
        if (_runs.Count > 0 && ReferenceEquals(_runs[^1].Texture, texture))
        {
            _runs[^1] = _runs[^1] with { Quads = _runs[^1].Quads + 1 };
        }
        else
        {
            _runs.Add(new UIDrawRun(texture, (_vertices.Count / 4) - 1, 1));
        }
    }
}

/// <summary>Consecutive quads with one texture.</summary>
internal readonly record struct UIDrawRun(Texture2D Texture, int FirstQuad, int Quads);

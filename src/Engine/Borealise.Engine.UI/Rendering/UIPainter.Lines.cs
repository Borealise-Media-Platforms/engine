// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Lines: a segment or a polyline (a curve sampled into points) as a thin quad, so a graph can be drawn smoothly instead
/// of stacking pixel columns. Each segment is trimmed to the current clip first and joins are butt joints (a polyline's
/// corners may show a notch at sharp angles: use enough points).
/// </summary>
public sealed partial class UIPainter
{
    /// <summary>A straight line <paramref name="width"/> logical pixels wide, with flat ends.</summary>
    public void Line(Vector2 from, Vector2 to, float width, Color color) => Segment(from, to, width, color);

    /// <summary>The segments between <paramref name="points"/>, each the same width and colour (a curve, when the points
    /// come off a function).</summary>
    public void Polyline(ReadOnlySpan<Vector2> points, float width, Color color)
    {
        for (var i = 1; i < points.Length; i++)
        {
            Segment(points[i - 1], points[i], width, color);
        }
    }

    private void Segment(Vector2 from, Vector2 to, float width, Color color)
    {
        var a = Transformed(from);
        var b = Transformed(to);
        if (!ClipSegment(ref a, ref b))
        {
            return;
        }

        var d = b - a;
        var length = MathF.Sqrt((d.X * d.X) + (d.Y * d.Y));
        if (length < 0.01f)
        {
            return;
        }

        var half = MathF.Max(0.5f, width * PixelScale * 0.5f);
        var normal = new Vector2(-d.Y * half / length, d.X * half / length);
        AppendQuad(a - normal, b - normal, b + normal, a + normal, color);
    }

    private Vector2 Transformed(Vector2 point) => new((point.X * _scale) + _offset.X, (point.Y * _scale) + _offset.Y);

    /// <summary>Liang–Barsky: trims <paramref name="a"/> and <paramref name="b"/> to the clip; false when entirely outside.</summary>
    private bool ClipSegment(ref Vector2 a, ref Vector2 b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var (t0, t1) = (0f, 1f);
        if (!ClipEdge(-dx, a.X - _clip.X, ref t0, ref t1) || !ClipEdge(dx, _clip.X + _clip.Width - a.X, ref t0, ref t1)
            || !ClipEdge(-dy, a.Y - _clip.Y, ref t0, ref t1) || !ClipEdge(dy, _clip.Y + _clip.Height - a.Y, ref t0, ref t1))
        {
            return false;
        }

        var start = a;
        b = a + new Vector2(dx * t1, dy * t1);
        a = start + new Vector2(dx * t0, dy * t0);
        return true;
    }

    private static bool ClipEdge(float p, float q, ref float t0, ref float t1)
    {
        if (MathF.Abs(p) < 1e-6f)
        {
            return q >= 0f; // parallel and inside
        }

        var r = q / p;
        if (p < 0f)
        {
            if (r > t1)
            {
                return false;
            }

            t0 = MathF.Max(t0, r);
        }
        else
        {
            if (r < t0)
            {
                return false;
            }

            t1 = MathF.Min(t1, r);
        }

        return true;
    }

    /// <summary>Appends one quad (the atlas's white pixel, one colour) as the renderer's four vertices per quad.</summary>
    private void AppendQuad(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color color)
    {
        var alpha = _alpha * color.A;
        if (alpha <= 0f)
        {
            return;
        }

        var white = _atlas.White;
        var texture = white.Page;
        var source = white.Source;
        float U(float x) => (source.X + (x * source.Width)) / texture.Width;
        float V(float y) => (source.Y + (y * source.Height)) / texture.Height;
        var rgba = new Color(color.R, color.G, color.B, alpha).ToRgba32();
        _vertices.Add(new SpriteVertex(p0, new Vector2(U(0f), V(0f)), rgba));
        _vertices.Add(new SpriteVertex(p1, new Vector2(U(1f), V(0f)), rgba));
        _vertices.Add(new SpriteVertex(p2, new Vector2(U(1f), V(1f)), rgba));
        _vertices.Add(new SpriteVertex(p3, new Vector2(U(0f), V(1f)), rgba));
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

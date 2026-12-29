// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.CompilerServices;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Draws UI contexts through <see cref="IGraphicsDevice"/> (the Vulkan backend in practice) with the sprite shader and
/// alpha blending, after the game scene. Each context's quads are cached and rebuilt only when it changed (layout,
/// state, text) or the atlas was reset; every frame the cached vertices are streamed and drawn in runs of one texture
/// (normally a single run: the atlas page). Owns the <see cref="GlyphAtlas"/> shared by all UI text and shapes.
/// </summary>
public sealed class UIRenderer : IDisposable
{
    private const int QuadsPerDraw = 16384; // 65 536 vertices: the 16-bit index limit
    private readonly IGraphicsDevice _device;
    private readonly Material _material;
    private readonly VertexBuffer _vertices;
    private readonly IndexBuffer _indices;
    private readonly ConditionalWeakTable<UIContext, Mesh> _meshes = [];
    private readonly UIBackdrop _backdrop = new();
    private readonly List<Mesh> _sinceCapture = [];
    private bool _inFrame;
    private bool _captured;

    public UIRenderer(IGraphicsDevice device, Material material)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(material);
        _device = device;
        _material = material;
        Atlas = new GlyphAtlas(device);
        _vertices = device.CreateVertexBuffer(SpriteVertex.Layout, QuadsPerDraw * 4, "UI.Vertices");
        var indices = new ushort[QuadsPerDraw * 6];
        for (var q = 0; q < QuadsPerDraw; q++)
        {
            var v = (ushort)(q * 4);
            indices.AsSpan(q * 6, 6).SetValues(v, (ushort)(v + 1), (ushort)(v + 2), (ushort)(v + 2), (ushort)(v + 3), v);
        }

        _indices = device.CreateIndexBuffer(indices, "UI.Indices");
    }

    public GlyphAtlas Atlas { get; }

    /// <summary>
    /// Until <see cref="EndFrame"/>, contexts are drawn one after another over the same picture, with nothing else in
    /// between: glass then blurs the screen again only when something was drawn under it since the last time. Without
    /// this every context with glass copies the whole screen.
    /// </summary>
    internal void BeginFrame() => (_inFrame, _captured) = (true, false);

    internal void EndFrame()
    {
        (_inFrame, _captured) = (false, false);
        _sinceCapture.Clear();
    }

    /// <summary>Draws one context into the current render target, whose size is <paramref name="framebufferWidth"/> x <paramref name="framebufferHeight"/>.</summary>
    public void Render(UIContext context, int framebufferWidth, int framebufferHeight)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Visible || framebufferWidth <= 0 || framebufferHeight <= 0)
        {
            return;
        }

        context.LayoutIfDirty();
        var mesh = _meshes.GetOrCreateValue(context);
        var pixelScale = context.Scale * context.FramebufferScale;
        if (_device.CanCopyColor)
        {
            _backdrop.Resize(_device, framebufferWidth, framebufferHeight);
        }

        var backdrop = _device.CanCopyColor ? _backdrop.Result : null;
        if (context.VisualDirty || mesh.Generation != Atlas.Generation || mesh.PixelScale != pixelScale || !ReferenceEquals(mesh.Backdrop, backdrop))
        {
            Rebuild(context, mesh, pixelScale, backdrop);
        }

        if (mesh.Glass.Count > 0 && backdrop is not null && !(_captured && _sinceCapture.TrueForAll(m => !m.Reaches(mesh.Glass))))
        {
            _backdrop.Capture(_device); // what lies under this context now: the world and the contexts drawn before it
            _captured = _inFrame;
            _sinceCapture.Clear();
        }

        if (_captured && mesh.Quads > 0)
        {
            _sinceCapture.Add(mesh);
        }

        Atlas.Flush();
        var stats = context.Statistics;
        stats.DrawCalls = 0;
        stats.TextureSwitches = 0;
        _device.SetViewport(0, 0, framebufferWidth, framebufferHeight);
        var projection = Matrix4x4.OrthoZeroToOne(0f, framebufferWidth, framebufferHeight, 0f, -1f, 1f);
        Texture2D? last = null;
        for (var start = 0; start < mesh.Quads; start += QuadsPerDraw)
        {
            var count = Math.Min(QuadsPerDraw, mesh.Quads - start);
            _vertices.SetData<SpriteVertex>(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mesh.Vertices).Slice(start * 4, count * 4));
            foreach (var run in mesh.Runs)
            {
                var first = Math.Max(run.FirstQuad, start);
                var end = Math.Min(run.FirstQuad + run.Quads, start + count);
                if (end <= first)
                {
                    continue;
                }

                if (!ReferenceEquals(last, run.Texture))
                {
                    stats.TextureSwitches += last is null ? 0 : 1;
                    last = run.Texture;
                }

                var command = new DrawCommand(_material, run.Texture, _vertices, _indices, (first - start) * 6, (end - first) * 6, projection);
                _device.Draw(in command);
                stats.DrawCalls++;
            }
        }
    }

    public void Dispose()
    {
        _vertices.Dispose();
        _indices.Dispose();
        _backdrop.Dispose();
        Atlas.Dispose();
    }

    private void Rebuild(UIContext context, Mesh mesh, float pixelScale, Texture2D? backdrop)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            mesh.Vertices.Clear();
            mesh.Runs.Clear();
            mesh.Glass.Clear();
            var generation = Atlas.Generation;
            var painter = new UIPainter(Atlas, pixelScale, mesh.Vertices, mesh.Runs, new Rect(0, 0, context.Size.X, context.Size.Y))
            {
                Backdrop = backdrop,
                BackdropScale = _backdrop.Scale,
                BackdropAreas = mesh.Glass,
            };
            var visible = 0;
            Paint(context.Root, painter, ref visible);
            Paint(context.Overlay, painter, ref visible);
            if (Atlas.Generation == generation)
            {
                (mesh.Generation, mesh.PixelScale, mesh.Backdrop) = (generation, pixelScale, backdrop);
                context.Statistics.VisibleElements = visible;
                break; // otherwise the atlas was cleared while painting: quads point at old pages, paint again
            }
        }

        context.VisualDirty = false;
        context.Statistics.GeometryRebuilds++;
        context.Statistics.Quads = mesh.Quads;
    }

    private static void Paint(UIElement element, UIPainter painter, ref int visible)
    {
        if (!element.Visible)
        {
            return;
        }

        visible++;
        var style = element.ResolveStyle();
        painter.PushOpacity(style.Opacity);
        var transformed = element.Translate != Vector2.Zero || element.RenderScale != 1f;
        if (transformed)
        {
            // The element's own clip comes from its parent and stays put; what it draws and clips moves with it.
            painter.PushClip(element.PaintClip, element.PaintRound.Box, element.PaintRound.Radius);
            painter.PushTransform(element.Translate, element.RenderScale, element.Bounds.Center);
        }

        // Its own clip was pushed before the transform when moved: pushing it again here would move it along and cut
        // off what slides in (a marquee's tail). Children's clips move with it.
        PushOwnClip(element, painter, transformed);
        element.Paint(painter, style);
        PopOwnClip(painter, transformed);
        var fades = element is Widgets.ScrollView view ? view.Fades : default;
        if (fades != default)
        {
            painter.PushFade(element.ContentBounds, fades.Before, fades.After, ((Widgets.ScrollView)element).Horizontal);
        }

        var children = element.ChildrenInDrawOrder();
        for (var i = 0; i < children.Count; i++) // indexed: no enumerator per element per frame
        {
            Paint(children[i], painter, ref visible);
        }

        if (element is Widgets.DataList list)
        {
            PaintSamples(list, painter, ref visible);
        }

        if (fades != default)
        {
            painter.PopFade();
        }

        PushOwnClip(element, painter, transformed);
        element.PaintOver(painter, style);
        if (element.Context is { TakesGamepad: true, FocusVisible: true } context && context.Focused == element)
        {
            var box = element.Bounds; // a style of the game's own may not show which one is chosen
            painter.StrokeRect(new Rect(box.X - 4f, box.Y - 4f, box.Width + 8f, box.Height + 8f), style.Accent, 2f, style.CornerRadius + 4f);
        }

        PopOwnClip(painter, transformed);
        if (transformed)
        {
            painter.PopTransform();
            painter.PopClip();
        }

        painter.PopOpacity();
    }

    /// <summary>In the editor a list made from data shows its row a few times more, faint: how the next ones will stand.</summary>
    private static void PaintSamples(Widgets.DataList list, UIPainter painter, ref int visible)
    {
        if (list.Sample is not { } row)
        {
            return;
        }

        painter.PushClip(list.ChildClip);
        painter.PushOpacity(0.45f);
        foreach (var by in list.SamplePlaces())
        {
            painter.PushTransform(by, 1f, Vector2.Zero);
            Paint(row, painter, ref visible);
            painter.PopTransform();
        }

        painter.PopOpacity();
        painter.PopClip();
    }

    private static void PushOwnClip(UIElement element, UIPainter painter, bool transformed)
    {
        if (!transformed)
        {
            painter.PushClip(element.PaintClip, element.PaintRound.Box, element.PaintRound.Radius);
        }
    }

    private static void PopOwnClip(UIPainter painter, bool transformed)
    {
        if (!transformed)
        {
            painter.PopClip();
        }
    }

    private sealed class Mesh
    {
        public List<SpriteVertex> Vertices { get; } = [];

        public List<UIDrawRun> Runs { get; } = [];

        public int Generation { get; set; } = -1;

        public float PixelScale { get; set; }

        public Texture2D? Backdrop { get; set; }

        /// <summary>The boxes of frosted glass.</summary>
        public List<Rect> Glass { get; } = [];

        public int Quads => Vertices.Count / 4;

        /// <summary>Whether any quad lies under one of <paramref name="glass"/>, or so near that its blur takes it in.</summary>
        public bool Reaches(List<Rect> glass)
        {
            const float Blur = 2 << UIBackdrop.Steps; // two texels of the blurred picture
            var vertices = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Vertices);
            foreach (var box in glass)
            {
                var (left, top, right, bottom) = (box.X - Blur, box.Y - Blur, box.X + box.Width + Blur, box.Y + box.Height + Blur);
                for (var i = 0; i + 3 < vertices.Length; i += 4)
                {
                    var (a, b, c, d) = (vertices[i].Position, vertices[i + 1].Position, vertices[i + 2].Position, vertices[i + 3].Position); // a line's quad is slanted
                    if (MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X)) < right && MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X)) > left
                        && MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y)) < bottom && MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y)) > top)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}

internal static class SpanFill
{
    public static void SetValues(this Span<ushort> span, params ReadOnlySpan<ushort> values) => values.CopyTo(span);
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Graphics;

/// <summary>Where a sprite is among those of the same depth, in a batch sorted back to front.</summary>
/// <param name="Y">Lower is drawn over higher.</param>
/// <param name="Tie">Then this decides, higher over lower; the same for all parts of a thing nothing may get between. 0: as it was drawn.</param>
/// <param name="Inner">Then this, among those parts.</param>
public readonly record struct SpritePlace(float Y, int Tie, int Inner);

/// <summary>
/// Collects textured quads between <see cref="Begin"/> and <see cref="End"/>, sorts them, and submits
/// as few draw calls as the sort mode allows. Consecutive sprites sharing a texture and material become one draw.
/// Vertex data is uploaded once per chunk of <see cref="MaxSpritesPerChunk"/> sprites.
/// </summary>
public sealed class SpriteBatch : IDisposable
{
    public const int MaxSpritesPerChunk = 2048;

    private readonly IGraphicsDevice _device;
    private readonly Material _defaultMaterial;
    private readonly VertexBuffer _vertexBuffer;
    private readonly IndexBuffer _indexBuffer;
    private readonly SpriteVertex[] _chunkVertices = new SpriteVertex[MaxSpritesPerChunk * 4];
    private readonly Dictionary<Texture2D, int> _textureOrder = new(ReferenceEqualityComparer.Instance);

    private SpriteItem[] _items = new SpriteItem[256];
    private int[] _order = new int[256];
    private int _count;
    private bool _active;
    private SpriteSortMode _sortMode;
    private Material _material;
    private Matrix4x4 _viewProjection;

    public SpriteBatch(IGraphicsDevice device, Material defaultMaterial)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(defaultMaterial);
        _device = device;
        _defaultMaterial = defaultMaterial;
        _material = defaultMaterial;
        _vertexBuffer = device.CreateVertexBuffer(SpriteVertex.Layout, MaxSpritesPerChunk * 4, "SpriteBatch.Vertices");
        _indexBuffer = device.CreateIndexBuffer(CreateQuadIndices(MaxSpritesPerChunk), "SpriteBatch.Indices");
        WhitePixel = device.CreateTexture(1, 1, [255, 255, 255, 255], SamplerState.PointClamp, "SpriteBatch.WhitePixel");
    }

    /// <summary>1x1 white texture for untextured shapes and debug primitives.</summary>
    public Texture2D WhitePixel { get; }

    public bool IsActive => _active;

    /// <summary>Totals since the last <see cref="ResetStats"/>.</summary>
    public int SpriteCount { get; private set; }

    public int DrawCallCount { get; private set; }

    private int _ties;

    /// <summary>The next <see cref="SpritePlace.Tie"/>: over everything that has one so far. A sprite drawn without a place takes one by itself.</summary>
    public int NextTie() => ++_ties;

    public void ResetStats()
    {
        SpriteCount = 0;
        DrawCallCount = 0;
    }

    public void Begin(Matrix4x4 viewProjection, SpriteSortMode sortMode = SpriteSortMode.Deferred, Material? material = null)
    {
        if (_active)
        {
            throw new InvalidOperationException("Begin called twice without End.");
        }

        _active = true;
        _viewProjection = viewProjection;
        _sortMode = sortMode;
        _material = material ?? _defaultMaterial;
        _count = 0;
        _ties = 0;
    }

    /// <param name="position">World position of the pivot.</param>
    /// <param name="size">World size of the quad.</param>
    /// <param name="rotationDegrees">Counter-clockwise rotation around the pivot.</param>
    /// <param name="pivot">Normalized pivot, (0, 0) = bottom-left, (0.5, 0.5) = center (default).</param>
    /// <param name="source">Source rectangle in texels, origin top-left of the image. Null = whole texture.</param>
    /// <param name="depth">Sort key for <see cref="SpriteSortMode.BackToFront"/>/<see cref="SpriteSortMode.FrontToBack"/>; higher is farther.</param>
    /// <param name="material">Material for this sprite; null uses the batch's material.</param>
    /// <param name="place">Its place among sprites of the same depth.</param>
    public void Draw(
        Texture2D texture,
        Vector2 position,
        Vector2 size,
        Color color,
        float rotationDegrees = 0f,
        Vector2? pivot = null,
        Rect? source = null,
        SpriteFlip flip = SpriteFlip.None,
        float depth = 0f,
        Material? material = null,
        SpritePlace place = default)
    {
        var p = pivot ?? new Vector2(0.5f, 0.5f);
        var from = new Vector2(-p.X * size.X, -p.Y * size.Y);
        DrawBox(texture, position, from, from + size, color, rotationDegrees, source, flip, depth, material, place);
    }

    /// <summary>Draws a box that is given by its corners, before it is turned about <paramref name="position"/>. Boxes with a common side leave no gap.</summary>
    /// <param name="from">The bottom-left corner, from the position.</param>
    /// <param name="to">The top-right one.</param>
    public void DrawBox(
        Texture2D texture,
        Vector2 position,
        Vector2 from,
        Vector2 to,
        Color color,
        float rotationDegrees = 0f,
        Rect? source = null,
        SpriteFlip flip = SpriteFlip.None,
        float depth = 0f,
        Material? material = null,
        SpritePlace place = default)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ObjectDisposedException.ThrowIf(texture.IsDisposed, texture);
        if (!_active)
        {
            throw new InvalidOperationException("Draw must be called between Begin and End.");
        }

        var (x0, y0, x1, y1) = (from.X, from.Y, to.X, to.Y);

        // Texture coordinates: v = 0 is image row 0 (top) for uploaded images, bottom for render targets.
        var src = source ?? new Rect(0f, 0f, texture.Width, texture.Height);
        float u0 = src.X / texture.Width, u1 = (src.X + src.Width) / texture.Width;
        float vTop = src.Y / texture.Height, vBottom = (src.Y + src.Height) / texture.Height;
        if (texture.IsFlippedVertically)
        {
            (vTop, vBottom) = (1f - vTop, 1f - vBottom);
        }

        if ((flip & SpriteFlip.Horizontal) != 0)
        {
            (u0, u1) = (u1, u0);
        }

        if ((flip & SpriteFlip.Vertical) != 0)
        {
            (vTop, vBottom) = (vBottom, vTop);
        }

        var (sin, cos) = rotationDegrees == 0f ? (0f, 1f) : MathF.SinCos(rotationDegrees * Mathf.Deg2Rad);
        Vector2 Corner(float x, float y) => new(position.X + (x * cos) - (y * sin), position.Y + (x * sin) + (y * cos));

        if (texture.TrackScreenScale)
        {
            ReportScreenScale(texture, Corner(x0, y0), Corner(x1, y0), Corner(x0, y1), src);
        }

        var packed = color.ToRgba32();
        EnsureCapacity(_count + 1);
        _items[_count] = new SpriteItem(
            texture,
            material ?? _material,
            depth,
            place.Tie > 0 ? place : place with { Tie = NextTie() },
            new SpriteVertex(Corner(x0, y0), new Vector2(u0, vBottom), packed),
            new SpriteVertex(Corner(x1, y0), new Vector2(u1, vBottom), packed),
            new SpriteVertex(Corner(x1, y1), new Vector2(u1, vTop), packed),
            new SpriteVertex(Corner(x0, y1), new Vector2(u0, vTop), packed));
        _count++;
    }

    /// <summary>Tells a streamed texture how many screen pixels its source texels cover (sprites are 2D: the transform is affine).</summary>
    private void ReportScreenScale(Texture2D texture, Vector2 origin, Vector2 right, Vector2 up, Rect source)
    {
        var half = new Vector2(_device.BackBufferWidth * 0.5f, _device.BackBufferHeight * 0.5f);
        Vector2 Pixels(Vector2 world)
        {
            var ndc = _viewProjection.MultiplyPoint3x4(new Vector3(world.X, world.Y, 0f));
            return new Vector2(ndc.X, ndc.Y) * half;
        }

        var o = Pixels(origin);
        var scale = Math.Max(Vector2.Distance(Pixels(right), o) / Math.Max(1f, MathF.Abs(source.Width)), Vector2.Distance(Pixels(up), o) / Math.Max(1f, MathF.Abs(source.Height)));
        texture.ReportScreenScale(scale, _device.FrameNumber);
    }

    public void End()
    {
        if (!_active)
        {
            throw new InvalidOperationException("End called without Begin.");
        }

        _active = false;
        if (_count == 0)
        {
            return;
        }

        Sort();
        Flush(_items, _order, 0, _count, in _viewProjection);
        SpriteCount += _count;
        var used = _count;
        _count = 0;
        _textureOrder.Clear();

        // Drop texture references so the batch never keeps disposed resources reachable.
        Array.Clear(_items, 0, used);
    }

    /// <summary>
    /// Ends a <see cref="SpriteSortMode.BackToFront"/> batch in slices: every value of <paramref name="cuts"/> (ascending) starts a new
    /// one with the sprites whose sorting order (their negative depth) reaches it. Between slices the caller can draw something else,
    /// with this very batch too.
    /// </summary>
    /// <param name="begin">Called before a slice with its number and how many sprites it has: sets where it is drawn.</param>
    /// <param name="end">Called after it.</param>
    public void End(IReadOnlyList<int> cuts, Action<int, int> begin, Action<int> end)
    {
        ArgumentNullException.ThrowIfNull(cuts);
        ArgumentNullException.ThrowIfNull(begin);
        ArgumentNullException.ThrowIfNull(end);
        if (!_active || _sortMode != SpriteSortMode.BackToFront)
        {
            throw new InvalidOperationException("Only a batch that sorts back to front can end in slices, once.");
        }

        Sort();
        _active = false;
        var (items, order, count, view) = (_items, _order, _count, _viewProjection);
        (_items, _order, _count) = (new SpriteItem[256], new int[256], 0); // what is drawn between the slices goes there
        SpriteCount += count;
        var from = 0;
        for (var slice = 0; slice <= cuts.Count; slice++)
        {
            var to = from;
            while (to < count && (slice == cuts.Count || -items[order[to]].Depth < cuts[slice]))
            {
                to++;
            }

            begin(slice, to - from);
            Flush(items, order, from, to - from, in view);
            end(slice);
            from = to;
        }

        Array.Clear(items, 0, count);
        (_items, _order) = (items, order);
    }

    public void Dispose()
    {
        _vertexBuffer.Dispose();
        _indexBuffer.Dispose();
        WhitePixel.Dispose();
    }

    private void Sort()
    {
        for (var i = 0; i < _count; i++)
        {
            _order[i] = i;
        }

        var order = _order.AsSpan(0, _count);
        var items = _items;
        switch (_sortMode)
        {
            case SpriteSortMode.Texture:
                for (var i = 0; i < _count; i++)
                {
                    _textureOrder.TryAdd(items[i].Texture, _textureOrder.Count);
                }

                var textureOrder = _textureOrder;
                order.Sort((a, b) => Compare(textureOrder[items[a].Texture], textureOrder[items[b].Texture], a, b));
                break;
            case SpriteSortMode.BackToFront:
                order.Sort((a, b) =>
                {
                    ref readonly var one = ref items[a];
                    ref readonly var other = ref items[b];
                    var c = other.Depth.CompareTo(one.Depth);
                    c = c != 0 ? c : other.Place.Y.CompareTo(one.Place.Y);
                    c = c != 0 ? c : one.Place.Tie.CompareTo(other.Place.Tie);
                    return c != 0 ? c : Compare(one.Place.Inner, other.Place.Inner, a, b);
                });
                break;
            case SpriteSortMode.FrontToBack:
                order.Sort((a, b) => Compare(items[a].Depth, items[b].Depth, a, b));
                break;
            default:
                break;
        }

        // Ties fall back to submission index, which makes the unstable span sort stable.
        static int Compare<T>(T x, T y, int a, int b)
            where T : IComparable<T>
        {
            var c = x.CompareTo(y);
            return c != 0 ? c : a.CompareTo(b);
        }
    }

    private void Flush(SpriteItem[] items, int[] order, int start, int count, in Matrix4x4 viewProjection)
    {
        for (var chunk = 0; chunk < count; chunk += MaxSpritesPerChunk)
        {
            FlushChunk(items, order, start + chunk, Math.Min(MaxSpritesPerChunk, count - chunk), in viewProjection);
        }
    }

    private void FlushChunk(SpriteItem[] items, int[] order, int start, int count, in Matrix4x4 viewProjection)
    {
        for (var i = 0; i < count; i++)
        {
            ref readonly var item = ref items[order[start + i]];
            var v = i * 4;
            _chunkVertices[v] = item.V0;
            _chunkVertices[v + 1] = item.V1;
            _chunkVertices[v + 2] = item.V2;
            _chunkVertices[v + 3] = item.V3;
        }

        _vertexBuffer.SetData<SpriteVertex>(_chunkVertices.AsSpan(0, count * 4));

        var runStart = 0;
        for (var i = 1; i <= count; i++)
        {
            ref readonly var first = ref items[order[start + runStart]];
            if (i < count && ReferenceEquals(items[order[start + i]].Texture, first.Texture) && ReferenceEquals(items[order[start + i]].Material, first.Material))
            {
                continue;
            }

            var command = new DrawCommand(first.Material, first.Texture, _vertexBuffer, _indexBuffer, runStart * 6, (i - runStart) * 6, viewProjection);
            _device.Draw(in command);
            DrawCallCount++;
            runStart = i;
        }
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _items.Length)
        {
            return;
        }

        var size = Math.Max(required, _items.Length * 2);
        Array.Resize(ref _items, size);
        Array.Resize(ref _order, size);
    }

    private static ushort[] CreateQuadIndices(int quads)
    {
        var indices = new ushort[quads * 6];
        for (var q = 0; q < quads; q++)
        {
            var v = (ushort)(q * 4);
            var i = q * 6;
            indices[i] = v;
            indices[i + 1] = (ushort)(v + 1);
            indices[i + 2] = (ushort)(v + 2);
            indices[i + 3] = (ushort)(v + 2);
            indices[i + 4] = (ushort)(v + 3);
            indices[i + 5] = v;
        }

        return indices;
    }

    private readonly record struct SpriteItem(Texture2D Texture, Material Material, float Depth, SpritePlace Place, SpriteVertex V0, SpriteVertex V1, SpriteVertex V2, SpriteVertex V3);
}

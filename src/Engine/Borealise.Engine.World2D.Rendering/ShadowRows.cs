// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>
/// How far light gets in every direction around each light with shadows: a row of a texture for each, worked out on the processor from
/// the lines of the <see cref="ShadowCaster2D"/>s. Drawing a light with shadows is then one quad, on every graphics backend.
/// </summary>
public sealed class ShadowRows : IDisposable
{
    public const int Rows = 64;

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ShadowCaster2D, Known> _known = [];
    private readonly Dictionary<Light2D, Traced> _traced = [];
    private List<Caster> _casters = [];
    private List<Caster> _before = [];
    private int _version; // of all casters together
    private readonly Dictionary<Light2D, int> _rows = [];
    private readonly long[] _asked = new long[Rows];
    private readonly List<Vector2> _near = [];
    private Texture2D? _texture;
    private byte[] _bytes = [];
    private Vector2[] _ways = [];
    private float[] _enter = [];
    private float[] _leave = [];
    private float[] _reach = [];
    private int[] _mark = [];
    private int _marks;
    private long _views;
    private (int First, int Last) _changed = (Rows, -1);

    private readonly record struct Loop(Vector2[] Points, Vector2 Min, Vector2 Max);

    private readonly record struct Traced(int Version, Vector2 At, float Radius, bool Blocked);

    private sealed class Known
    {
        public IReadOnlyList<IReadOnlyList<Vector2>>? Source { get; set; }

        public Matrix4x4 World { get; set; }

        public List<Loop> Loops { get; set; } = [];
    }

    private readonly record struct Caster(GameObject Owner, List<Loop> Loops, float LightInside);

    /// <summary>In how many directions around a light.</summary>
    public int Directions { get; private set; }

    /// <summary>The rows; only after <see cref="Upload"/>.</summary>
    public Texture2D Texture => _texture!;

    /// <summary>Takes in what casts shadows in the scene now. Lights and casters that stay as they are cost next to nothing.</summary>
    public void Begin(Scene scene, Func<GameObject, bool>? isHidden, int directions)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _views++;
        if (directions != Directions)
        {
            Directions = directions;
            _bytes = new byte[directions * Rows * 4];
            (_enter, _leave, _reach, _mark) = (new float[directions], new float[directions], new float[directions], new int[directions]);
            _ways = [.. Enumerable.Range(0, directions).Select(i => MathF.Tau * (i + 0.5f) / directions).Select(a => new Vector2(MathF.Cos(a), MathF.Sin(a)))];
            _rows.Clear();
            _traced.Clear();
            _changed = (0, Rows - 1);
        }

        (_before, _casters) = (_casters, _before);
        _casters.Clear();
        foreach (var caster in scene.World.Pool<ShadowCaster2D>().Components)
        {
            if (caster.IsActiveAndEnabled && isHidden?.Invoke(caster.GameObject) != true && LoopsOf(caster) is { Count: > 0 } loops)
            {
                _casters.Add(new Caster(caster.GameObject, loops, caster.LightInside));
            }
        }

        if (!_casters.SequenceEqual(_before))
        {
            _version++;
        }
    }

    /// <summary>A caster's lines in the world: the very same list as long as it neither moved nor changed.</summary>
    private List<Loop> LoopsOf(ShadowCaster2D caster)
    {
        var known = _known.GetOrCreateValue(caster);
        var (world, outlines) = (caster.Transform.LocalToWorldMatrix, caster.Outlines());
        if (ReferenceEquals(outlines, known.Source) && world == known.World)
        {
            return known.Loops;
        }

        var (x, y) = (world.MultiplyVector(Vector3.Right), world.MultiplyVector(Vector3.Up));
        var mirrored = (x.X * y.Y) - (x.Y * y.X) < 0f;
        var loops = new List<Loop>(outlines.Count);
        foreach (var outline in outlines)
        {
            var points = new Vector2[outline.Count];
            var (min, max) = (new Vector2(float.MaxValue, float.MaxValue), new Vector2(float.MinValue, float.MinValue));
            for (var i = 0; i < points.Length; i++)
            {
                var point = (Vector2)world.MultiplyPoint3x4(outline[i]);
                (min, max) = (Vector2.Min(min, point), Vector2.Max(max, point));
                points[mirrored ? points.Length - 1 - i : i] = point;
            }

            loops.Add(new Loop(points, min, max));
        }

        if (loops.Count != known.Loops.Count || !loops.Zip(known.Loops).All(l => l.First.Points.AsSpan().SequenceEqual(l.Second.Points)))
        {
            known.Loops = loops;
        }

        (known.Source, known.World) = (outlines, world);
        return known.Loops;
    }

    /// <summary>The light's row, or -1 when nothing stands in its way (or there are too many lights).</summary>
    public int Of(Light2D light)
    {
        ArgumentNullException.ThrowIfNull(light);
        var (at, radius) = ((Vector2)light.Transform.Position, light.WorldRadius);
        var same = _traced.TryGetValue(light, out var traced) && traced == new Traced(_version, at, radius, traced.Blocked);
        if (same && (!traced.Blocked || _rows.ContainsKey(light)))
        {
            return traced.Blocked ? Row(light)!.Value : -1;
        }

        var blocked = Trace(at, radius, light.GameObject);
        if (_traced.Count > 512)
        {
            _traced.Clear(); // of lights long gone
        }

        _traced[light] = new Traced(_version, at, radius, blocked);
        if (!blocked || Row(light) is not { } row)
        {
            return -1;
        }

        var bytes = _bytes.AsSpan(row * Directions * 4, Directions * 4);
        var changed = false;
        for (var i = 0; i < Directions; i++)
        {
            var value = (int)MathF.Round(Math.Clamp(_reach[i], 0f, 1f) * 65535f);
            var (high, low) = ((byte)(value >> 8), (byte)value);
            changed |= bytes[i * 4] != high || bytes[(i * 4) + 1] != low;
            (bytes[i * 4], bytes[(i * 4) + 1], bytes[(i * 4) + 3]) = (high, low, 255);
        }

        if (changed)
        {
            _changed = (Math.Min(_changed.First, row), Math.Max(_changed.Last, row));
        }

        return row;
    }

    /// <summary>Sends the rows that are not what they were.</summary>
    public void Upload(IGraphicsDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (_texture is null || _texture.Width != Directions)
        {
            _texture?.Dispose();
            _texture = device.CreateTexture(Directions, Rows, _bytes, SamplerState.PointClamp, "Lighting.Shadows");
        }
        else if (_changed.Last >= _changed.First)
        {
            var (first, count) = (_changed.First, _changed.Last - _changed.First + 1);
            device.UpdateTexture(_texture, 0, first, Directions, count, _bytes.AsSpan(first * Directions * 4, count * Directions * 4));
        }

        _changed = (Rows, -1);
    }

    /// <summary>How far light gets in a direction, in parts of the radius: what <see cref="Of"/> puts in the row. For tests.</summary>
    internal float Reach(Vector2 at, float radius, Vector2 way) =>
        Trace(at, radius, null) ? _reach[(int)(((MathF.Atan2(way.Y, way.X) / MathF.Tau) + 1f) % 1f * Directions)] : 1f;

    private int? Row(Light2D light)
    {
        if (!_rows.TryGetValue(light, out var row))
        {
            // One nobody asked for lately. Rows of this and the last views stay: they may still be drawn from.
            row = 0;
            for (var i = 1; i < Rows; i++)
            {
                row = _asked[i] < _asked[row] ? i : row;
            }

            if (_asked[row] > 0 && _asked[row] >= _views - 8)
            {
                return null;
            }

            foreach (var (old, _) in _rows.Where(r => r.Value == row).ToList())
            {
                _rows.Remove(old);
            }

            _rows[light] = row;
        }

        _asked[row] = _views;
        return row;
    }

    /// <summary>Fills <see cref="_reach"/>; false when nothing is in the way.</summary>
    private bool Trace(Vector2 at, float radius, GameObject? own)
    {
        var any = false;
        foreach (var caster in _casters)
        {
            if (caster.Owner == own)
            {
                continue;
            }

            _near.Clear();
            foreach (var loop in caster.Loops)
            {
                if (loop.Max.X <= at.X - radius || loop.Min.X >= at.X + radius || loop.Max.Y <= at.Y - radius || loop.Min.Y >= at.Y + radius)
                {
                    continue;
                }

                for (var i = 0; i < loop.Points.Length; i++)
                {
                    var (a, b) = (loop.Points[i] - at, loop.Points[(i + 1) % loop.Points.Length] - at);
                    if (MathF.Max(a.X, b.X) > -radius && MathF.Min(a.X, b.X) < radius && MathF.Max(a.Y, b.Y) > -radius && MathF.Min(a.Y, b.Y) < radius)
                    {
                        _near.Add(a);
                        _near.Add(b);
                    }
                }
            }

            if (_near.Count == 0)
            {
                continue;
            }

            if (!any)
            {
                Array.Fill(_reach, 1f);
                any = true;
            }

            Cast(radius, caster.LightInside);
        }

        return any;
    }

    /// <summary>One caster: where light goes into it, then where it would come out again, or as far as it gets inside.</summary>
    private void Cast(float radius, float lightInside)
    {
        if (++_marks == int.MaxValue)
        {
            Array.Clear(_mark);
            _marks = 1;
        }

        for (var i = 0; i < _near.Count; i += 2)
        {
            Along(_near[i], _near[i + 1], into: true);
        }

        for (var i = 0; i < _near.Count; i += 2)
        {
            Along(_near[i], _near[i + 1], into: false);
        }

        for (var i = 0; i < Directions; i++)
        {
            if (_mark[i] == _marks)
            {
                _reach[i] = MathF.Min(_reach[i], MathF.Min(_leave[i], _enter[i] + lightInside) / radius);
            }
        }
    }

    /// <summary>A line of the outline, its solid side on the left: light goes in where it comes from the right.</summary>
    private void Along(Vector2 a, Vector2 b, bool into)
    {
        var side = (a.X * b.Y) - (a.Y * b.X);
        if (into ? side >= 0f : side <= 0f)
        {
            return;
        }

        var (from, to) = into ? (b, a) : (a, b); // counter-clockwise seen from the light
        var start = MathF.Atan2(from.Y, from.X);
        var turn = MathF.Atan2((from.X * to.Y) - (from.Y * to.X), (from.X * to.X) + (from.Y * to.Y));
        var line = b - a;
        var step = Directions / MathF.Tau;
        var (first, last) = ((int)MathF.Ceiling((start * step) - 0.501f), (int)MathF.Floor(((start + turn) * step) - 0.499f));
        for (var i = first; i <= last; i++)
        {
            var at = ((i % Directions) + Directions) % Directions;
            var way = _ways[at];
            var across = (way.X * line.Y) - (way.Y * line.X);
            if (across == 0f)
            {
                continue;
            }

            var far = side / across;
            if (far < 0f)
            {
                continue;
            }

            if (into)
            {
                if (_mark[at] != _marks || far < _enter[at])
                {
                    (_mark[at], _enter[at], _leave[at]) = (_marks, far, float.MaxValue);
                }
            }
            else if (_mark[at] == _marks && far > _enter[at] && far < _leave[at])
            {
                _leave[at] = far;
            }
        }
    }

    public void Dispose()
    {
        _texture?.Dispose();
        _texture = null;
        _rows.Clear();
        _traced.Clear();
        _casters.Clear();
        _before.Clear();
    }
}

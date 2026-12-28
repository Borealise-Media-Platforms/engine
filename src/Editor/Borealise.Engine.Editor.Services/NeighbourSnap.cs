// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>A line shown while a dragged box is held to its neighbours.</summary>
public readonly record struct SnapGuide(Vector2 From, Vector2 To);

/// <summary>
/// Holds a dragged box to the edges and middles of the boxes around it, within a few pixels, and tells which lines it is held to.
/// It knows only rectangles: whoever drags collects the neighbours once, when the drag begins.
/// </summary>
public sealed class NeighbourSnap
{
    public const float TolerancePixels = 8f;

    /// <summary>More neighbours than this help nobody and cost a frame.</summary>
    public const int Most = 400;

    private readonly List<Rect> _neighbours = [];
    private readonly List<SnapGuide> _guides = [];

    /// <summary>Snapping to neighbours at all (the Scene bar's switch).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The lines the box is held to since the last snap.</summary>
    public IReadOnlyList<SnapGuide> Guides => _guides;

    public void Begin(IEnumerable<Rect> neighbours)
    {
        End();
        _neighbours.AddRange(neighbours.Take(Most));
    }

    public void End()
    {
        _neighbours.Clear();
        _guides.Clear();
    }

    /// <summary>No snap this time: the lines go.</summary>
    public void Release() => _guides.Clear();

    /// <summary>What to add to the place of <paramref name="box"/> so that its edges or its middle meet a neighbour's.</summary>
    public Vector2 Move(Rect box, float tolerance, bool x = true, bool y = true)
    {
        _guides.Clear();
        var by = new Vector2(
            x ? Nearest([box.Min.X, box.Center.X, box.Max.X], tolerance, vertical: true) ?? 0f : 0f,
            y ? Nearest([box.Min.Y, box.Center.Y, box.Max.Y], tolerance, vertical: false) ?? 0f : 0f);
        var held = new Rect(box.Position + by, box.Size);
        Guide(held, [held.Min.X, held.Center.X, held.Max.X], vertical: true, x);
        Guide(held, [held.Min.Y, held.Center.Y, held.Max.Y], vertical: false, y);
        return by;
    }

    /// <summary>One edge that is dragged alone: where it is held, or where it is.</summary>
    /// <param name="vertical">The edge is a vertical line at an x.</param>
    public float Edge(float at, float tolerance, bool vertical) => at + (Nearest([at], tolerance, vertical) ?? 0f);

    /// <summary>The lines of a box one or two of whose edges were held (<see cref="Edge"/>).</summary>
    public void ShowEdges(Rect box, float? x, float? y)
    {
        _guides.Clear();
        Guide(box, [x ?? 0f], vertical: true, x is not null);
        Guide(box, [y ?? 0f], vertical: false, y is not null);
    }

    private static float[] Lines(Rect box, bool vertical) => vertical ? [box.Min.X, box.Center.X, box.Max.X] : [box.Min.Y, box.Center.Y, box.Max.Y];

    private float? Nearest(float[] own, float tolerance, bool vertical)
    {
        float? best = null;
        foreach (var line in _neighbours.SelectMany(n => Lines(n, vertical)))
        {
            foreach (var mine in own)
            {
                if (MathF.Abs(line - mine) <= tolerance && (best is null || MathF.Abs(line - mine) < MathF.Abs(best.Value)))
                {
                    best = line - mine;
                }
            }
        }

        return best;
    }

    private void Guide(Rect box, float[] own, bool vertical, bool wanted)
    {
        if (!wanted)
        {
            return;
        }

        foreach (var line in own.Distinct())
        {
            var met = _neighbours.Where(n => Lines(n, vertical).Any(l => MathF.Abs(l - line) < 1e-3f)).ToArray();
            if (met.Length > 0)
            {
                var all = met.Aggregate(box, Rect.Union);
                _guides.Add(vertical ? new SnapGuide(new Vector2(line, all.Min.Y), new Vector2(line, all.Max.Y)) : new SnapGuide(new Vector2(all.Min.X, line), new Vector2(all.Max.X, line)));
            }
        }
    }

    /// <summary>The outlines of a scene's things around some that are about to move: visible ones that show in <paramref name="view"/>, and the main camera's frame.</summary>
    public static IEnumerable<Rect> Around(Scene scene, IReadOnlyList<GameObject> moving, Rect view, Func<GameObject, bool>? isVisible = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(moving);
        var own = moving.SelectMany(SceneEditing.Tree).ToHashSet();
        if (scene.MainCamera is { } camera && !own.Contains(camera.GameObject) && camera.Transform.Rotation2D == 0f)
        {
            yield return new Rect((Vector2)camera.Transform.Position - camera.HalfExtents, camera.HalfExtents * 2f);
        }

        foreach (var gameObject in scene.GameObjects)
        {
            if (gameObject.ActiveInHierarchy && !own.Contains(gameObject) && isVisible?.Invoke(gameObject) != false && SceneEditing.OwnBounds(gameObject) is { } bounds && bounds.Overlaps(view))
            {
                yield return bounds;
            }
        }
    }
}

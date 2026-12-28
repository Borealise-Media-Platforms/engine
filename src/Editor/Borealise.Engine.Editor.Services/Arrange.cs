// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

public enum AlignTo
{
    Left,
    Center,
    Right,
    Top,
    Middle,
    Bottom,
}

/// <summary>Lines objects up by their outlines and spaces them evenly. The numbers are plain rectangles', so it serves other views too.</summary>
public static class Arrange
{
    /// <summary>How far each has to go to share an edge or a middle with the outline of them all.</summary>
    public static IReadOnlyList<Vector2> Align(IReadOnlyList<Rect> boxes, AlignTo to)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        if (boxes.Count == 0)
        {
            return [];
        }

        var whole = boxes.Aggregate(Rect.Union);
        return [.. boxes.Select(box => to switch
        {
            AlignTo.Left => new Vector2(whole.Min.X - box.Min.X, 0f),
            AlignTo.Center => new Vector2(whole.Center.X - box.Center.X, 0f),
            AlignTo.Right => new Vector2(whole.Max.X - box.Max.X, 0f),
            AlignTo.Top => new Vector2(0f, whole.Max.Y - box.Max.Y),
            AlignTo.Middle => new Vector2(0f, whole.Center.Y - box.Center.Y),
            _ => new Vector2(0f, whole.Min.Y - box.Min.Y),
        })];
    }

    /// <summary>How far each has to go for equal gaps between them; the outermost two stay.</summary>
    public static IReadOnlyList<Vector2> Distribute(IReadOnlyList<Rect> boxes, bool vertically)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        var moves = new Vector2[boxes.Count];
        if (boxes.Count < 3)
        {
            return moves;
        }

        float From(int i) => vertically ? boxes[i].Min.Y : boxes[i].Min.X;
        float Size(int i) => vertically ? boxes[i].Max.Y - boxes[i].Min.Y : boxes[i].Max.X - boxes[i].Min.X;
        int[] order = [.. Enumerable.Range(0, boxes.Count).OrderBy(i => From(i) + (Size(i) * 0.5f))];
        var (first, last) = (order[0], order[^1]);
        var gap = (From(last) + Size(last) - From(first) - order.Sum(Size)) / (boxes.Count - 1);
        var at = From(first);
        foreach (var i in order)
        {
            var by = at - From(i);
            moves[i] = i == first || i == last ? Vector2.Zero : vertically ? new Vector2(0f, by) : new Vector2(by, 0f);
            at += Size(i) + gap;
        }

        return moves;
    }

    /// <summary>Aligns objects of a scene (each with all below it). False when they already were.</summary>
    public static bool Align(IReadOnlyList<GameObject> objects, AlignTo to) => Move(objects, boxes => Align(boxes, to));

    /// <summary>Spaces objects of a scene evenly. False when they already were.</summary>
    public static bool Distribute(IReadOnlyList<GameObject> objects, bool vertically) => Move(objects, boxes => Distribute(boxes, vertically));

    private static bool Move(IReadOnlyList<GameObject> objects, Func<IReadOnlyList<Rect>, IReadOnlyList<Vector2>> plan)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var top = GroupDrag.TopLevel(objects);
        var moves = plan([.. top.Select(o => SceneEditing.TreeBounds(o) ?? new Rect((Vector2)o.Transform.Position, Vector2.Zero))]);
        var moved = false;
        for (var i = 0; i < top.Count; i++)
        {
            if (moves[i].Magnitude > 1e-6f)
            {
                top[i].Transform.Position += moves[i];
                moved = true;
            }
        }

        return moved;
    }
}

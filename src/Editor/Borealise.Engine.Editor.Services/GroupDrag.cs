// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Takes the other selected objects along while the handles drag one of them: they move with it, turn about it and grow by as
/// much as it does. Always from where they were when the drag began, so nothing adds up over a long drag.
/// </summary>
public sealed class GroupDrag
{
    private readonly List<(Transform Transform, Vector3 Position, Quaternion Rotation, Vector3 Scale)> _others = [];
    private Vector3 _position;
    private Quaternion _rotation;
    private Vector3 _scale;

    /// <summary>
    /// The objects of a selection that have to be moved: not those under another selected one, which goes along by itself.
    /// </summary>
    public static IReadOnlyList<GameObject> TopLevel(IReadOnlyList<GameObject> selected)
    {
        ArgumentNullException.ThrowIfNull(selected);
        var transforms = selected.Select(o => o.Transform).ToHashSet();
        bool Under(Transform transform)
        {
            for (var parent = transform.Parent; parent is not null; parent = parent.Parent)
            {
                if (transforms.Contains(parent))
                {
                    return true;
                }
            }

            return false;
        }

        return [.. selected.Where(o => !Under(o.Transform))];
    }

    public void Begin(Transform dragged, IEnumerable<GameObject> selected)
    {
        ArgumentNullException.ThrowIfNull(dragged);
        ArgumentNullException.ThrowIfNull(selected);
        (_position, _rotation, _scale) = (dragged.Position, dragged.Rotation, dragged.LocalScale);
        _others.Clear();
        _others.AddRange(selected.Select(o => o.Transform).Where(t => t != dragged).Select(t => (t, t.Position, t.Rotation, t.LocalScale)));
    }

    /// <summary>After the handles changed <paramref name="dragged"/>.</summary>
    public void Follow(Transform dragged)
    {
        ArgumentNullException.ThrowIfNull(dragged);
        var turn = dragged.Rotation * _rotation.Inverse;
        var grown = new Vector3(Ratio(dragged.LocalScale.X, _scale.X), Ratio(dragged.LocalScale.Y, _scale.Y), Ratio(dragged.LocalScale.Z, _scale.Z));
        foreach (var (transform, position, rotation, scale) in _others)
        {
            transform.Position = dragged.Position + (turn * (position - _position));
            transform.Rotation = turn * rotation;
            transform.LocalScale = new Vector3(scale.X * grown.X, scale.Y * grown.Y, scale.Z * grown.Z);
        }
    }

    private static float Ratio(float now, float before) => before == 0f ? 1f : now / before;
}

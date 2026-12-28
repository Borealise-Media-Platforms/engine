// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Groups of the Scene view (<see cref="GameObject.IsGroup"/>): making and dissolving them, and what a click on a part selects.
/// A group is open while something in it is selected; there is no other mode to get lost in.
/// </summary>
public static class ObjectGroups
{
    public const string DefaultName = "Group";

    /// <summary>
    /// Puts the objects under a new group standing at <paramref name="center"/>, below their nearest common parent. Nothing moves in
    /// the world. The group has no turn and no scale of its own, so parts that shared a parent keep their shape exactly.
    /// </summary>
    /// <returns>The group, or null when there is nothing to group.</returns>
    public static GameObject? Group(IReadOnlyList<GameObject> selected, Vector3 center, string name = DefaultName)
    {
        ArgumentNullException.ThrowIfNull(selected);
        var parts = GroupDrag.TopLevel([.. selected.Where(o => !o.IsDestroyed)]);
        if (parts.Count == 0)
        {
            return null;
        }

        var scene = parts[0].Scene;
        var parent = CommonParent(parts);
        var taken = (parent?.Children.Select(c => c.GameObject) ?? scene.RootObjects).Where(o => !o.IsDestroyed).Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        var group = scene.CreateGameObject(ObjectCopies.NextName(name, taken), parent);
        group.IsGroup = true;
        if (parent is null || HasInverse(parent))
        {
            group.Transform.Position = center;
        }

        foreach (var part in parts.OrderBy(p => p.Transform.GetSiblingIndex()).ToArray())
        {
            if (part.Transform.Parent == parent)
            {
                var place = part.Transform.LocalPosition - group.Transform.LocalPosition;
                part.Transform.SetParent(group.Transform, worldPositionStays: false);
                part.Transform.LocalPosition = place;
            }
            else
            {
                Reparent(part.Transform, group.Transform);
            }
        }

        return group;
    }

    /// <summary>
    /// Gives the parts back to the group's parent, where they stand. A group with components of its own (a script) stays as an ordinary
    /// object; a bare one goes. <paramref name="Bent"/>: parts whose slant (an uneven scale turned) no transform can hold.
    /// </summary>
    public static (IReadOnlyList<GameObject> Parts, IReadOnlyList<GameObject> Bent) Ungroup(GameObject group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var parts = group.Transform.Children.Select(c => c.GameObject).ToArray();
        var bent = parts.Where(p => !Reparent(p.Transform, group.Transform.Parent)).ToArray();
        group.IsGroup = false;
        if (group.Components.All(c => c is Transform))
        {
            group.Destroy();
        }

        return (parts, bent);
    }

    /// <summary>The middle of where the objects stand, for a group of things without a flat outline.</summary>
    public static Vector3 MiddleOf(IReadOnlyList<GameObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var places = objects.Select(o => o.Transform.Position).ToArray();
        return places.Length == 0 ? Vector3.Zero : (places.Aggregate(Vector3.Min) + places.Aggregate(Vector3.Max)) * 0.5f;
    }

    /// <summary>What a click on <paramref name="picked"/> selects: the outermost group around it that is not open.</summary>
    public static GameObject Clicked(GameObject picked, IReadOnlyList<GameObject> selected)
    {
        ArgumentNullException.ThrowIfNull(picked);
        ArgumentNullException.ThrowIfNull(selected);
        var open = selected.SelectMany(o => Above(o.Transform)).ToHashSet();
        return Above(picked.Transform).Prepend(picked).Where(o => o.IsGroup && !open.Contains(o)).LastOrDefault() ?? picked;
    }

    /// <summary>What a double-click on <paramref name="picked"/> selects: one level further in than the selected group around it.</summary>
    public static GameObject Inside(GameObject picked, IReadOnlyList<GameObject> selected)
    {
        ArgumentNullException.ThrowIfNull(picked);
        ArgumentNullException.ThrowIfNull(selected);
        var way = Above(picked.Transform).Where(o => o.IsGroup).Reverse().Append(picked).ToArray(); // from the outside in
        var at = Array.FindLastIndex(way, selected.Contains);
        return at < 0 ? Clicked(picked, selected) : way[Math.Min(at + 1, way.Length - 1)];
    }

    /// <summary>What Escape selects: the group around the object; null when there is none.</summary>
    public static GameObject? Outside(GameObject selected)
    {
        ArgumentNullException.ThrowIfNull(selected);
        return Above(selected.Transform).FirstOrDefault(o => o.IsGroup);
    }

    /// <summary>
    /// Moves a transform under another parent with its place, turn, size and mirroring in the world. False when it had a slant, which
    /// a turn and a scale cannot hold: it then stands as near to it as can be.
    /// </summary>
    public static bool Reparent(Transform transform, Transform? parent)
    {
        ArgumentNullException.ThrowIfNull(transform);
        if (parent is not null && !HasInverse(parent))
        {
            transform.SetParent(parent);
            return false;
        }

        var before = transform.LocalToWorldMatrix;
        var mirrored = transform.LossyScale.X < 0f;
        transform.SetParent(parent);
        var local = parent is null ? before : parent.WorldToLocalMatrix * before;
        var flat = Math.Abs(local.M20) + Math.Abs(local.M21) + Math.Abs(local.M02) + Math.Abs(local.M12) < 1e-4f;
        if (flat)
        {
            // SetParent multiplies turns and scales apart, which a mirrored parent breaks: read them from the whole instead.
            var (across, up) = (new Vector2(local.M00, local.M10), new Vector2(local.M01, local.M11));
            var width = across.Magnitude;
            if (width > 0f)
            {
                var sign = mirrored != (parent?.LossyScale.X < 0f) ? -1f : 1f;
                var height = ((across.X * up.Y) - (across.Y * up.X)) / width;
                transform.LocalScale = new Vector3(width * sign, height * sign, transform.LocalScale.Z);
                var angle = MathF.Atan2(across.Y * sign, across.X * sign) * Mathf.Rad2Deg;
                if (MathF.Abs(Mathf.DeltaAngle(transform.LocalRotation2D, angle)) > 1e-3f)
                {
                    transform.LocalRotation2D = angle;
                }
            }

            transform.LocalPosition = local.Translation;
        }

        return Same(before, transform.LocalToWorldMatrix);
    }

    private static bool Same(Matrix4x4 a, Matrix4x4 b)
    {
        var size = 1e-3f * (1f + Math.Abs(a.M00) + Math.Abs(a.M10) + Math.Abs(a.M01) + Math.Abs(a.M11));
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                if (Math.Abs(a[row, column] - b[row, column]) > size)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool HasInverse(Transform transform) => transform.LossyScale is { X: not 0f, Y: not 0f, Z: not 0f };

    private static IEnumerable<GameObject> Above(Transform transform)
    {
        for (var parent = transform.Parent; parent is not null; parent = parent.Parent)
        {
            yield return parent.GameObject;
        }
    }

    private static Transform? CommonParent(IReadOnlyList<GameObject> parts)
    {
        var shared = Above(parts[0].Transform).ToList();
        foreach (var part in parts.Skip(1))
        {
            var above = Above(part.Transform).ToHashSet();
            shared.RemoveAll(o => !above.Contains(o));
        }

        return shared.FirstOrDefault()?.Transform;
    }
}

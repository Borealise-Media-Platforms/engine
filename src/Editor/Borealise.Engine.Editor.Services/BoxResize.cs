// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Gives objects of a scene the size of a box somebody drags. A sprite changes its Size, with the colliders beside it; an object
/// that only collides changes its collider; a group, a tilemap or a parent of things changes its scale. Several objects
/// share an upright box and keep their places in it. Always from how they were when the drag began, so nothing adds up.
/// </summary>
public sealed class BoxResize
{
    private readonly List<Part> _parts = [];
    private bool _several;

    /// <summary>The box at the beginning, in its own units.</summary>
    public Rect Box { get; private set; }

    /// <summary>From the box's units to the world.</summary>
    public Matrix4x4 Space { get; private set; } = Matrix4x4.Identity;

    /// <summary>The box around the objects; null when they have no size that could change.</summary>
    public static (Rect Box, Matrix4x4 Space)? Around(IReadOnlyList<GameObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (objects.Count == 1)
        {
            return OwnBox(objects[0]) is { Width: > 0f, Height: > 0f } own ? (own, objects[0].Transform.LocalToWorldMatrix) : null;
        }

        var boxes = objects.Select(o => OwnBox(o) is { } box ? SceneEditing.Corners(box, o.Transform.LocalToWorldMatrix) : []).SelectMany(c => c).ToArray();
        return boxes.Length > 0 && Rect.FromMinMax(boxes.Aggregate(Vector2.Min), boxes.Aggregate(Vector2.Max)) is { Width: > 0f, Height: > 0f } all ? (all, Matrix4x4.Identity) : null;
    }

    /// <summary>False when the objects have no size to change.</summary>
    public bool Begin(IReadOnlyList<GameObject> objects)
    {
        _parts.Clear();
        if (Around(objects) is not { } around)
        {
            return false;
        }

        (Box, Space) = around;
        _several = objects.Count > 1;
        _parts.AddRange(objects.Select(o => new Part(o)));
        return true;
    }

    public void Apply(Rect box)
    {
        var grown = new Vector2((box.Max.X - box.Min.X) / (Box.Max.X - Box.Min.X), (box.Max.Y - box.Min.Y) / (Box.Max.Y - Box.Min.Y));
        Vector2 Moved(Vector2 point) => box.Min + Vector2.Scale(point - Box.Min, grown);
        foreach (var part in _parts)
        {
            if (_several)
            {
                // Each side grows by what the shared box does along it: exact for upright things, near for slanted ones.
                var (across, up) = ((Vector2)part.Space.MultiplyVector(Vector3.Right), (Vector2)part.Space.MultiplyVector(Vector3.Up));
                part.Place(new Vector3(Moved((Vector2)part.Position), part.Position.Z), new Vector2(Grown(across), Grown(up)));
            }
            else
            {
                var place = part.Space.MultiplyPoint3x4(Moved(Vector2.Zero)); // its own point keeps its place in the box
                part.Place(new Vector3(place.X, place.Y, part.Position.Z), grown);
            }
        }

        float Grown(Vector2 side) => side.Magnitude is > 0f and var length ? Vector2.Scale(side, grown).Magnitude / length : 1f;
    }

    private static Rect? OwnBox(GameObject gameObject) =>
        gameObject.GetComponent<SpriteRenderer>() is not null ? SceneEditing.OwnRect(gameObject)
        : SceneEditing.TreeRect(gameObject) ?? (gameObject.Transform.LossyScale is { X: not 0f, Y: not 0f } && gameObject.GetComponent<BoxCollider2D>() is { } collider ? ColliderShapes.Local(collider) : null);

    /// <summary>One object as it was.</summary>
    private sealed class Part
    {
        private readonly SpriteRenderer? _sprite;
        private readonly Vector2 _size;
        private readonly Transform _transform;
        private readonly Vector3 _scale;
        private readonly BoxCollider2D? _box;
        private readonly Vector2 _boxSize, _boxOffset;
        private readonly CircleCollider2D? _circle;
        private readonly Vector2 _circleOffset;
        private readonly float _radius;

        public Part(GameObject gameObject)
        {
            (_transform, _sprite) = (gameObject.Transform, gameObject.GetComponent<SpriteRenderer>());
            (Position, Space, _scale, _size) = (_transform.Position, _transform.LocalToWorldMatrix, _transform.LocalScale, _sprite?.Size ?? Vector2.Zero);
            Sizes = _sprite is not null || (SceneEditing.TreeRect(gameObject) is null && gameObject.GetComponent<BoxCollider2D>() is not null);
            if (Sizes && gameObject.GetComponent<BoxCollider2D>() is { } box)
            {
                (_box, _boxSize, _boxOffset) = (box, box.Size, box.Offset);
            }

            if (Sizes && gameObject.GetComponent<CircleCollider2D>() is { } circle)
            {
                (_circle, _circleOffset, _radius) = (circle, circle.Offset, circle.Radius);
            }
        }

        public Vector3 Position { get; }

        public Matrix4x4 Space { get; }

        /// <summary>It has a size of its own to change; else its scale changes.</summary>
        public bool Sizes { get; }

        public void Place(Vector3 position, Vector2 grown)
        {
            _transform.Position = position;
            if (!Sizes)
            {
                _transform.LocalScale = new Vector3(_scale.X * grown.X, _scale.Y * grown.Y, _scale.Z);
                return;
            }

            if (_sprite is not null)
            {
                _sprite.Size = Vector2.Scale(_size, grown);
            }

            if (_box is not null)
            {
                (_box.Size, _box.Offset) = (Vector2.Scale(_boxSize, grown), Vector2.Scale(_boxOffset, grown));
            }

            if (_circle is not null)
            {
                (_circle.Radius, _circle.Offset) = (_radius * MathF.Min(grown.X, grown.Y), Vector2.Scale(_circleOffset, grown));
            }
        }
    }
}

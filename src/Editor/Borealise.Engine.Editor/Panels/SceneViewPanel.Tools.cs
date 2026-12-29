// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// The 2D view's tools beyond the handles: the rectangle tool (T), collider shapes, holding a dragged object to its neighbours,
/// going into groups and out of them, and what the context menu asks about the place it opened at.
/// </summary>
internal sealed partial class SceneViewPanel
{
    private const float Reach = 8f; // pixels around an object without a picture
    private static readonly Color Selected = new(1f, 0.6f, 0.1f);
    private static readonly Color ColliderColor = new(0.45f, 0.95f, 0.5f);
    private static readonly Color GuideColor = new(1f, 0.35f, 0.75f);
    private static readonly Color HandleColor = new(0.3f, 0.65f, 1f);

    private readonly NeighbourSnap _neighbours = new();
    private readonly BoxResize _resize = new();
    private BoxDrag? _box;
    private (Component? Collider, BoxHandle Handle)? _hoveredBox; // not Collider2D: a tuple loads its types with the class, also in 3D
    private Rect? _movedBounds; // of everything that moves, where the drag began
    private Vector2 _movedFrom;
    private bool _editsColliders;
    private Vector2? _inside; // where a double-click asked to go into a group

    /// <summary>Dragging holds to the edges and middles of other objects.</summary>
    public bool SnapToObjects
    {
        get => _neighbours.Enabled;
        set => _neighbours.Enabled = value;
    }

    /// <summary>The handles are on the selected objects' colliders. Another tool, Escape or a selection without colliders ends it.</summary>
    public bool EditsColliders
    {
        get => _editsColliders && _context.SelectedAll.Any(ColliderShapes.Has);
        set
        {
            _editsColliders = value;
            _hand = _hand && !value;
        }
    }

    /// <summary>The selected objects have colliders whose shape can be dragged.</summary>
    public bool HasColliders => !Is3D && _context.SelectedAll.Any(ColliderShapes.Has);

    /// <summary>What a drag does right now, for the Scene bar: the size of the box.</summary>
    public string? Hint => _box?.Hint;

    /// <summary>A double-click at <paramref name="mouse"/> (view pixels): one level into the group there, once its clicks have had their effect.</summary>
    public void GoInside(Vector2 mouse) => _inside = mouse;

    private void FinishGoingInside()
    {
        if (_inside is not { } mouse)
        {
            return;
        }

        _inside = null;
        if (PickAt(mouse) is { } picked && !Paints())
        {
            _context.Session.Selection.Select(ObjectGroups.Inside(picked, _context.SelectedAll));
        }
    }

    /// <summary>
    /// What a context menu at <paramref name="mouse"/> is about: the selection when it was opened on it or between its parts, else what is
    /// there, which is selected; null over nothing.
    /// </summary>
    public IReadOnlyList<GameObject> ActOn(Vector2 mouse)
    {
        var selected = _context.SelectedAll;
        if (PickAt(mouse) is { } picked)
        {
            var clicked = ObjectGroups.Clicked(picked, selected);
            if (!selected.Contains(clicked) && !selected.Any(s => SceneEditing.Tree(s).Contains(picked)))
            {
                _context.Session.Selection.Select(clicked);
            }

            return _context.SelectedAll;
        }

        return !Is3D && selected.Count > 1 && Within(selected, _camera.ScreenToWorld(mouse)) ? selected : [];
    }

    /// <summary>Everything at <paramref name="mouse"/>, the topmost first, each with the groups around it; also what is locked.</summary>
    public IReadOnlyList<GameObject> Under(Vector2 mouse)
    {
        if (Is3D)
        {
            return PickAt(mouse) is { } picked ? [picked] : [];
        }

        var found = SceneEditing.PickAll(_context.ActiveScene, _camera.ScreenToWorld(mouse), Reach * _camera.UnitsPerPixel, _context.Visibility.IsVisible);
        return [.. found.SelectMany(o => Groups(o).Prepend(o)).Distinct()];

        static IEnumerable<GameObject> Groups(GameObject of)
        {
            for (var group = ObjectGroups.Outside(of); group is not null; group = ObjectGroups.Outside(group))
            {
                yield return group;
            }
        }
    }

    /// <summary>The place in the world at <paramref name="mouse"/> where something new goes.</summary>
    public Vector3 PlaceAt(Vector2 mouse) => Is3D ? _view3D.DropPoint(mouse) : _camera.ScreenToWorld(mouse);

    private GameObject? PickAt(Vector2 mouse) => Is3D ? _view3D.PickAt(mouse) : Pick2D(mouse);

    // Methods of their own: world.2d's types are compiled only in 2D projects.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private GameObject? Pick2D(Vector2 mouse) =>
        SceneEditing.Pick(_context.ActiveScene, _camera.ScreenToWorld(mouse), Reach * _camera.UnitsPerPixel, _context.Visibility.IsPickable);

    private bool Paints() => !Is3D && PaintTarget() is not null;

    private static bool Within(IReadOnlyList<GameObject> objects, Vector2 world) =>
        objects.Select(SceneEditing.TreeBounds).OfType<Rect>().ToArray() is { Length: > 0 } boxes && boxes.Aggregate(Rect.Union).Contains(world);

    /// <summary>Escape: out of the collider shapes, then out of the group, then nothing is selected.</summary>
    private void StepOut(IReadOnlyList<GameObject> selected)
    {
        if (EditsColliders)
        {
            _editsColliders = false;
        }
        else
        {
            _context.Session.Selection.Select(selected.Count > 0 ? ObjectGroups.Outside(selected[^1]) : null);
        }
    }

    /// <summary>The grid: the magnet, turned around by Ctrl; Alt lets go of everything.</summary>
    private bool OnGrid(SceneViewInput input) => input.Ctrl != AlwaysSnap && !input.Alt;

    private Rect ViewBounds() => _camera.VisibleWorldBounds;

    private void BeginNeighbours(Transform dragged, IReadOnlyList<GameObject> moving)
    {
        var boxes = moving.Select(SceneEditing.TreeBounds).OfType<Rect>().ToArray();
        (_movedFrom, _movedBounds) = ((Vector2)dragged.Position, boxes.Length > 0 ? boxes.Aggregate(Rect.Union) : new Rect((Vector2)dragged.Position, Vector2.Zero));
        _neighbours.Begin(_gizmo.Tool == GizmoTool.Move && SnapToObjects ? NeighbourSnap.Around(_context.ActiveScene, moving, ViewBounds(), _context.Visibility.IsVisible) : []);
    }

    /// <summary>After the handles moved an object: along one axis with Shift, and onto the lines of its neighbours.</summary>
    private void HoldToNeighbours(Transform dragged, SceneViewInput input, float upp)
    {
        if (_gizmo.Tool != GizmoTool.Move || _movedBounds is not { } bounds)
        {
            return;
        }

        var by = (Vector2)dragged.Position - _movedFrom;
        var (x, y) = (_gizmo.ActiveHandle != GizmoHandle.AxisY, _gizmo.ActiveHandle != GizmoHandle.AxisX);
        if (input.Shift && x && y)
        {
            (x, y) = (MathF.Abs(by.X) >= MathF.Abs(by.Y), MathF.Abs(by.X) < MathF.Abs(by.Y));
            by = new Vector2(x ? by.X : 0f, y ? by.Y : 0f);
        }

        if (SnapToObjects && !input.Alt && !OnGrid(input))
        {
            by += _neighbours.Move(new Rect(bounds.Position + by, bounds.Size), NeighbourSnap.TolerancePixels * upp, x, y);
        }
        else
        {
            _neighbours.Release();
        }

        dragged.Position = new Vector3(_movedFrom.X + by.X, _movedFrom.Y + by.Y, dragged.Position.Z);
    }

    /// <summary>The boxes with handles now: the colliders' while they are edited, else the selection's with the rectangle tool.</summary>
    private IEnumerable<(Collider2D? Collider, Rect Box, Matrix4x4 Space)> Boxes(IReadOnlyList<GameObject> selected)
    {
        if (EditsColliders)
        {
            foreach (var collider in selected.SelectMany(ColliderShapes.Of))
            {
                if (ColliderShapes.BoxOf(collider) is { } shape)
                {
                    yield return (collider, shape.Box, shape.Space);
                }
            }
        }
        else if (_gizmo.Tool == GizmoTool.Rect && selected.Count > 0 && BoxResize.Around(GroupDrag.TopLevel(selected)) is { } around)
        {
            yield return (null, around.Box, around.Space);
        }
    }

    /// <summary>The handles of a box: true while one is dragged or pressed, so nothing else takes the mouse.</summary>
    private bool DragBox(SceneViewInput input, Vector2 mouse, float upp, IReadOnlyList<GameObject> selected)
    {
        if (_box is { } drag)
        {
            if (!input.IsDown(MouseButton.Left) || drag.Scene != _context.ActiveScene)
            {
                _box = null;
                _neighbours.End();
                return true;
            }

            drag.To(mouse, input, OnGrid(input) ? _gizmo.MoveSnap : 0f, SnapToObjects && !input.Alt && !OnGrid(input) ? _neighbours : null, upp);
            if (!SnapToObjects || OnGrid(input))
            {
                _neighbours.Release();
            }

            _context.Changed(drag.Collider is null ? "Resize" : "Edit Collider");
            return true;
        }

        _hoveredBox = null;
        if (!input.Hovered)
        {
            return false;
        }

        foreach (var (collider, box, space) in Boxes(selected))
        {
            // The body of an object is moved by the same drag as with the other tools; a collider's by its own.
            if (RectTool.Hit(box, space, mouse, upp) is not { } handle || (collider is null && handle == BoxHandle.Body))
            {
                continue;
            }

            _hoveredBox = (collider, handle);
            if (!input.WasPressed(MouseButton.Left))
            {
                return false;
            }

            var moving = GroupDrag.TopLevel(selected);
            if (collider is null && !_resize.Begin(moving))
            {
                return false;
            }

            _box = new BoxDrag(_context.ActiveScene, collider, box, space, handle, mouse, now =>
            {
                if (collider is null)
                {
                    _resize.Apply(now);
                }
                else
                {
                    ColliderShapes.Set(collider, now);
                }
            });
            // A collider is often made as large as its own picture: that is a neighbour of it.
            _neighbours.Begin(SnapToObjects ? NeighbourSnap.Around(_context.ActiveScene, collider is null ? moving : [], ViewBounds(), _context.Visibility.IsVisible) : []);
            return true;
        }

        return false;
    }

    private void DrawSelection(SpriteBatch batch, IReadOnlyList<GameObject> selected, float upp)
    {
        foreach (var one in selected)
        {
            if (one.GetComponent<SpriteRenderer>() is { } sprite)
            {
                DrawQuad(batch, SceneEditing.SpriteCorners(sprite), Selected, upp);
            }
            else if (SceneEditing.TreeRect(one) is { } tree)
            {
                DrawDashed(batch, SceneEditing.Corners(tree, one.Transform.LocalToWorldMatrix), Selected, upp);
            }
        }

        if (selected.Count > 0 && ObjectGroups.Outside(selected[^1]) is { } open && SceneEditing.TreeRect(open) is { } inside)
        {
            DrawDashed(batch, SceneEditing.Corners(inside, open.Transform.LocalToWorldMatrix), Selected.WithAlpha(0.45f), upp); // the group one is in
        }

        foreach (var one in selected.Take(64))
        {
            DrawFeet(batch, one, upp);
        }

        foreach (var collider in selected.SelectMany(ColliderShapes.Of).Take(64))
        {
            if (ColliderShapes.BoxOf(collider) is not { } shape)
            {
                continue;
            }

            if (collider is CircleCollider2D)
            {
                var middle = (Vector2)shape.Space.MultiplyPoint3x4(shape.Box.Center);
                batch.DrawCircle(middle, Vector2.Distance(middle, (Vector2)shape.Space.MultiplyPoint3x4(RectTool.At(shape.Box, new BoxHandle(1, 0)))), ColliderColor, 1.5f * upp, 48, depth: -52f);
            }
            else
            {
                DrawQuad(batch, SceneEditing.Corners(shape.Box, shape.Space), ColliderColor, upp, depth: -52f);
            }
        }

        DrawPolygons(batch, selected, upp);
        DrawOneWay(batch, selected, upp);
        DrawJumps(batch, selected, upp);
        if (!_hand)
        {
            foreach (var (collider, box, space) in Boxes(selected))
            {
                DrawHandles(batch, collider, box, space, upp);
            }
        }

        foreach (var guide in _neighbours.Guides)
        {
            batch.DrawLine(guide.From, guide.To, GuideColor, 1.5f * upp, depth: -110f);
        }
    }

    private void DrawHandles(SpriteBatch batch, Collider2D? collider, Rect box, Matrix4x4 space, float upp)
    {
        var active = _box is { } drag ? (drag.Collider, drag.Handle) : _hoveredBox;
        if (collider is null)
        {
            DrawQuad(batch, SceneEditing.Corners(box, space), HandleColor, upp, depth: -99f);
        }

        foreach (var handle in RectTool.Handles.Where(h => collider is not CircleCollider2D || !h.IsCorner))
        {
            var at = (Vector2)space.MultiplyPoint3x4(RectTool.At(box, handle));
            var lit = active is { } a && a.Item1 == collider && a.Item2 == handle;
            var half = Vector2.One * (lit ? 6f : handle.IsCorner ? 5f : 4f) * upp;
            batch.FillRectangle(Rect.FromMinMax(at - half, at + half), lit ? Color.Yellow : Color.White, depth: -101f);
            batch.DrawRectangle(Rect.FromMinMax(at - half, at + half), collider is null ? HandleColor : ColliderColor, upp, depth: -102f);
        }
    }

    /// <summary>On a layer sorted by Y: the line that says before and behind what the object is.</summary>
    private static void DrawFeet(SpriteBatch batch, GameObject one, float upp)
    {
        var layers = one.Scene.SortingLayers;
        float? y = one.GetComponent<SortingGroup2D>() is { } group ? layers.SortsByY(group.SortingLayer) ? Sorting2D.Of(group, group.SortingLayer, 0, group.SortingOffset).Y : null
            : one.GetComponent<SpriteRenderer>() is { } sprite && SortingGroup2D.Of(one) is null && layers.SortsByY(sprite.SortingLayer) ? Sorting2D.Of(sprite).Y : null;
        if (y is { } at)
        {
            var bounds = SceneEditing.TreeBounds(one) ?? new Rect((Vector2)one.Transform.Position, Vector2.Zero);
            var over = 10f * upp;
            batch.DrawLine(new Vector2(bounds.Min.X - over, at), new Vector2(bounds.Max.X + over, at), new Color(1f, 0.75f, 0.2f, 0.9f), 1.5f * upp, depth: -53f);
        }
    }

    private static void DrawDashed(SpriteBatch batch, Vector2[] corners, Color color, float upp)
    {
        var dash = 8f * upp;
        for (var i = 0; i < 4; i++)
        {
            var (from, to) = (corners[i], corners[(i + 1) % 4]);
            var length = Vector2.Distance(from, to);
            var step = MathF.Max(dash * 2f, length / 200f); // a huge outline seen from near: longer dashes, not more
            for (var at = 0f; at < length; at += step)
            {
                batch.DrawLine(Vector2.Lerp(from, to, at / length), Vector2.Lerp(from, to, MathF.Min(1f, (at + (step * 0.55f)) / length)), color, 1.5f * upp, depth: -50f);
            }
        }
    }

    /// <summary>A handle of a box in the hand.</summary>
    private sealed class BoxDrag(Scene scene, Collider2D? collider, Rect start, Matrix4x4 space, BoxHandle handle, Vector2 pressed, Action<Rect> apply)
    {
        private readonly Vector2 _grab = (Vector2)space.MultiplyPoint3x4(RectTool.At(start, handle)) - pressed; // the handle need not be hit in its middle

        public Scene Scene => scene;

        public Collider2D? Collider => collider;

        public BoxHandle Handle => handle;

        public string? Hint { get; private set; }

        public void To(Vector2 mouse, SceneViewInput input, float grid, NeighbourSnap? neighbours, float upp)
        {
            var at = mouse + _grab;
            var (across, up) = ((Vector2)space.MultiplyVector(Vector3.Right), (Vector2)space.MultiplyVector(Vector3.Up));
            var upright = MathF.Abs(across.Y) < 1e-4f * across.Magnitude;
            var lying = MathF.Abs(across.X) < 1e-4f * across.Magnitude;
            // Which of the world's lines the handle can be held to; a box at a slant has none.
            var (body, circle) = (handle == BoxHandle.Body, collider is CircleCollider2D);
            var (x, y) = (body || (upright && handle.X != 0) || (lying && handle.Y != 0), body || (upright && handle.Y != 0) || (lying && handle.X != 0));
            float? heldX = null, heldY = null;
            if (grid > 0f)
            {
                at = new Vector2(x ? MathF.Round(at.X / grid) * grid : at.X, y ? MathF.Round(at.Y / grid) * grid : at.Y);
            }
            else if (neighbours is not null && !(input.Shift && !body))
            {
                var reach = NeighbourSnap.TolerancePixels * upp;
                (heldX, heldY) = (x ? neighbours.Edge(at.X, reach, vertical: true) : null, y ? neighbours.Edge(at.Y, reach, vertical: false) : null);
                at = new Vector2(heldX ?? at.X, heldY ?? at.Y);
            }

            var local = (Vector2)space.Inverse.MultiplyPoint3x4(at);
            var now = body ? new Rect(local - (start.Size * 0.5f), start.Size) : RectTool.Resize(start, handle, local, proportional: input.Shift || circle, fromCenter: input.Alt || circle);
            apply(now);
            Hint = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{now.Width * across.Magnitude:0.##} x {now.Height * up.Magnitude:0.##}");
            if (neighbours is not null)
            {
                var corners = SceneEditing.Corners(now, space);
                neighbours.ShowEdges(Rect.FromMinMax(corners.Aggregate(Vector2.Min), corners.Aggregate(Vector2.Max)), heldX, heldY);
            }
        }
    }
}

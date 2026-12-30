// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.CompilerServices;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Panels;

/// <summary>The corners of polygon colliders under the mouse, the side a platform holds from, and what the running game asks the physics.</summary>
internal sealed partial class SceneViewPanel
{
    private static readonly Color CrossingColor = new(1f, 0.25f, 0.2f);
    private static readonly Color AskedColor = new(0.35f, 0.8f, 1f);
    private static readonly Color FoundColor = new(1f, 0.85f, 0.2f);

    private (Component Polygon, int Index, Vector2 Grab)? _point; // in the hand; not PolygonCollider2D, as with _hoveredBox
    private (Component Polygon, int Index, bool IsEdge)? _hoveredPoint;
    private Vector2 _pointAt; // where a click on the edge would put a new one

    /// <summary>Draws the rays, circles and boxes the running game asks the 2D physics about.</summary>
    public bool ShowQueries { get; set; }

    /// <summary>Corners are dragged, a click on an edge adds one and Alt+click takes one away: on the active object only. True while the mouse is taken.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool DragPoint(SceneViewInput input, Vector2 mouse, float upp, IReadOnlyList<GameObject> selected)
    {
        if (_point is { } drag)
        {
            if (!input.IsDown(MouseButton.Left) || drag.Polygon.IsDestroyed || drag.Polygon.GameObject.Scene != _context.ActiveScene)
            {
                _point = null;
                return true;
            }

            var at = mouse + drag.Grab;
            if (OnGrid(input) && _gizmo.MoveSnap is > 0f and var step)
            {
                at = new Vector2(MathF.Round(at.X / step) * step, MathF.Round(at.Y / step) * step);
            }

            if (input.MouseDelta != Vector2.Zero) // a click alone moves nothing onto the grid
            {
                PolygonPoints.Move((PolygonCollider2D)drag.Polygon, drag.Index, at);
                _context.Changed("Edit Collider");
            }

            return true;
        }

        _hoveredPoint = null;
        if (!input.Hovered || !EditsColliders || selected.Count == 0)
        {
            return false;
        }

        foreach (var polygon in selected[^1].GetComponents<PolygonCollider2D>())
        {
            if (PolygonPoints.Hit(polygon, mouse, upp) is not { } hit)
            {
                continue;
            }

            (_hoveredPoint, _pointAt) = ((polygon, hit.Index, hit.IsEdge), mouse);
            if (!input.WasPressed(MouseButton.Left))
            {
                return false;
            }

            if (input.Alt)
            {
                if (!hit.IsEdge && PolygonPoints.Remove(polygon, hit.Index))
                {
                    _hoveredPoint = null;
                    _context.Changed("Remove Point");
                }

                return true;
            }

            var index = hit.Index;
            if (hit.IsEdge)
            {
                index = PolygonPoints.Add(polygon, hit.Index, mouse);
                _context.Changed("Edit Collider"); // one step with the drag that may follow
            }

            _hoveredPoint = (polygon, index, false);
            _point = (polygon, index, PolygonPoints.InWorld(polygon)[index] - mouse);
            return true;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawPolygons(SpriteBatch batch, IReadOnlyList<GameObject> selected, float upp)
    {
        foreach (var polygon in selected.SelectMany(o => o.GetComponents<PolygonCollider2D>()).Take(64))
        {
            var points = PolygonPoints.InWorld(polygon);
            var crossing = PolygonShapes2D.Crossings(points).ToHashSet();
            var edited = !_hand && EditsColliders && polygon.GameObject == selected[^1];
            for (var i = 0; i < points.Length; i++)
            {
                var lit = edited && _hoveredPoint is { IsEdge: true } edge && edge.Polygon == polygon && edge.Index == i;
                batch.DrawLine(points[i], points[(i + 1) % points.Length], crossing.Contains(i) ? CrossingColor : ColliderColor, (lit ? 3f : 1.5f) * upp, depth: -52f);
            }

            if (!edited)
            {
                continue;
            }

            for (var i = 0; i < points.Length; i++)
            {
                Dot(points[i], _hoveredPoint is { IsEdge: false } corner && corner.Polygon == polygon && corner.Index == i);
            }

            if (_hoveredPoint is { IsEdge: true } on && on.Polygon == polygon)
            {
                Dot(_pointAt, lit: false);
            }
        }

        void Dot(Vector2 at, bool lit)
        {
            var half = Vector2.One * (lit ? 6f : 4f) * upp;
            batch.FillRectangle(Rect.FromMinMax(at - half, at + half), lit ? Color.Yellow : Color.White, depth: -101f);
            batch.DrawRectangle(Rect.FromMinMax(at - half, at + half), ColliderColor, upp, depth: -102f);
        }
    }

    /// <summary>An arrow out of the side that holds.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void DrawOneWay(SpriteBatch batch, IReadOnlyList<GameObject> selected, float upp)
    {
        foreach (var platform in selected.SelectMany(o => o.GetComponents<Collider2D>()).Where(c => c is { OneWay: true, IsTrigger: false }).Take(64))
        {
            if (ColliderShapes.Side(platform) is not var (from, up))
            {
                continue;
            }

            var tip = from + (up * 28f * upp);
            var side = new Vector2(-up.Y, up.X) * 6f * upp;
            batch.DrawLine(from, tip, ColliderColor, 2f * upp, depth: -53f);
            batch.DrawLine(tip, tip - (up * 9f * upp) + side, ColliderColor, 2f * upp, depth: -53f);
            batch.DrawLine(tip, tip - (up * 9f * upp) - side, ColliderColor, 2f * upp, depth: -53f);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawQueries(SpriteBatch batch, Scene scene, float upp)
    {
        if (!scene.IsRunning || scene.Systems.Get<PhysicsWorld2D>() is not { } world)
        {
            return;
        }

        if (world.KeepsQueries != ShowQueries)
        {
            world.KeepsQueries = ShowQueries;
        }

        foreach (var query in world.Queries)
        {
            var color = (query.Found ? FoundColor : AskedColor).WithAlpha(query.Age <= 1 ? 1f : 0.5f * (1f - ((float)query.Age / (PhysicsWorld2D.QueriesStay + 1))));
            var end = query.Origin + (query.Way.Normalized * query.Length);
            if (query.Way != Vector2.Zero)
            {
                batch.DrawLine(query.Origin, end, color, 1.5f * upp, depth: -60f);
                if (query.Found)
                {
                    batch.DrawCircle(end, 3f * upp, color, 1.5f * upp, 12, depth: -60f);
                }
            }

            Shape(query, query.Origin, color);
            if (query.Way != Vector2.Zero)
            {
                Shape(query, end, color);
            }
        }

        void Shape(PhysicsQuery2D query, Vector2 at, Color color)
        {
            if (query.IsCircle)
            {
                batch.DrawCircle(at, MathF.Max(query.Size.X * 0.5f, 2f * upp), color, 1.5f * upp, 32, depth: -60f);
            }
            else if (query.Size != Vector2.Zero)
            {
                var half = query.Size * 0.5f;
                DrawQuad(batch, [.. new[] { -half, new Vector2(half.X, -half.Y), half, new Vector2(-half.X, half.Y) }.Select(p => at + Vector2.Rotate(p, query.Angle))], color, upp, depth: -60f);
            }
        }
    }
}

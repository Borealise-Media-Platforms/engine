// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Runtime.CompilerServices;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// 2D lights and shadow casters in the view: their outlines, their handles, the scene with and without its lights, and what a selected
/// camera sees.
/// </summary>
internal sealed partial class SceneViewPanel
{
    private const float PicturesPerSecond = 15f; // of cameras that draw into pictures, while the scene is only edited
    private static readonly Color LightColor = new(1f, 0.85f, 0.35f);
    private static readonly Color CasterColor = new(0.75f, 0.55f, 1f);

    // Boxed: the type names world.2d's components, and a field of it would load them also in 3D projects.
    private object? _lightHandle;
    private object? _hoveredLight;
    private Scene? _lightScene;
    private Vector2 _lightGrab;
    private RenderTarget2D? _preview;

    /// <summary>The 2D view with the scene's lights; off shows everything as it is without them.</summary>
    public bool SceneLighting { get; set; } = true;

    /// <summary>A small picture of what the selected camera sees, in the corner of the view.</summary>
    public bool CameraPreview { get; set; } = true;

    /// <summary>The handles of lights and shadow shapes: true while one has the mouse.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool DragLight(SceneViewInput input, Vector2 mouse, float upp, IReadOnlyList<GameObject> selected)
    {
        if (_lightHandle is LightHandle held)
        {
            if (!input.IsDown(MouseButton.Left) || _lightScene != _context.ActiveScene || held.Owner.IsDestroyed)
            {
                _lightHandle = null;
                return true;
            }

            var to = mouse + _lightGrab;
            if (OnGrid(input) && held.Grip is LightGrip.Corner or LightGrip.Edge)
            {
                var grid = _gizmo.MoveSnap;
                to = grid > 0f ? new Vector2(MathF.Round(to.X / grid) * grid, MathF.Round(to.Y / grid) * grid) : to;
            }

            if (to != held.At)
            {
                _lightHandle = LightShapes.Drag(held, to);
                _hoveredLight = _lightHandle;
                _context.Changed(held.Owner is ShadowCaster2D ? "Edit Shadow Shape" : "Edit Light");
            }

            return true;
        }

        _hoveredLight = null;
        if (!input.Hovered || EditsColliders || LightHandles(selected) is not { Count: > 0 } handles)
        {
            return false;
        }

        var near = handles.MinBy(h => Vector2.Distance(h.At, mouse) + (h.Grip == LightGrip.Edge ? 2f * upp : 0f));
        if (Vector2.Distance(near.At, mouse) > RectTool.HitPixels * upp)
        {
            return false;
        }

        _hoveredLight = near;
        if (!input.WasPressed(MouseButton.Left))
        {
            return false;
        }

        if (input.Alt)
        {
            if (LightShapes.Remove(near))
            {
                _hoveredLight = null;
                _context.Changed("Remove Corner");
            }

            return true;
        }

        (_lightHandle, _lightScene, _lightGrab) = (near, _context.ActiveScene, near.At - mouse);
        return true;
    }

    private static List<LightHandle> LightHandles(IReadOnlyList<GameObject> selected) => [.. selected.Take(16).SelectMany(LightShapes.Of)];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DrawLights(SpriteBatch batch, IReadOnlyList<GameObject> selected, float upp)
    {
        foreach (var one in selected.Take(64))
        {
            foreach (var light in one.GetComponents<Light2D>())
            {
                DrawLight(batch, light, upp);
            }

            if (one.GetComponent<ShadowCaster2D>() is { } caster)
            {
                var world = caster.Transform.LocalToWorldMatrix;
                foreach (var outline in caster.Outlines().Take(200))
                {
                    var last = (Vector2)world.MultiplyPoint3x4(outline[^1]);
                    foreach (var corner in outline)
                    {
                        var at = (Vector2)world.MultiplyPoint3x4(corner);
                        batch.DrawLine(last, at, CasterColor, 1.5f * upp, depth: -53f);
                        last = at;
                    }
                }
            }
        }

        if (_hand || EditsColliders)
        {
            return;
        }

        foreach (var handle in LightHandles(selected))
        {
            var lit = _hoveredLight is LightHandle hovered && hovered.Owner == handle.Owner && hovered.Grip == handle.Grip && hovered.Index == handle.Index;
            var half = Vector2.One * (lit ? 6f : handle.Grip == LightGrip.Edge ? 3f : 4.5f) * upp;
            var color = handle.Owner is Light2D ? LightColor : CasterColor;
            batch.FillRectangle(Rect.FromMinMax(handle.At - half, handle.At + half), lit ? Color.Yellow : handle.Grip == LightGrip.Edge ? color : Color.White, depth: -103f);
            batch.DrawRectangle(Rect.FromMinMax(handle.At - half, handle.At + half), color, upp, depth: -104f);
        }
    }

    private static void DrawLight(SpriteBatch batch, Light2D light, float upp)
    {
        var (at, radius) = ((Vector2)light.Transform.Position, light.WorldRadius);
        if (light.Kind == LightKind2D.Point)
        {
            batch.DrawCircle(at, radius, LightColor, 1.5f * upp, 64, depth: -53f);
        }
        else
        {
            const int Steps = 32;
            var from = Vector2.Rotate(light.Direction, light.Angle * -0.5f) * radius;
            var last = at + from;
            batch.DrawLine(at, last, LightColor, 1.5f * upp, depth: -53f);
            for (var i = 1; i <= Steps; i++)
            {
                var next = at + Vector2.Rotate(from, light.Angle * i / Steps);
                batch.DrawLine(last, next, LightColor, 1.5f * upp, depth: -53f);
                last = next;
            }

            batch.DrawLine(last, at, LightColor, 1.5f * upp, depth: -53f);
        }

        if (light.Core > 0f)
        {
            batch.DrawCircle(at, radius * light.Core, LightColor.WithAlpha(0.5f), upp, 48, depth: -53f);
        }
    }

    /// <summary>What the selected camera sees, in the bottom-right corner. Nothing is drawn for it without one.</summary>
    private void DrawCameraPreview(Scene scene)
    {
        if (!CameraPreview || _context.PlayMode.IsPlaying || _context.SelectedAll is not [.., var last] || last.GetComponent<Camera>() is not { } camera)
        {
            return;
        }

        var view = _view.Target;
        var aspect = Math.Clamp(camera.Aspect, 0.2f, 5f);
        var width = MathF.Min(view.Width * 0.28f, view.Height * 0.32f * aspect);
        var size = (Width: (int)width, Height: (int)(width / aspect));
        if (size.Width < 48 || size.Height < 48)
        {
            return;
        }

        if (_preview is null || (_preview.Width, _preview.Height) != size)
        {
            _preview?.Dispose();
            _preview = _context.Device.CreateRenderTarget(size.Width, size.Height, SamplerState.LinearClamp, "Camera preview", depth: true);
        }

        _context.SceneRenderer.RenderCamera(scene, camera, _preview);
        var screen = new Camera2D(view.Width, view.Height) { Position = new Vector2(view.Width * 0.5f, view.Height * 0.5f) };
        screen.UsePixelUnits();
        var box = new Rect(view.Width - size.Width - 12f, 12f, size.Width, size.Height);
        var batch = _context.Renderer.Begin(screen, target: view);
        batch.FillRectangle(new Rect(box.X - 1f, box.Y - 1f, box.Width + 2f, box.Height + 2f), new Color(0f, 0f, 0f, 1f));
        batch.Draw(_preview, box.Center, box.Size, Color.White);
        batch.DrawRectangle(new Rect(box.X - 1f, box.Y - 1f, box.Width + 2f, box.Height + 2f), new Color(1f, 1f, 1f, 0.6f), 1f);
        _context.Renderer.End();
    }
}

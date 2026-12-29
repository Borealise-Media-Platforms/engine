// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using ImGuiNET;
using Borealise.Engine.DebugUI.ImGuiBackend;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// Free editor camera over the active scene, in 2D or 3D (toolbar toggle; 3D is chosen for scenes with meshes or
/// lights, see <see cref="SceneView3D"/> for its controls). Laid out like Unity's Scene view: a toolbar (2D/3D,
/// Global/Local, snapping, grid, gizmos, camera settings) and the tool palette (hand, move, rotate, scale) floating
/// over the view's top-left corner. In 2D: left click selects or drags gizmo handles; right/middle drag pans;
/// wheel zooms at the cursor; W/E/R/T pick the tool, F frames the selection, Delete removes it. A click takes a whole group,
/// a double-click goes inside it, Escape comes out. Dropping a texture
/// from the Project panel creates a sprite at the drop point. With a Tilemap selected and painting on (B), left drag
/// paints the palette tile and Ctrl + left drag erases.
/// </summary>
internal sealed partial class SceneViewPanel : IDisposable
{
    private static readonly Color Background = new(0.18f, 0.19f, 0.21f), PrefabBackground = new(0.12f, 0.17f, 0.25f);

    /// <summary>Another one while a prefab is open by itself: it is not the scene.</summary>
    private Color Ground => _context.Session.InPrefab && !_context.PlayMode.IsPlaying ? PrefabBackground : Background;

    private readonly EditorContext _context;
    private readonly ViewTarget _view;
    private readonly Camera2D _camera = new(1, 1) { OrthographicSize = 6f };
    private readonly TransformGizmo _gizmo = new();
    private bool _direct; // drawn by the shell this frame (no ImGui window)
    private bool _shown; // somebody sees it this frame
    private readonly SceneView3D _view3D;
    private GizmoHandle _hovered;
    private TileStroke? _stroke;
    private readonly GroupDrag _group = new();
    private Vector2 _mouseWorld;
    private Vector2? _pressed; // a press beside the handles, not yet a click or a drag
    private bool _adds; // Ctrl or Shift was down at that press; pressed later, Ctrl is about snapping
    private Vector2? _frame; // the corner a selection frame is drawn from
    private GizmoTool? _toolBeforeBody;
    private bool _hand;
    private bool _showGizmos = true;

    public SceneViewPanel(EditorContext context)
    {
        _context = context;
        _view = new ViewTarget(context, "SceneView");
        _view3D = new SceneView3D(context);
    }

    /// <summary>Works as the preferences say; the steps are the same in 2D and 3D.</summary>
    public void Take(ScenePreferences preferences)
    {
        SnapToObjects = preferences.SnapToObjects;
        ShowGizmos = _view3D.ShowGizmos = preferences.ShowGizmos;
        _view3D.ShowGrid = preferences.ShowGrid;
        _view3D.Camera.FlySpeed = preferences.FlySpeed;
        (_gizmo.MoveSnap, _gizmo.RotateSnap, _gizmo.ScaleSnap) = (preferences.MoveStep, preferences.RotateStep, preferences.ScaleStep);
        (_view3D.Gizmo.MoveSnap, _view3D.Gizmo.RotateSnap, _view3D.Gizmo.ScaleSnap) = (preferences.MoveStep, preferences.RotateStep, preferences.ScaleStep);
    }

    /// <summary>Writes down what the view's bar was set to.</summary>
    public void Keep(ScenePreferences preferences)
    {
        preferences.SnapToObjects = SnapToObjects;
        (preferences.ShowGizmos, preferences.ShowGrid, preferences.FlySpeed) = (Is3D ? _view3D.ShowGizmos : ShowGizmos, _view3D.ShowGrid, _view3D.Camera.FlySpeed);
        (preferences.MoveStep, preferences.RotateStep, preferences.ScaleStep) = Is3D
            ? (_view3D.Gizmo.MoveSnap, _view3D.Gizmo.RotateSnap, _view3D.Gizmo.ScaleSnap)
            : (_gizmo.MoveSnap, _gizmo.RotateSnap, _gizmo.ScaleSnap);
    }

    /// <summary>The project's profile decides the Scene view: 3D projects edit in the 3D view, 2D projects in the 2D view.</summary>
    public bool Is3D => _context.Session.Project.Profile == Modules.ProjectProfile.ThreeD;

    /// <summary>The Hand tool (left drag pans) instead of a transform tool.</summary>
    public bool Hand
    {
        get => _hand;
        set => _hand = value;
    }

    /// <summary>The transform tool (W/E/R); choosing one leaves the Hand.</summary>
    public GizmoTool Tool
    {
        get => _gizmo.Tool;
        set => (_gizmo.Tool, _hand, _editsColliders) = (value, false, false);
    }

    /// <summary>3D: handles at the selection's bounds center instead of the pivot.</summary>
    public bool PivotCenter
    {
        get => _view3D.PivotCenter;
        set => _view3D.PivotCenter = value;
    }

    /// <summary>3D: handles follow the object's rotation instead of the world axes.</summary>
    public bool LocalSpace
    {
        get => _view3D.Gizmo.LocalSpace;
        set => _view3D.Gizmo.LocalSpace = value;
    }

    /// <summary>3D: the handles, with their snap steps.</summary>
    public TransformGizmo3D Gizmo3D => _view3D.Gizmo;

    /// <summary>2D: the handles, with their snap steps.</summary>
    public TransformGizmo Gizmo2D => _gizmo;

    /// <summary>Snapping without Ctrl.</summary>
    public bool AlwaysSnap
    {
        get => _view3D.AlwaysSnap;
        set => _view3D.AlwaysSnap = value;
    }

    public void Draw()
    {
        _direct = false;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, System.Numerics.Vector2.Zero);
        var visible = _shown = ImGui.Begin(EditorWindows.Title("Scene"));
        ImGui.PopStyleVar();
        if (visible)
        {
            DrawToolbar();
            var size = ImGui.GetContentRegionAvail();
            var width = Math.Max(1, (int)size.X);
            var height = Math.Max(1, (int)size.Y);
            _view.Request(width, height);
            _camera.SetViewportSize(width, height);
            _view3D.SetViewport(width, height);

            var origin = ImGui.GetCursorScreenPos();
            Gui.Image(_view.Id, _view.Target, new System.Numerics.Vector2(width, height));
            ImGui.SetCursorScreenPos(origin);
            ImGui.SetNextItemAllowOverlap(); // the tool palette and navigation gizmo sit on top of the view
            ImGui.InvisibleButton("##scene_canvas", new System.Numerics.Vector2(width, height), ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
            if (Is3D)
            {
                (_view3D.Tool, _view3D.HandTool) = (_gizmo.Tool, _hand);
                _view3D.HandleInput(SceneViewInput.FromImGui(origin.ToEngine(), ImGui.IsItemHovered(), ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows)));
                (_gizmo.Tool, _hand) = (_view3D.Tool, _view3D.HandTool);
                HandleDrop(origin.ToEngine());
                _view3D.DrawOverlay(new ImGuiOverlayCanvas(ImGui.GetWindowDrawList()), origin.ToEngine());
                _view3D.DrawNavigation(origin.ToEngine(), new Vector2(width, height));
            }
            else
            {
                HandleInput(SceneViewInput.FromImGui(origin.ToEngine(), ImGui.IsItemHovered(), ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows)));
                HandleDrop(origin.ToEngine());
            }

            DrawToolPalette(origin);
        }

        ImGui.End();

        // Scene audio follows the Scene view camera, even while the panel is behind another tab.
        var listener = Is3D ? _view3D.Camera.Position : new Vector3(_camera.Position, 0f);
        _context.AudioPreview.Update(_context.ActiveScene, _context.PlayMode.IsPlaying, listener, ImGui.GetIO().DeltaTime);
    }

    /// <summary>
    /// The shell's Scene tab (2D projects): the view fills the engine's surface and reads the window's input; the tools
    /// are on the shell's toolbar.
    /// </summary>
    public void DrawDirect(int width, int height, bool focused)
    {
        _direct = _shown = true;
        _view.Request(width, height);
        _camera.SetViewportSize(width, height);
        _view3D.SetViewport(width, height);
        var input = SceneViewInput.FromWindow(_context.Window.Input, focused, ImGui.GetIO().DeltaTime);
        if (Is3D)
        {
            (_view3D.Tool, _view3D.HandTool) = (_gizmo.Tool, _hand);
            _view3D.HandleInput(input);
            (_gizmo.Tool, _hand) = (_view3D.Tool, _view3D.HandTool);
        }
        else
        {
            HandleInput(input);
        }

        FinishGoingInside();
        _context.AudioPreview.Update(_context.ActiveScene, _context.PlayMode.IsPlaying, new Vector3(_camera.Position, 0f), ImGui.GetIO().DeltaTime);
    }

    /// <summary>Another shell tab is shown: the view is not rendered.</summary>
    public void Hide() => _shown = false;

    /// <summary>The rendered view, for the shell's Scene tab to show.</summary>
    public RenderTarget2D Target => _view.Target;

    /// <summary>Gizmos the project's editor code draws (the shell's Scene bar toggles them).</summary>
    public bool ShowGizmos { get => _showGizmos; set => _showGizmos = value; }

    public float Zoom => _camera.Zoom;

    public SceneView3D View3D => _view3D;

    /// <summary>Where the scene is looked at from, to be there again the next time.</summary>
    public SceneCamera Place
    {
        get
        {
            var camera = _view3D.Camera;
            return Is3D
                ? new SceneCamera { X = camera.Pivot.X, Y = camera.Pivot.Y, Z = camera.Pivot.Z, Distance = camera.Distance, Yaw = camera.Yaw, Pitch = camera.Pitch, Orthographic = camera.Orthographic }
                : new SceneCamera { X = _camera.Position.X, Y = _camera.Position.Y, Zoom = _camera.Zoom };
        }

        set
        {
            if (Is3D)
            {
                _view3D.Camera.Restore(new Vector3(value.X, value.Y, value.Z), value.Distance, value.Yaw, value.Pitch, value.Orthographic);
            }
            else
            {
                (_camera.Position, _camera.Zoom) = (new Vector2(value.X, value.Y), Mathf.Clamp(value.Zoom, 0.02f, 50f));
            }
        }
    }

    /// <summary>Renders the scene and overlays. Call during the render phase.</summary>
    public void Render()
    {
        var scene = _context.ActiveScene;
        _context.SceneRenderer.RenderPictures(scene, PicturesPerSecond); // other tabs show what cameras see as well
        if (!_shown)
        {
            return;
        }

        _view.EnsureSize();
        if (Is3D)
        {
            _view3D.Render(scene, _view.Target, Ground);
            if (_direct)
            {
                // No ImGui window to draw the overlays on: they go into the view's own target.
                var camera = new Camera2D(_view.Target.Width, _view.Target.Height);
                camera.UsePixelUnits();
                camera.Position = new Vector2(_view.Target.Width * 0.5f, _view.Target.Height * 0.5f);
                var batch = _context.Renderer.Begin(camera, target: _view.Target);
                _view3D.DrawOverlay(new SpriteOverlayCanvas(batch, _view.Target.Height), Vector2.Zero);
                _context.Renderer.End();
            }
        }
        else
        {
            Render2D(scene);
        }

        DrawCameraPreview(scene);
    }

    // A method of its own: the 2D view's sprite and tilemap code (world.2d's types) is compiled only in 2D projects.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Render2D(Scene scene)
    {
        _context.SceneRenderer.RenderView(scene, _camera, Ground, _view.Target, options: new Runtime.SceneViewOptions { IsVisible = _context.Visibility.IsVisible, SceneLighting = SceneLighting });

        var batch = _context.Renderer.Begin(_camera, SpriteSortMode.BackToFront, target: _view.Target);
        var upp = _camera.UnitsPerPixel;
        DrawGrid(batch, upp);
        foreach (var camera in scene.FindObjectsOfType<Camera>())
        {
            var half = camera.HalfExtents;
            DrawQuad(batch, [.. new[] { new Vector2(-half.X, -half.Y), new Vector2(half.X, -half.Y), new Vector2(half.X, half.Y), new Vector2(-half.X, half.Y) }
                .Select(p => (Vector2)camera.Transform.Position + Vector2.Rotate(p, camera.Transform.Rotation2D))], new Color(1f, 1f, 1f, 0.35f), upp);
        }

        if (_showGizmos && _context.ExtensionGizmos is { } gizmos)
        {
            gizmos(new GizmoDrawer(batch, upp));
        }

        DrawQueries(batch, scene, upp);
        if (PaintTarget() is { } tilemap)
        {
            DrawPainting(batch, tilemap, upp);
        }
        else if (_context.SelectedAll is { Count: > 0 } selected)
        {
            DrawSelection(batch, selected, upp);
            DrawLights(batch, selected, upp);
            if (!_hand && !EditsColliders && HandleTarget(selected) is { } target)
            {
                _gizmo.Draw(batch, target.Transform, upp, _hovered);
            }
        }

        if (_frame is { } from)
        {
            var frame = Rect.FromMinMax(Vector2.Min(from, _mouseWorld), Vector2.Max(from, _mouseWorld));
            batch.FillRectangle(frame, new Color(0.3f, 0.6f, 1f, 0.15f), depth: -120f);
            batch.DrawRectangle(frame, new Color(0.45f, 0.7f, 1f, 0.9f), upp, depth: -121f);
        }

        _context.Renderer.End();
    }

    public void Dispose()
    {
        if (Is3D)
        {
            _view3D.Dispose(); // only a 3D project's view created GPU meshes (and loads world.3d)
        }

        _preview?.Dispose();
        _view.Dispose();
    }

    /// <summary>Unity's tool palette: a vertical strip floating over the view's top-left corner.</summary>
    private void DrawToolPalette(System.Numerics.Vector2 origin)
    {
        var list = ImGui.GetWindowDrawList();
        var size = ImGui.GetFrameHeight();
        var top = origin + new System.Numerics.Vector2(8f, 8f);
        list.AddRectFilled(top - new System.Numerics.Vector2(4f), top + new System.Numerics.Vector2(size + 4f, (4 * (size + 2f)) + 2f), 0xE0202226, 5f);
        var tools = new (bool Active, string Icon, string Label, Action Choose)[]
        {
            (_hand, Icons.Hand, "Hand: left drag pans (Q)", () => _hand = true),
            (!_hand && _gizmo.Tool == GizmoTool.Move, Icons.Move, "Move (W)", () => (_gizmo.Tool, _hand) = (GizmoTool.Move, false)),
            (!_hand && _gizmo.Tool == GizmoTool.Rotate, Icons.RotateCw, "Rotate (E)", () => (_gizmo.Tool, _hand) = (GizmoTool.Rotate, false)),
            (!_hand && _gizmo.Tool == GizmoTool.Scale, Icons.Scale3D, "Scale (R)", () => (_gizmo.Tool, _hand) = (GizmoTool.Scale, false)),
        };
        for (var i = 0; i < tools.Length; i++)
        {
            ImGui.SetCursorScreenPos(top + new System.Numerics.Vector2(0f, i * (size + 2f)));
            if (Gui.IconButton(tools[i].Icon, tools[i].Label, tools[i].Active))
            {
                tools[i].Choose();
            }
        }
    }

    private void DrawToolbar()
    {
        ImGui.SetCursorPos(ImGui.GetCursorPos() + new System.Numerics.Vector2(6f, 4f));
        var is3D = Is3D;
        if (is3D)
        {
            if (Gui.IconButton(_view3D.PivotCenter ? Icons.Crosshair : Icons.CircleDot, _view3D.PivotCenter ? "Center: handles at the selection's bounds center (click for Pivot)" : "Pivot: handles at the object's pivot (click for Center)"))
            {
                _view3D.PivotCenter = !_view3D.PivotCenter;
            }

            ImGui.SameLine(0f, 2f);
            var gizmo = _view3D.Gizmo;
            if (Gui.IconButton(gizmo.LocalSpace ? Icons.Cuboid : Icons.Globe, gizmo.LocalSpace ? "Local: handles follow the object's rotation (click for Global)" : "Global: handles along the world axes (click for Local)"))
            {
                gizmo.LocalSpace = !gizmo.LocalSpace;
            }

            ImGui.SameLine(0f, 12f);
        }

        if (is3D)
        {
            DrawToolbar3D();
        }
        else if (Gui.IconButton(_showGizmos ? Icons.Eye : Icons.EyeOff, "Gizmos: what the project's editor code draws over the scene", _showGizmos))
        {
            _showGizmos = !_showGizmos;
        }

        ImGui.SameLine(0f, 12f);
        Gui.Muted(is3D ? "Alt+drag orbit, middle pan, right look + WASD, F frame" : $"zoom {_camera.Zoom:0.##}x");
        ImGui.Spacing();
    }

    /// <summary>Unity's Scene toolbar for 3D: handle orientation, snapping, grid, gizmos and the camera.</summary>
    private void DrawToolbar3D()
    {
        var gizmo = _view3D.Gizmo;
        ImGui.SameLine(0f, 12f);
        if (Gui.IconButton(Icons.Magnet, _view3D.AlwaysSnap ? "Snapping on (Ctrl moves freely)" : "Snapping off (hold Ctrl to snap)", _view3D.AlwaysSnap))
        {
            _view3D.AlwaysSnap = !_view3D.AlwaysSnap;
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            ImGui.OpenPopup("##snap_settings");
        }

        ImGui.SameLine(0f, 0f);
        if (ImGui.ArrowButton("##snap_menu", ImGuiDir.Down))
        {
            ImGui.OpenPopup("##snap_settings");
        }

        if (ImGui.BeginPopup("##snap_settings"))
        {
            ImGui.SeparatorText("Increment snapping");
            var (move, rotate, scale) = (gizmo.MoveSnap, gizmo.RotateSnap, gizmo.ScaleSnap);
            ImGui.SetNextItemWidth(120f);
            if (ImGui.DragFloat("Move", ref move, 0.05f, 0.01f, 100f, "%.2f"))
            {
                gizmo.MoveSnap = MathF.Max(0.01f, move);
            }

            ImGui.SetNextItemWidth(120f);
            if (ImGui.DragFloat("Rotate (degrees)", ref rotate, 0.5f, 1f, 180f, "%.0f"))
            {
                gizmo.RotateSnap = Math.Clamp(rotate, 1f, 180f);
            }

            ImGui.SetNextItemWidth(120f);
            if (ImGui.DragFloat("Scale", ref scale, 0.01f, 0.01f, 10f, "%.2f"))
            {
                gizmo.ScaleSnap = MathF.Max(0.01f, scale);
            }

            ImGui.EndPopup();
        }

        ImGui.SameLine(0f, 8f);
        if (Gui.IconButton(Icons.Sun, _view3D.SceneLighting ? "Scene lighting (click for a light from the camera)" : "Camera light: the scene's lights are off in this view", _view3D.SceneLighting))
        {
            _view3D.SceneLighting = !_view3D.SceneLighting;
        }

        ImGui.SameLine(0f, 2f);
        var audio = _context.AudioPreview;
        ImGui.BeginDisabled(!audio.Available);
        if (Gui.IconButton(Icons.Volume2, "Scene audio: play looping, play-on-start sources here, heard from this camera", audio.Enabled))
        {
            audio.Enabled = !audio.Enabled;
        }

        ImGui.EndDisabled();
        ImGui.SameLine(0f, 2f);
        if (Gui.IconButton(Icons.Sparkles, "Effects: skybox and animated materials", _view3D.Skybox && _view3D.AnimatedMaterials))
        {
            var on = !(_view3D.Skybox && _view3D.AnimatedMaterials);
            (_view3D.Skybox, _view3D.AnimatedMaterials) = (on, on);
        }

        ImGui.SameLine(0f, 0f);
        if (ImGui.ArrowButton("##effects_menu", ImGuiDir.Down))
        {
            ImGui.OpenPopup("##effects");
        }

        if (ImGui.BeginPopup("##effects"))
        {
            var (sky, animated) = (_view3D.Skybox, _view3D.AnimatedMaterials);
            if (ImGui.Checkbox("Skybox", ref sky))
            {
                _view3D.Skybox = sky;
            }

            if (ImGui.Checkbox("Animated materials", ref animated))
            {
                _view3D.AnimatedMaterials = animated;
            }

            ImGui.EndPopup();
        }

        ImGui.SameLine(0f, 2f);
        var visibility = _context.Visibility;
        if (Gui.IconButton(Icons.EyeOff, visibility.HiddenCount == 0 ? "No hidden objects (hide them with the eye in the Hierarchy)" : visibility.ShowHidden ? $"Showing {visibility.HiddenCount} hidden objects (click to hide them again)" : $"{visibility.HiddenCount} hidden objects (click to show them)", visibility.ShowHidden))
        {
            visibility.ShowHidden = !visibility.ShowHidden;
        }

        ImGui.SameLine(0f, 8f);
        if (Gui.IconButton(Icons.Grid3x3, "Grid", _view3D.ShowGrid))
        {
            _view3D.ShowGrid = !_view3D.ShowGrid;
        }

        ImGui.SameLine(0f, 2f);
        if (Gui.IconButton(_view3D.ShowGizmos ? Icons.Eye : Icons.EyeOff, "Gizmos: light and camera icons, selection bounds", _view3D.ShowGizmos))
        {
            _view3D.ShowGizmos = !_view3D.ShowGizmos;
        }

        ImGui.SameLine(0f, 2f);
        if (Gui.IconButton(Icons.Video, "Scene camera settings"))
        {
            ImGui.OpenPopup("##camera_settings");
        }

        if (ImGui.BeginPopup("##camera_settings"))
        {
            var camera = _view3D.Camera;
            ImGui.SeparatorText("Scene camera");
            var fov = camera.FieldOfView;
            ImGui.SetNextItemWidth(160f);
            if (ImGui.SliderFloat("Field of view", ref fov, 10f, 120f, "%.0f"))
            {
                camera.FieldOfView = fov;
            }

            var speed = camera.FlySpeed;
            ImGui.SetNextItemWidth(160f);
            if (ImGui.SliderFloat("Fly speed", ref speed, 0.1f, 10f, "%.1fx"))
            {
                camera.FlySpeed = speed;
            }

            var orthographic = camera.Orthographic;
            if (ImGui.Checkbox("Orthographic", ref orthographic))
            {
                camera.Orthographic = orthographic;
            }

            ImGui.EndPopup();
        }
    }

    /// <summary>The selected tilemap while tile painting is on.</summary>
    private Tilemap? PaintTarget() => _context.PaintedTilemap;

    /// <summary>The object the handles stand on: the one selected last, or the selected parent that takes it along.</summary>
    private static GameObject? HandleTarget(IReadOnlyList<GameObject> selected) => GroupDrag.TopLevel(selected) is [.., var last] ? last : null;

    /// <summary>Shows everything there is, from the front.</summary>
    public void ShowAll()
    {
        var all = _context.ActiveScene.RootObjects;
        if (all.Count == 0)
        {
            return;
        }

        if (Is3D)
        {
            _view3D.ShowWhole(all[0]);
        }
        else
        {
            Frame(all);
        }
    }

    /// <summary>Shows all of these: moves there, and zooms so that they fill a good part of the view.</summary>
    private void Frame(IReadOnlyList<GameObject> objects)
    {
        var bounds = objects.Select(o => SceneEditing.TreeBounds(o) ?? SceneEditing.Bounds(o)).Aggregate(Rect.Union);
        _camera.Position = bounds.Center;
        if (MathF.Max(bounds.Width, bounds.Height) > 0.01f)
        {
            var visible = _camera.VisibleWorldBounds;
            var fit = MathF.Min(visible.Width / MathF.Max(bounds.Width, 0.01f), visible.Height / MathF.Max(bounds.Height, 0.01f)) * 0.6f;
            _camera.Zoom = Mathf.Clamp(_camera.Zoom * fit, 0.02f, 8f);
        }
    }

    /// <summary>The arrow keys: a tenth of a unit, a whole one with Shift, a step of the grid with snapping.</summary>
    private void Nudge(SceneViewInput input, IReadOnlyList<GameObject> selected)
    {
        var by = Vector2.Zero;
        foreach (var (key, way) in new[] { (Key.Left, Vector2.Left), (Key.Right, Vector2.Right), (Key.Up, Vector2.Up), (Key.Down, Vector2.Down) })
        {
            by += input.WasKeyPressed(key) ? way : Vector2.Zero;
        }

        if (by == Vector2.Zero || selected.Count == 0)
        {
            return;
        }

        by *= input.Ctrl != AlwaysSnap ? _gizmo.MoveSnap : input.Shift ? 1f : 0.1f;
        foreach (var one in GroupDrag.TopLevel(selected))
        {
            one.Transform.Position += new Vector3(by, 0f);
        }

        _context.Changed("Nudge", typeof(Transform));
    }

    private void HandleInput(SceneViewInput input)
    {
        var (hovered, focused) = (input.Hovered, input.Focused);
        var mouseWorld = _camera.ScreenToWorld(input.Mouse);
        _mouseWorld = mouseWorld;
        var upp = _camera.UnitsPerPixel;
        var scene = _context.ActiveScene;
        var all = _context.SelectedAll;
        var selected = HandleTarget(all);

        if (focused && !input.Typing)
        {
            if (input.WasKeyPressed(Key.Q))
            {
                _hand = true;
            }

            if (input.WasKeyPressed(Key.W) || (input.WasKeyPressed(Key.V) && !input.Ctrl))
            {
                Tool = GizmoTool.Move;
            }

            if (input.WasKeyPressed(Key.T) && !input.Ctrl)
            {
                Tool = GizmoTool.Rect;
            }

            if (input.WasKeyPressed(Key.F2) && all.Count > 0)
            {
                _context.RenameRequest?.Invoke();
            }

            if (input.WasKeyPressed(Key.Escape) && PaintTarget() is { } chosen && _context.Tiles.SelectionOn(chosen) is not null)
            {
                _context.Tiles.Select(chosen, null);
            }
            else if (input.WasKeyPressed(Key.Escape))
            {
                StepOut(all);
                all = _context.SelectedAll;
                selected = HandleTarget(all);
            }

            if (input.WasKeyPressed(Key.E))
            {
                Tool = GizmoTool.Rotate;
            }

            if (input.WasKeyPressed(Key.R))
            {
                Tool = GizmoTool.Scale;
            }

            if (input.WasKeyPressed(Key.B))
            {
                _context.Tiles.Active = !_context.Tiles.Active;
            }

            if (input.WasKeyPressed(Key.F) && all.Count > 0)
            {
                Frame(all);
            }

            if (PaintTarget() is { } map && _context.Tiles.SelectionOn(map) is not null)
            {
                EditPiece(map, input);
            }
            else if (PaintTarget() is null)
            {
                Nudge(input, all);
            }

            if (input.WasKeyPressed(Key.Delete) && all.Count > 0 && PaintTarget() is null)
            {
                _context.Delete(all);
                (all, selected) = ([], null);
            }
        }

        if (hovered && input.Wheel != 0f)
        {
            // Zoom towards the cursor: keep the world point under it fixed.
            var before = mouseWorld;
            _camera.Zoom = Mathf.Clamp(_camera.Zoom * MathF.Pow(1.15f, _context.Preferences.Scene.Wheel(input.Wheel)), 0.02f, 50f);
            _camera.Position += before - _camera.ScreenToWorld(input.Mouse);
        }

        if (input.IsDragging(MouseButton.Right) || input.IsDragging(MouseButton.Middle) || (_hand && input.IsDragging(MouseButton.Left)))
        {
            var delta = input.MouseDelta;
            _camera.Position -= Vector2.Rotate(new Vector2(delta.X, -delta.Y) * upp, _camera.Rotation);
        }

        if (PaintTarget() is { } tilemap)
        {
            Paint(tilemap, mouseWorld, input);
            return;
        }

        if (_hand)
        {
            _hovered = GizmoHandle.None;
            (_pressed, _frame) = (null, null);
            return;
        }

        if (!_gizmo.IsDragging && _pressed is null && _box is null && DragLight(input, mouseWorld, upp, all))
        {
            _hovered = GizmoHandle.None;
            return;
        }

        if (!_gizmo.IsDragging && _pressed is null && _box is null && DragPoint(input, mouseWorld, upp, all))
        {
            _hovered = GizmoHandle.None;
            return;
        }

        if (!_gizmo.IsDragging && _pressed is null && DragBox(input, mouseWorld, upp, all))
        {
            _hovered = GizmoHandle.None;
            return;
        }

        _hovered = selected is not null && hovered && !_gizmo.IsDragging && !EditsColliders ? _gizmo.HitTest(selected.Transform, mouseWorld, upp) : GizmoHandle.None;

        if (hovered && input.WasPressed(MouseButton.Left))
        {
            if (selected is not null && _hovered != GizmoHandle.None)
            {
                BeginDrag(selected, all, _hovered, mouseWorld);
            }
            else
            {
                (_pressed, _adds) = (mouseWorld, input.Ctrl || input.Shift); // a click or the start of a frame: the release or the next movement tells
            }
        }

        if (_pressed is { } pressed && !_gizmo.IsDragging)
        {
            if (input.IsDown(MouseButton.Left))
            {
                if (_frame is null && Vector2.Distance(pressed, mouseWorld) > 4f * upp)
                {
                    // A selected object is taken along by its body; from anywhere else the mouse draws a frame.
                    if (!_adds && selected is not null && all.SelectMany(SceneEditing.Tree).Any(o => o.GetComponent<SpriteRenderer>() is { } sprite && SceneEditing.SpriteContains(sprite, pressed)))
                    {
                        _pressed = null;
                        BeginDrag(selected, all, GizmoHandle.Free, pressed);
                    }
                    else
                    {
                        _frame = pressed;
                    }
                }
            }
            else
            {
                if (_frame is { } corner)
                {
                    GameObject[] caught = [.. SceneEditing.InFrame(scene, corner, mouseWorld, _context.Visibility.IsPickable).Select(o => ObjectGroups.Clicked(o, all)).Distinct()];
                    if (_adds)
                    {
                        _context.Session.Selection.Add(caught);
                    }
                    else
                    {
                        _context.Session.Selection.Select(caught);
                    }
                }
                else if (SceneEditing.Pick(scene, pressed, 8f * upp, _context.Visibility.IsPickable) is not { } picked)
                {
                    if (!_adds)
                    {
                        _context.Session.Selection.Clear();
                    }
                }
                else if (_adds)
                {
                    _context.Session.Selection.Toggle(ObjectGroups.Clicked(picked, all));
                }
                else
                {
                    _context.Session.Selection.Select(ObjectGroups.Clicked(picked, all));
                }

                (_pressed, _frame) = (null, null);
            }
        }

        if (_gizmo.IsDragging)
        {
            if (selected is not null && input.IsDown(MouseButton.Left))
            {
                if (_gizmo.Drag(selected.Transform, mouseWorld, OnGrid(input)))
                {
                    HoldToNeighbours(selected.Transform, input, upp);
                    _group.Follow(selected.Transform);
                    _context.Changed("Transform", typeof(Transform));
                }
            }
            else
            {
                _gizmo.EndDrag();
                _neighbours.End();
                _gizmo.Tool = _toolBeforeBody ?? _gizmo.Tool;
                _toolBeforeBody = null;
            }
        }
    }

    private void BeginDrag(GameObject target, IReadOnlyList<GameObject> all, GizmoHandle handle, Vector2 mouseWorld)
    {
        if (handle == GizmoHandle.Free && _hovered != GizmoHandle.Free && _gizmo.Tool != GizmoTool.Move)
        {
            (_toolBeforeBody, _gizmo.Tool) = (_gizmo.Tool, GizmoTool.Move); // taken by its body an object always moves
        }

        _gizmo.BeginDrag(target.Transform, handle, mouseWorld, _camera.UnitsPerPixel);
        var top = GroupDrag.TopLevel(all);
        _group.Begin(target.Transform, top);
        BeginNeighbours(target.Transform, top);
    }

    /// <summary>A press of the mouse on a tilemap that goes on.</summary>
    /// <param name="From">Where the brush was the last time.</param>
    /// <param name="Picks">It takes the tiles it goes over to paint with.</param>
    /// <param name="Moves">It moves the selected piece.</param>
    private readonly record struct TileStroke(TileTool Tool, (int X, int Y) Start, (int X, int Y) From, bool Erases, bool Picks = false, bool Moves = false);

    /// <summary>
    /// The palette's tool: a stroke, a line, a rectangle (also with Shift), a fill, or a piece to select and move; Ctrl erases, I takes
    /// the tile under the mouse, Alt and a drag take several, X, Y and Z turn.
    /// </summary>
    private void Paint(Tilemap tilemap, Vector2 mouseWorld, SceneViewInput input)
    {
        _hovered = GizmoHandle.None;
        var tiles = _context.Tiles;
        var cell = tilemap.WorldToCell(mouseWorld);
        if (input.Focused && !input.Typing && !input.Ctrl)
        {
            if (input.WasKeyPressed(Key.I))
            {
                tiles.Pick(tilemap, TileArea.Between(cell, cell));
            }

            var turn = input.WasKeyPressed(Key.X) ? TileTurn.FlipX : input.WasKeyPressed(Key.Y) ? TileTurn.FlipY
                : input.WasKeyPressed(Key.Z) ? input.Shift ? TileTurn.CounterClockwise : TileTurn.Clockwise : TileTurn.None;
            if (turn != TileTurn.None && tiles.Turn(tilemap, turn) > 0)
            {
                _context.Changed("Turn Tiles", typeof(Tilemap));
            }
        }

        if (input.Hovered && input.WasPressed(MouseButton.Left))
        {
            var tool = input.Shift && tiles.Tool != TileTool.Select ? TileTool.Rectangle : tiles.Tool;
            _stroke = new TileStroke(tool, cell, cell, input.Ctrl, input.Alt, tool == TileTool.Select && tiles.SelectionOn(tilemap)?.Contains(cell) == true);
            if (tool == TileTool.Fill && !input.Alt)
            {
                _stroke = null;
                if (!TilePainter.IsClosed(tilemap, cell))
                {
                    EditorLog.Warning(_context.Logger, "Nothing filled: this empty place is open. Close it off with tiles first, or draw a rectangle.");
                }

                Painted(tiles.Paint(tilemap, tiles.Plan(tilemap, tool, cell, cell, cell, input.Ctrl)));
            }
        }

        if (_stroke is not { } stroke)
        {
            return;
        }

        if (input.IsDown(MouseButton.Left) || input.WasPressed(MouseButton.Left)) // a short click is over within its frame
        {
            if (stroke is { Tool: TileTool.Brush, Picks: false })
            {
                Painted(tiles.Paint(tilemap, tiles.Plan(tilemap, stroke.Tool, stroke.Start, stroke.From, cell, stroke.Erases)));
                _stroke = stroke with { From = cell };
            }

            return;
        }

        _stroke = null;
        if (stroke.Picks)
        {
            tiles.Pick(tilemap, TileArea.Between(stroke.Start, cell));
        }
        else if (stroke.Moves)
        {
            Painted(tiles.Move(tilemap, cell.X - stroke.Start.X, cell.Y - stroke.Start.Y), "Move Tiles");
        }
        else if (stroke.Tool == TileTool.Select)
        {
            var area = TileArea.Between(stroke.Start, cell);
            tiles.Select(tilemap, area is { Width: 1, Height: 1 } && tilemap.GetTile(cell.X, cell.Y) < 0 ? null : area); // a click beside the tiles lets go
        }
        else if (stroke.Tool != TileTool.Brush)
        {
            Painted(tiles.Paint(tilemap, tiles.Plan(tilemap, stroke.Tool, stroke.Start, stroke.From, cell, stroke.Erases)));
        }
    }

    /// <summary>Keys for the selected piece of the map: Delete clears it, the arrows move it by a cell.</summary>
    private void EditPiece(Tilemap tilemap, SceneViewInput input)
    {
        if (input.WasKeyPressed(Key.Delete))
        {
            Painted(_context.Tiles.Delete(tilemap), "Delete Tiles");
        }

        var right = (input.WasKeyPressed(Key.Right) ? 1 : 0) - (input.WasKeyPressed(Key.Left) ? 1 : 0);
        var up = (input.WasKeyPressed(Key.Up) ? 1 : 0) - (input.WasKeyPressed(Key.Down) ? 1 : 0);
        Painted(_context.Tiles.Move(tilemap, right, up), "Move Tiles");
    }

    private void Painted(int cells, string label = "Paint Tiles")
    {
        if (cells > 0)
        {
            _context.Changed(label, typeof(Tilemap));
        }
    }

    /// <summary>What a press would paint, half there, with the cells it takes in a frame; and the piece that is selected.</summary>
    private void DrawPainting(SpriteBatch batch, Tilemap tilemap, float upp)
    {
        const int Most = 4000; // more is a frame only
        var brush = _context.Tiles;
        var mouse = tilemap.WorldToCell(_mouseWorld);
        void Frame(TileArea a, Color color) =>
            DrawQuad(batch, [tilemap.CellToWorld(a.X, a.Y), tilemap.CellToWorld(a.X + a.Width, a.Y), tilemap.CellToWorld(a.X + a.Width, a.Y + a.Height), tilemap.CellToWorld(a.X, a.Y + a.Height)], color, upp);

        IReadOnlyList<TileCell> cells = [];
        var blue = new Color(0.3f, 0.9f, 1f);
        if (brush.SelectionOn(tilemap) is { } selected)
        {
            Frame(selected, new Color(1f, 0.8f, 0.2f));
            if (_stroke is { Moves: true, Start: var start })
            {
                var (right, up) = (mouse.X - start.X, mouse.Y - start.Y);
                Frame(selected with { X = selected.X + right, Y = selected.Y + up }, blue);
                cells = selected.Width * selected.Height > Most ? [] : [.. TileStamp.FromMap(tilemap, selected).Cells.Select(c => c with { X = c.X + selected.X + right, Y = c.Y + selected.Y + up })];
            }
        }

        if (_stroke is { Picks: true } or { Tool: TileTool.Select, Moves: false })
        {
            Frame(TileArea.Between(_stroke.Value.Start, mouse), _stroke.Value.Picks ? new Color(0.5f, 1f, 0.5f) : blue);
        }
        else if (brush.Tool != TileTool.Select)
        {
            var (tool, start) = _stroke is { } stroke ? (stroke.Tool, stroke.Start) : (TileTool.Brush, mouse);
            if (tool == TileTool.Rectangle && TileArea.Between(start, mouse) is { } whole && (long)whole.Width * whole.Height > Most)
            {
                Frame(whole, blue);
            }
            else
            {
                cells = brush.Plan(tilemap, tool, start, mouse, mouse, _stroke is { Erases: true });
                if (cells.Count > 0)
                {
                    var area = TileArea.Between((cells.Min(c => c.X), cells.Min(c => c.Y)), (cells.Max(c => c.X), cells.Max(c => c.Y)));
                    Frame(area, cells[0].Tile < 0 ? new Color(1f, 0.4f, 0.35f) : blue);
                }
            }
        }

        var tiles = tilemap.Tiles;
        if (cells.Count is > 0 and <= Most && !tiles.Texture.IsNone)
        {
            var place = new World2D.Rendering.TilePlacement(tilemap);
            var texture = _context.Resources.GetTexture(tiles.Texture);
            foreach (var cell in cells.Where(c => c.Tile >= 0))
            {
                place.Draw(batch, texture, cell, tiles.SourceRect(cell.Tile), tilemap.Color with { A = tilemap.Color.A * 0.6f }, -40f);
            }
        }
    }

    private void HandleDrop(Vector2 origin)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        if (Gui.AcceptStringPayload(Gui.AssetPayload) is { } path)
        {
            Drop(path, ImGui.GetIO().MousePos.ToEngine() - origin);
        }

        ImGui.EndDragDropTarget();
    }

    /// <summary>An asset dropped at <paramref name="mouse"/> (view pixels): a prefab or model instance, or a sprite.</summary>
    /// <param name="path">A path in Assets; of a cut with its part: <c>Sheet.png#sprite/7f3a</c>.</param>
    /// <param name="right">So far to the right of the mouse, in world units.</param>
    /// <returns>How wide the picture is that was put there; 0 for anything else.</returns>
    public float Drop(string path, Vector2 mouse, float right = 0f)
    {
        var at = path.LastIndexOf('#' + Assets.SpriteCut.SubAssetPrefix, StringComparison.Ordinal);
        var (file, cut) = at < 0 ? (path, null) : (path[..at], path[(at + 1)..]);
        if (_context.ResolveAsset(file) is { } asset)
        {
            var world = _camera.ScreenToWorld(mouse) + new Vector2(right, 0f);
            var world3D = Is3D ? _view3D.DropPoint(mouse) : new Mathematics.Vector3(world.X, world.Y, 0f);
            if (asset.Type == Serialization.AssetTypes.Prefab)
            {
                var instance = _context.InstantiatePrefab(asset.Guid, null, world);
                if (instance is not null && Is3D)
                {
                    instance.Transform.Position = world3D;
                }
            }
            else if (asset.Type == Serialization.AssetTypes.Model)
            {
                _context.InstantiateModel(asset.Guid, null, world3D);
            }
            else if (Serialization.AssetTypes.Fits(asset.Type, Serialization.AssetTypes.Texture))
            {
                return CreateSprite(file, new AssetRef(asset.Guid, cut), world);
            }
        }

        return 0f;
    }

    private void DrawGrid(SpriteBatch batch, float upp)
    {
        // Spacing: the smallest power of ten that keeps lines at least 40 px apart.
        var spacing = MathF.Pow(10f, MathF.Ceiling(MathF.Log10(40f * upp)));
        var bounds = _camera.VisibleWorldBounds;
        var thickness = upp;
        var minor = new Color(1f, 1f, 1f, 0.05f);
        var axisX = new Color(0.9f, 0.3f, 0.3f, 0.5f);
        var axisY = new Color(0.4f, 0.9f, 0.4f, 0.5f);

        for (var x = MathF.Floor(bounds.Min.X / spacing) * spacing; x <= bounds.Max.X; x += spacing)
        {
            batch.DrawLine(new Vector2(x, bounds.Min.Y), new Vector2(x, bounds.Max.Y), MathF.Abs(x) < spacing * 0.01f ? axisY : minor, thickness, depth: 100f);
        }

        for (var y = MathF.Floor(bounds.Min.Y / spacing) * spacing; y <= bounds.Max.Y; y += spacing)
        {
            batch.DrawLine(new Vector2(bounds.Min.X, y), new Vector2(bounds.Max.X, y), MathF.Abs(y) < spacing * 0.01f ? axisX : minor, thickness, depth: 100f);
        }
    }

    /// <summary>Extension gizmos over the 2D view: in front of the scene, behind the selection outline and handles.</summary>
    private sealed class GizmoDrawer(SpriteBatch batch, float upp) : Extensions.ISceneGizmoDrawer
    {
        public float UnitsPerPixel => upp;

        public void Line(Vector2 a, Vector2 b, Color color) => batch.DrawLine(a, b, color, 1.5f * upp, depth: -40f);

        public void Rectangle(Rect rect, Color color) => batch.DrawRectangle(rect, color, 1.5f * upp, depth: -40f);

        public void FillRectangle(Rect rect, Color color) => batch.FillRectangle(rect, color, depth: -39f);
    }

    private static void DrawQuad(SpriteBatch batch, Vector2[] corners, Color color, float upp, float depth = -50f)
    {
        for (var i = 0; i < 4; i++)
        {
            batch.DrawLine(corners[i], corners[(i + 1) % 4], color, 1.5f * upp, depth: depth);
        }
    }

    /// <summary>Sprite sized from the texture's pixel size and its pixels-per-unit import setting.</summary>
    private float CreateSprite(string path, AssetRef picture, Vector2 world)
    {
        var assets = _context.Session.Assets;
        var record = assets.Get(picture.Guid)!;
        var settings = assets.GetTextureSettings(picture.Guid);
        var ppu = settings.PixelsPerUnit;
        var cut = settings.Sprites.FirstOrDefault(c => c.SubAsset == picture.SubAsset);
        var size = cut is not null ? cut.Rect.Size / ppu : record.Properties.TryGetValue("width", out var w) && record.Properties.TryGetValue("height", out var h)
            ? new Vector2(float.Parse(w, System.Globalization.CultureInfo.InvariantCulture), float.Parse(h, System.Globalization.CultureInfo.InvariantCulture)) / ppu
            : Vector2.One;

        var gameObject = _context.CreateGameObject(cut?.Name ?? Path.GetFileNameWithoutExtension(path));
        gameObject.Transform.Position = world;
        var sprite = gameObject.AddComponent<SpriteRenderer>();
        sprite.Texture = picture;
        sprite.Size = size;
        if (cut is not null)
        {
            sprite.Pivot = cut.Pivot;
        }

        return size.X;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Borealise.Engine.Editor.Panels;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// The Scene view's own bar, over the engine's surface while the Scene tab shows (the surface is a native window: the
/// shell cannot draw on it). 2D: gizmos, lighting, the camera preview, snapping to objects, collider shapes, arranging, the grid steps and the zoom. 3D: lighting, audio, effects, hidden objects, grid, gizmos, the
/// snap increments and camera settings, and buttons for the axis views and the main camera in place of the navigation
/// gizmo. The tools, pivot, space and snapping switch are on the main toolbar.
/// </summary>
internal sealed class SceneBar : Border
{
    private readonly EditorApp _editor;
    private readonly ToolBar _row = new() { Margin = new Thickness(6, 2) };
    private readonly TextBlock _label = new() { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0), TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly List<(ToggleButton Button, Func<bool> On)> _toggles = [];
    private readonly StageBar _stage;
    private bool? _built3D;

    public SceneBar(EditorApp editor)
    {
        _editor = editor;
        _stage = new StageBar(editor);
        var rows = new StackPanel();
        rows.Children.AddRange([_stage, _row]);
        (Background, BorderBrush, BorderThickness, Child) = (ShellTheme.Chrome, ShellTheme.Line, new Thickness(0, 0, 0, 1), rows);
    }

    private SceneViewPanel View => _editor.ShellSceneView;

    public void Show()
    {
        _stage.Show();
        var is3D = View.Is3D;
        if (_built3D != is3D)
        {
            _built3D = is3D;
            Build(is3D);
        }

        foreach (var (button, on) in _toggles)
        {
            button.Show(on());
        }

        _label.Text = is3D ? View.View3D.ViewLabel + "   Alt+drag orbit, middle pan, right look + WASD, F frame" : View.Hint ?? $"zoom {View.Zoom:0.##}x";
    }

    private void Build(bool is3D)
    {
        _row.Clear();
        _toggles.Clear();
        if (!is3D)
        {
            Toggle(Icons.Eye, "Gizmos: what the project's editor code draws over the scene", () => View.ShowGizmos, () => View.ShowGizmos = !View.ShowGizmos);
            Toggle(Icons.Sun, "Scene lighting (off: everything as it is without lights)", () => View.SceneLighting, () => View.SceneLighting = !View.SceneLighting);
            Toggle(Icons.Video, "Preview of the selected camera", () => View.CameraPreview, () => View.CameraPreview = !View.CameraPreview);
            Toggle(Icons.AlignCenterVertical, "Snap to the edges and middles of other objects (hold Alt to move freely)", () => View.SnapToObjects, () => View.SnapToObjects = !View.SnapToObjects);
            Toggle(Icons.VectorSquare, "Edit the selected objects' collider shapes; Escape ends it", () => View.EditsColliders, () => View.EditsColliders = !View.EditsColliders && View.HasColliders);
            Toggle(Icons.Crosshair, "While playing: the rays, circles and boxes the game asks the physics about; yellow found something", () => View.ShowQueries, () => View.ShowQueries = !View.ShowQueries);
            Button arrange = null!;
            arrange = ShellTheme.IconButton(Icons.Group, "Group, drawing order, align", () => ShellMenu.Open(arrange, _editor.ShellArrangeEntries(), _editor.Shell), 26);
            _row.Add(arrange, rank: 3, word: "Arrange", menu: _editor.ShellArrangeEntries);
            var handles = View.Gizmo2D;
            _row.Add(Flyout(Icons.Magnet, "Grid steps: hold Ctrl while dragging, or switch the magnet on in the toolbar", SnapSettings(
                (handles.MoveSnap, v => handles.MoveSnap = v), (handles.RotateSnap, v => handles.RotateSnap = v), (handles.ScaleSnap, v => handles.ScaleSnap = v))), rank: 2);
            _row.Add(_label, rank: 0, least: 60);
            return;
        }

        var view = View.View3D;
        var context = _editor.ShellContext;
        Toggle(Icons.Sun, "Scene lighting (off: a light from the camera)", () => view.SceneLighting, () => view.SceneLighting = !view.SceneLighting);
        Toggle(Icons.Video, "Preview of the selected camera", () => View.CameraPreview, () => View.CameraPreview = !View.CameraPreview);
        Toggle(Icons.Volume2, "Scene audio: play looping, play-on-start sources here, heard from this camera", () => context.AudioPreview.Enabled, () => context.AudioPreview.Enabled = !context.AudioPreview.Enabled);
        Toggle(Icons.CloudSun, "Skybox", () => view.Skybox, () => view.Skybox = !view.Skybox);
        Toggle(Icons.Sparkles, "Animated materials", () => view.AnimatedMaterials, () => view.AnimatedMaterials = !view.AnimatedMaterials);
        Toggle(Icons.EyeOff, "Show hidden objects (hide them with the eye in the Structure)", () => context.Visibility.ShowHidden, () => context.Visibility.ShowHidden = !context.Visibility.ShowHidden);
        Toggle(Icons.Grid3x3, "Grid", () => view.ShowGrid, () => view.ShowGrid = !view.ShowGrid);
        Toggle(Icons.Eye, "Gizmos: light and camera icons, selection bounds", () => view.ShowGizmos, () => view.ShowGizmos = !view.ShowGizmos);
        _row.Add(Flyout(Icons.Magnet, "Snap increments", SnapSettings(
            (view.Gizmo.MoveSnap, v => view.Gizmo.MoveSnap = v), (view.Gizmo.RotateSnap, v => view.Gizmo.RotateSnap = v), (view.Gizmo.ScaleSnap, v => view.Gizmo.ScaleSnap = v))), rank: 2);
        _row.Add(Flyout(Icons.SlidersHorizontal, "Scene camera: field of view, fly speed, orthographic", CameraSettings(view)), rank: 2);
        foreach (var axis in SceneView3D.AxisViews)
        {
            var button = new Button { Content = axis, FontSize = 11, Padding = new Thickness(6, 2), Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(button, $"Look along {axis} (again: the opposite side)");
            button.Click += (_, _) => view.LookAlong(axis);
            _row.Add(button, rank: 1, word: $"Look along {axis}");
        }

        _row.Add(ShellTheme.IconButton(Icons.Video, "Align the view with the main camera", () => view.AlignToMainCamera(), 26), rank: 1);
        _row.Add(_label, rank: 0, least: 60);
    }

    private void Toggle(string icon, string tip, Func<bool> on, Action flip)
    {
        var button = ShellTheme.Toggle(icon, tip, flip, 26);
        _toggles.Add((button, on));
        _row.Add(button, rank: 4);
    }

    private static Button Flyout(string icon, string tip, Control content)
    {
        var button = ShellTheme.IconButton(icon, tip, () => { }, 26);
        button.Flyout = new Avalonia.Controls.Flyout { Content = content };
        return button;
    }

    private static StackPanel SnapSettings((float Now, Action<float> Set) move, (float Now, Action<float> Set) rotate, (float Now, Action<float> Set) scale)
    {
        var panel = new StackPanel { Spacing = 4, Width = 300 };
        panel.Children.AddRange([
            Dialogs.SettingsRows.Number("Move", move.Now, 0.01, 100, v => move.Set((float)v), 0.05),
            Dialogs.SettingsRows.Number("Rotate (degrees)", rotate.Now, 1, 180, v => rotate.Set((float)v)),
            Dialogs.SettingsRows.Number("Scale", scale.Now, 0.01, 10, v => scale.Set((float)v), 0.01),
        ]);
        return panel;
    }

    private static StackPanel CameraSettings(SceneView3D view)
    {
        var camera = view.Camera;
        var panel = new StackPanel { Spacing = 4, Width = 320 };
        panel.Children.AddRange([
            Dialogs.SettingsRows.Slider("Field of view", camera.FieldOfView, 10, 120, v => camera.FieldOfView = v),
            Dialogs.SettingsRows.Slider("Fly speed", camera.FlySpeed, 0.1f, 10, v => camera.FlySpeed = v),
            Dialogs.SettingsRows.Check("Orthographic", camera.Orthographic, v => camera.Orthographic = v),
        ]);
        return panel;
    }
}

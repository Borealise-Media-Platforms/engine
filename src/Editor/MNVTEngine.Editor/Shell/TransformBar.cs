// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using MNVTEngine.Editor.Services;
using MNVTEngine.Editor.Shell.Properties;
using MNVTEngine.Mathematics;

namespace MNVTEngine.Editor.Shell;

/// <summary>
/// The bar under the workspace: the selection's position in the world (typed or scrubbed), the scene tool, global or
/// local handles, and snapping with its move, rotate and scale steps. Snapping and its steps are the 3D handles'.
/// </summary>
internal sealed class TransformBar : Border
{
    private readonly EditorApp _editor;
    private readonly PropertyRow _position;
    private readonly PropertyRow[] _steps;
    private readonly ToggleButton _move, _rotate, _scale, _local, _snap;

    public TransformBar(EditorApp editor)
    {
        _editor = editor;
        _position = PropertyEditors.Vector("World position", 3, Position, SetPosition, 0.05);
        _position.Width = 420;
        // The handles exist once the editor has loaded: read them at each use, not here.
        _steps =
        [
            Step("Move", () => editor.ShellGizmo.MoveSnap, v => editor.ShellGizmo.MoveSnap = (float)Math.Max(0.01, v), 0.01),
            Step("Rotate", () => editor.ShellGizmo.RotateSnap, v => editor.ShellGizmo.RotateSnap = (float)Math.Clamp(v, 1, 180), 0.5),
            Step("Scale", () => editor.ShellGizmo.ScaleSnap, v => editor.ShellGizmo.ScaleSnap = (float)Math.Max(0.01, v), 0.01),
        ];
        const double Size = 26;
        _move = ShellTheme.Toggle(Icons.Move, "Move (W)", () => editor.ShellTool(GizmoTool.Move), Size);
        _rotate = ShellTheme.Toggle(Icons.RotateCw, "Rotate (E)", () => editor.ShellTool(GizmoTool.Rotate), Size);
        _scale = ShellTheme.Toggle(Icons.Scale3D, "Scale (R)", () => editor.ShellTool(GizmoTool.Scale), Size);
        _local = ShellTheme.Toggle(Icons.Cuboid, "Local: handles follow the object's rotation", editor.ShellToggleLocal, Size);
        _snap = ShellTheme.Toggle(Icons.Magnet, "Snapping without Ctrl, by these steps", editor.ShellToggleSnap, Size);

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.AddRange([_position, ShellTheme.Separator(), _move, _rotate, _scale, _local, ShellTheme.Separator(), _snap, .. _steps]);
        (Child, Background, Height, Padding, BorderBrush, BorderThickness) = (row, ShellTheme.Chrome, 32, new Thickness(4, 0), ShellTheme.Line, new Thickness(0, 1, 0, 0));
    }

    public void Show(ShellState state)
    {
        var selected = _editor.ShellSelected is not null;
        _position.IsEnabled = selected;
        _position.Refresh();
        _move.Show(!state.Hand && state.Tool == GizmoTool.Move);
        _rotate.Show(!state.Hand && state.Tool == GizmoTool.Rotate);
        _scale.Show(!state.Hand && state.Tool == GizmoTool.Scale);
        _local.Show(state.LocalSpace);
        _snap.Show(state.Snap);
        foreach (var step in _steps)
        {
            step.Refresh();
        }
    }

    private static PropertyRow Step(string label, Func<float> get, Action<double> set, double drag)
    {
        var row = PropertyEditors.Number(label, () => get(), set, drag);
        row.Width = 165;
        return row;
    }

    private double[] Position() =>
        _editor.ShellSelected?.Transform.Position is { } p ? [p.X, p.Y, p.Z] : [0, 0, 0];

    private void SetPosition(double[] v)
    {
        if (_editor.ShellSelected is { } target)
        {
            _editor.ShellEdit("Move", () => target.Transform.Position = new Vector3((float)v[0], (float)v[1], (float)v[2]));
        }
    }
}

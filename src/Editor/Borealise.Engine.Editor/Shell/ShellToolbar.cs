// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The big toolbar under the menus, in groups: the scene (save, undo, redo); the scene tools (hand, move, rotate,
/// scale); the handles (pivot or center, global or local, snapping; 3D only); Play Mode (play, pause, step); and on the
/// right the scripts' state and the build's. Buttons give commands to the editor; <see cref="Show"/> sets them from its state.
/// </summary>
internal sealed class ShellToolbar : Border
{
    private readonly Button _undo, _redo, _save;
    private readonly ToggleButton _hand, _move, _rotate, _scale, _rect, _pivot, _local, _snap, _play, _pause;
    private readonly Button _step;
    private readonly StackPanel _handles, _editing;
    private readonly ToggleButton _testLayout;
    private readonly TextBlock _scripts = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(8, 0) };
    private readonly TextBlock _build = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = ShellTheme.Warning };
    private readonly TextBlock _time = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(6, 0) };

    /// <param name="toggleLayout">Switches between the editor layout and the test layout (only Scene and Game).</param>
    public ShellToolbar(EditorApp editor, Action toggleLayout)
    {
        _testLayout = ShellTheme.Toggle(Icons.Gamepad2, "Test layout: only Scene and Game, with Play, Pause and Step (click again for the editor)", toggleLayout);
        _save = ShellTheme.IconButton(Icons.Save, "Save Scene (Ctrl+S)", editor.ShellSave);
        _undo = ShellTheme.IconButton(Icons.Undo2, "Undo (Ctrl+Z)", editor.ShellUndo);
        _redo = ShellTheme.IconButton(Icons.Redo2, "Redo (Ctrl+Y)", editor.ShellRedo);
        _hand = ShellTheme.Toggle(Icons.Hand, "Hand: left drag pans (Q)", editor.ShellHand);
        _move = ShellTheme.Toggle(Icons.Move, "Move (W or V)", () => editor.ShellTool(GizmoTool.Move));
        _rotate = ShellTheme.Toggle(Icons.RotateCw, "Rotate (E)", () => editor.ShellTool(GizmoTool.Rotate));
        _scale = ShellTheme.Toggle(Icons.Scale3D, "Scale (R)", () => editor.ShellTool(GizmoTool.Scale));
        _rect = ShellTheme.Toggle(Icons.SquareDashed, "Rectangle (T): drag corners and edges to resize; Shift keeps the proportions, Alt resizes from the middle", () => editor.ShellTool(GizmoTool.Rect));
        _pivot = ShellTheme.Toggle(Icons.Crosshair, "Center: handles at the selection's bounds center (off: at the pivot)", editor.ShellTogglePivot);
        _local = ShellTheme.Toggle(Icons.Cuboid, "Local: handles follow the object's rotation (off: world axes)", editor.ShellToggleLocal);
        _snap = ShellTheme.Toggle(Icons.Magnet, "Snap to the grid without Ctrl (Ctrl then turns it off)", editor.ShellToggleSnap);
        _play = ShellTheme.Toggle(Icons.Play, "Play (Ctrl+P)", editor.ShellTogglePlay);
        _pause = ShellTheme.Toggle(Icons.Pause, "Pause (Ctrl+Shift+P)", editor.ShellTogglePause);
        _step = ShellTheme.IconButton(Icons.StepForward, "One frame forward (Ctrl+Alt+P); pauses a running game", editor.ShellStep);
        var recompile = ShellTheme.IconButton(Icons.RefreshCw, "Recompile scripts", editor.ShellRecompile, 26);
        _handles = Group(ShellTheme.Separator(), _pivot, _local, _snap);

        _editing = Group(_save, ShellTheme.Separator(), _undo, _redo, ShellTheme.Separator(), _hand, _move, _rotate, _scale, _rect, _handles, ShellTheme.Separator());
        var left = Group(_editing, _play, _pause, _step, _time);
        var right = Group(_build, _scripts, recompile, ShellTheme.Separator(), _testLayout);
        right.HorizontalAlignment = HorizontalAlignment.Right;

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        row.Children.Add(left);
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        (Child, Background, Padding, BorderBrush, BorderThickness) = (row, ShellTheme.Chrome, new Thickness(6, 4), ShellTheme.Line, new Thickness(0, 0, 0, 1));
    }

    /// <summary>In the test layout only Play, Pause, Step and the layout switch stay.</summary>
    public void ShowLayout(bool test)
    {
        _editing.IsVisible = !test;
        _testLayout.Show(test);
    }

    public void Show(ShellState state)
    {
        _undo.IsEnabled = !state.Playing && state.UndoLabel is not null;
        ToolTip.SetTip(_undo, state.UndoLabel is { Length: > 0 } undo ? $"Undo {undo} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        _redo.IsEnabled = !state.Playing && state.RedoLabel is not null;
        ToolTip.SetTip(_redo, state.RedoLabel is { Length: > 0 } redo ? $"Redo {redo} (Ctrl+Y)" : "Redo (Ctrl+Y)");
        _save.IsEnabled = !state.Playing;
        _save.Foreground = state.Dirty ? ShellTheme.Accent : ShellTheme.Text;
        _hand.Show(state.Hand);
        _move.Show(!state.Hand && state.Tool == GizmoTool.Move);
        _rotate.Show(!state.Hand && state.Tool == GizmoTool.Rotate);
        _scale.Show(!state.Hand && state.Tool == GizmoTool.Scale);
        _rect.IsVisible = !state.Is3D;
        _rect.Show(!state.Hand && state.Tool == GizmoTool.Rect);
        _pivot.IsVisible = _local.IsVisible = state.Is3D;
        _pivot.Show(state.PivotCenter);
        _local.Show(state.LocalSpace);
        _snap.Show(state.Snap);
        _play.Show(state.Playing);
        ToolTip.SetTip(_play, state.Playing ? "Stop (Ctrl+P)" : "Play (Ctrl+P)");
        _pause.IsEnabled = state.Playing;
        _pause.Show(state.Paused);
        _step.IsEnabled = state.Playing;
        _time.Text = state.Playing ? $"t = {state.PlayTime:0.00}s   {(state.Kept == 0 ? "Changes go back at Stop" : state.Kept == 1 ? "1 change is kept at Stop" : $"{state.Kept} changes are kept at Stop")}" : "";
        _time.Foreground = state.Playing ? ShellTheme.Warning : ShellTheme.Muted;
        Background = state.Playing ? ShellTheme.PlayingSoft : ShellTheme.Chrome;
        _scripts.Text = state.Scripts;
        _scripts.Foreground = state.ScriptState switch
        {
            ScriptState.Failed => ShellTheme.Error,
            ScriptState.Compiling => ShellTheme.Warning,
            _ => ShellTheme.Muted,
        };
        _build.Text = state.Build ?? "";
    }

    private static StackPanel Group(params Control[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.AddRange(children);
        return panel;
    }
}

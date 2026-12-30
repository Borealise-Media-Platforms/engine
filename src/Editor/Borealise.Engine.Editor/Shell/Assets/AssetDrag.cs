// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// Dragging files out of the Project view: onto a folder (in the tree or among the files) to move them there, onto an asset field
/// (<see cref="AssetDrop"/>), or onto the engine's view, where the ImGui panels (Scene, the tool inspectors) take them as their own asset
/// drag: the editor offers it as an external drag source (<see cref="EditorApp.ShellDragAsset"/>) while the view gets the pointer and the
/// left button. The pressed control keeps the pointer (Avalonia captures it on press), so the moves reach this area wherever they go.
/// </summary>
internal sealed class AssetDrag
{
    private const double Threshold = 5;
    private static readonly Cursor Moving = new(StandardCursorType.DragMove);
    private static readonly Cursor Refused = new(StandardCursorType.No);
    private readonly Control _area;
    private readonly EditorApp _editor;
    private readonly EngineView _view;
    private readonly Func<PointerEventArgs, IReadOnlyList<ProjectEntry>> _filesAt;
    private readonly Func<PointerEventArgs, bool, bool> _folder;
    private (IReadOnlyList<ProjectEntry> Files, Point At)? _pressed;
    private bool _dragging;

    /// <param name="filesAt">What a press here would drag, the file under the pointer first; empty: nothing.</param>
    /// <param name="folder">Lights the folder under the pointer, or with true moves the dragged files into it; false when there is none.</param>
    public AssetDrag(Control area, EditorApp editor, EngineView view, Func<PointerEventArgs, IReadOnlyList<ProjectEntry>> filesAt, Func<PointerEventArgs, bool, bool> folder)
    {
        (_area, _editor, _view, _filesAt, _folder) = (area, editor, view, filesAt, folder);
        area.AddHandler(InputElement.PointerPressedEvent, Pressed, RoutingStrategies.Bubble, handledEventsToo: true); // after the files know what is picked
        area.AddHandler(InputElement.PointerMovedEvent, Moved, RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerReleasedEvent, Released, RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => End(), RoutingStrategies.Bubble | RoutingStrategies.Direct, handledEventsToo: true);
    }

    /// <summary>What is being dragged now.</summary>
    public IReadOnlyList<ProjectEntry> Files => _dragging && _pressed is { } pressed ? pressed.Files : [];

    /// <summary>The file a field or the scene gets: the one under the pointer at the press, when it is an asset.</summary>
    private static ProjectEntry? First(IReadOnlyList<ProjectEntry> files) => files[0] is { Guid: not null } first ? first : null;

    /// <summary>How the scene is told of it: the path, of a cut with its part.</summary>
    private static string Named(ProjectEntry file) => file.Part is { } part ? $"{file.Path}#{part}" : file.Path;

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_area);
        _pressed = point.Properties.IsLeftButtonPressed && _filesAt(e) is { Count: > 0 } files ? (files, point.Position) : null;
        _dragging = false;
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } pressed)
        {
            return;
        }

        var at = e.GetPosition(_area);
        _dragging |= Math.Abs(at.X - pressed.At.X) + Math.Abs(at.Y - pressed.At.Y) > Threshold;
        if (!_dragging)
        {
            return;
        }

        var field = First(pressed.Files) is { } file ? AssetDrop.Over(e, _area, file) : null;
        _area.Cursor = field == false ? Refused : Moving;
        if (_folder(e, false) || field is not null)
        {
            return;
        }

        if (First(pressed.Files) is { } first && _view.IsUnder(e))
        {
            _editor.ShellDragAsset = Named(first);
            _editor.ShellDragMore = [.. pressed.Files.Skip(1).Where(f => f.Guid is not null).Select(Named)];
            _view.DragTo(e, down: true);
        }
    }

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressed is { } pressed && _dragging)
        {
            var taken = First(pressed.Files) is { } file && AssetDrop.Drop(e, _area, file);
            if (_editor.ShellDragAsset is not null)
            {
                if (taken || !_view.IsUnder(e))
                {
                    (_editor.ShellDragAsset, _editor.ShellDragMore) = (null, []); // it only passed over the scene
                }

                _view.DragTo(e, down: false); // the ImGui target under the pointer takes the drop on the next frame
                _editor.ShellDragEnding = _editor.ShellDragAsset is not null;
            }

            if (!taken && !_view.IsUnder(e))
            {
                _folder(e, true);
            }
        }

        End();
    }

    private void End()
    {
        AssetDrop.Unlight();
        (_pressed, _dragging) = (null, false);
        _area.Cursor = null;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// Dragging an asset out of the Project view: onto a folder (in the tree or the list) to move it there, or onto the
/// engine's view, where the ImGui panels (Scene, the tool inspectors) take it as their own asset drag: the editor offers
/// it as an external drag source (<see cref="EditorApp.ShellDragAsset"/>) while the view gets the pointer and the left
/// button. The pressed row keeps the pointer (Avalonia captures it on press), so the moves reach this area wherever
/// they go.
/// </summary>
internal sealed class AssetDrag
{
    private const double Threshold = 5;
    private readonly Control _area;
    private readonly EditorApp _editor;
    private readonly EngineView _view;
    private readonly Func<PointerEventArgs, string?> _assetAt;
    private readonly Func<PointerEventArgs, string?> _folderAt;
    private readonly Action<string, string> _moveInto;
    private (string Path, Point At)? _pressed;
    private bool _dragging;

    /// <param name="assetAt">The asset (path in Assets) of the row under the pointer, or null.</param>
    /// <param name="folderAt">The Assets folder under the pointer ("" for the root), or null.</param>
    /// <param name="moveInto">Moves an asset (first) into a folder (second).</param>
    public AssetDrag(Control area, EditorApp editor, EngineView view, Func<PointerEventArgs, string?> assetAt, Func<PointerEventArgs, string?> folderAt, Action<string, string> moveInto)
    {
        (_area, _editor, _view, _assetAt, _folderAt, _moveInto) = (area, editor, view, assetAt, folderAt, moveInto);
        area.AddHandler(InputElement.PointerPressedEvent, Pressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerMovedEvent, Moved, RoutingStrategies.Bubble, handledEventsToo: true);
        area.AddHandler(InputElement.PointerReleasedEvent, Released, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_area);
        _pressed = point.Properties.IsLeftButtonPressed && _assetAt(e) is { } path ? (path, point.Position) : null;
        _dragging = false;
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } pressed)
        {
            return;
        }

        var at = e.GetPosition(_area);
        if (!_dragging && Math.Abs(at.X - pressed.At.X) + Math.Abs(at.Y - pressed.At.Y) > Threshold)
        {
            _dragging = true;
            _area.Cursor = new Cursor(StandardCursorType.DragMove);
        }

        if (_dragging && _view.IsUnder(e))
        {
            _editor.ShellDragAsset = pressed.Path;
            _view.DragTo(e, down: true);
        }
    }

    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressed is { } pressed && _dragging)
        {
            if (_editor.ShellDragAsset is not null)
            {
                _view.DragTo(e, down: false); // the ImGui target under the pointer takes the drop on the next frame
                _editor.ShellDragEnding = true;
            }

            if (!_view.IsUnder(e) && _folderAt(e) is { } folder)
            {
                _moveInto(pressed.Path, folder);
            }
        }

        (_pressed, _dragging) = (null, false);
        _area.Cursor = null;
    }
}

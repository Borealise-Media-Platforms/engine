// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Avalonia.Controls;

namespace Borealise.Engine.Editor.Shell.Structure;

/// <summary>The Structure tree's edits: a row's context menu, moving by drag, folding.</summary>
internal sealed partial class StructurePanel
{
    /// <summary>A row's menu: Create (as a child), then what the Scene view's menu has. Filled when it opens, so it lists the current component types.</summary>
    private ContextMenu Menu(GameObject gameObject)
    {
        var menu = new ContextMenu();
        menu.Opening += (_, _) =>
        {
            var create = new MenuItem { Header = "Create" };
            ShellMenu.Fill(create, _editor.ShellCreateEntries(gameObject), action =>
            {
                _open.Add(gameObject.Id); // show the new child
                _editor.Shell(action);
            });
            menu.Items.Clear();
            ShellMenu.Fill(menu, _editor.ShellRowEntries(gameObject), _editor.Shell);
            menu.Items.Insert(0, create);
            menu.Items.Insert(1, new Separator());
        };
        menu.Items.Add(new MenuItem { Header = "" }); // something to open: the items come at Opening
        return menu;
    }

    /// <summary>The menu beside the rows: a new object at the top of the scene, and Paste.</summary>
    private ContextMenu EmptyMenu()
    {
        var menu = new ContextMenu();
        menu.Opening += (_, _) =>
        {
            var create = new MenuItem { Header = "Create" };
            ShellMenu.Fill(create, _editor.ShellCreateEntries(null), _editor.Shell);
            var paste = new MenuItem { Header = "Paste", InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.V, Avalonia.Input.KeyModifiers.Control), IsEnabled = _editor.ShellContext.CanPaste };
            paste.Click += (_, _) => _editor.Shell(_editor.ShellContext.Paste);
            menu.Items.Clear();
            menu.Items.Add(create);
            menu.Items.Add(paste);
        };
        menu.Items.Add(new MenuItem { Header = "" }); // something to open: the items come at Opening
        return menu;
    }

    /// <summary>
    /// A press on a row: with Ctrl it adds or takes out, with Shift it selects all rows from the one selected last. Alone it
    /// changes nothing yet: the row may be about to be dragged, to a field of the object Properties show (<see cref="Released"/>).
    /// </summary>
    private void Click(GameObject gameObject, Avalonia.Input.PointerPressedEventArgs e)
    {
        _chosenHere = gameObject.Id;
        var several = _editor.ShellSelectedAll.Count > 1 && _editor.ShellIsSelected(gameObject.Id);
        if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Control))
        {
            _editor.ShellToggleSelected(gameObject);
        }
        else if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift) && _editor.ShellSelectedId is { } from && _editor.ShellScene is { } scene)
        {
            var ids = _rows.Children.OfType<StructureRow>().Select(r => r.Id).ToList();
            var (start, end) = (ids.IndexOf(from), ids.IndexOf(gameObject.Id));
            var range = start < 0 ? [gameObject.Id] : ids[Math.Min(start, end)..(Math.Max(start, end) + 1)];
            // The one the range began at stays last, so the next Shift+click goes from there again.
            _editor.ShellSelectAll([.. range.Where(id => id != from).Append(from).Distinct().Select(scene.FindById).OfType<GameObject>()]);
        }
        else if (!several && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _editor.ShellSelect(gameObject);
        }
    }

    /// <summary>The left button came up on the row it went down on: that one is selected, alone.</summary>
    private void Released(Guid id)
    {
        if (_editor.ShellScene?.FindById(id) is { } gameObject)
        {
            _chosenHere = id;
            _editor.ShellSelect(gameObject);
        }
    }

    /// <summary>Selects the row above or below the selected one.</summary>
    private void Step(int by)
    {
        var ids = _rows.Children.OfType<StructureRow>().Select(r => r.Id).ToList();
        var at = _editor.ShellSelectedId is { } selected ? ids.IndexOf(selected) : -1;
        var next = at < 0 ? 0 : Math.Clamp(at + by, 0, ids.Count - 1);
        if (ids.Count > 0 && _editor.ShellScene?.FindById(ids[next]) is { } gameObject)
        {
            _editor.ShellSelect(gameObject);
            _rows.Children.OfType<StructureRow>().ElementAt(next).BringIntoView();
        }
    }

    /// <summary>Puts the dragged object, or the selection it is part of, at a place in the tree. False when it cannot go there; without <paramref name="now"/> that is only asked.</summary>
    private bool Put(Guid dragged, Guid? at, TreePlace place, bool now)
    {
        if (_editor.ShellScene is not { } scene || scene.FindById(dragged) is not { } gameObject || (at is { } id && scene.FindById(id) is null))
        {
            return false;
        }

        var (going, target) = (_editor.ShellActOn(gameObject), at is { } there ? scene.FindById(there) : null);
        if (!TreeOrder.CanMove(going, target, place))
        {
            return false;
        }

        if (now)
        {
            _editor.Shell(() =>
            {
                if (TreeOrder.Move(going, target, place))
                {
                    _editor.ShellContext.Changed("Move in Structure", typeof(Transform));
                }
            });
            if (target is not null && place is TreePlace.Inside or TreePlace.InsideFirst)
            {
                _open.Add(target!.Id); // show where it went
            }
        }

        return true;
    }

    /// <summary>The arrow keys: right opens, left closes, and from a closed one goes to what it is in.</summary>
    private void Fold(GameObject gameObject, bool open)
    {
        if (gameObject.Transform.Children.Count > 0 && _open.Contains(gameObject.Id) != open)
        {
            Refold(gameObject.Id);
        }
        else if (!open && gameObject.Transform.Parent is { } parent)
        {
            _editor.ShellSelect(parent.GameObject);
        }
    }

    private void Refold(Guid id)
    {
        if (!_open.Remove(id))
        {
            _open.Add(id);
        }

        Rebuild(force: true);
    }
}

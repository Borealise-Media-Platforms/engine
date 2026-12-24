// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia.Controls;

namespace Borealise.Engine.Editor.Shell.Structure;

/// <summary>The Structure tree's edits: a row's context menu, reparenting by drag, folding.</summary>
internal sealed partial class StructurePanel
{
    /// <summary>A row's menu: Create (as a child), Rename, Copy, Paste, Duplicate, Delete. Filled when it opens, so it lists the current component types.</summary>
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
            var delete = new MenuItem { Header = "Delete", InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Delete) };
            delete.Click += (_, _) => _editor.ShellDelete(gameObject);
            menu.Items.Clear();
            menu.Items.Add(create);
            menu.Items.Add(new Separator());
            var rename = new MenuItem { Header = "Rename", InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.F2) };
            rename.Click += (_, _) => _editor.ShellRename?.Invoke();
            menu.Items.Add(rename);
            foreach (var (header, key, run) in new (string, Avalonia.Input.Key, Action)[]
            {
                ("Copy", Avalonia.Input.Key.C, () => _editor.ShellContext.Copy(gameObject)),
                ("Paste beside", Avalonia.Input.Key.V, () => { _editor.ShellContext.Session.Selection.Select(gameObject); _editor.ShellContext.Paste(); }),
                ("Duplicate", Avalonia.Input.Key.D, () => { _editor.ShellContext.Session.Selection.Select(gameObject); _editor.ShellContext.Duplicate(gameObject); }),
            })
            {
                var item = new MenuItem { Header = header, InputGesture = new Avalonia.Input.KeyGesture(key, Avalonia.Input.KeyModifiers.Control), IsEnabled = key != Avalonia.Input.Key.V || _editor.ShellContext.CanPaste };
                item.Click += (_, _) => _editor.Shell(run);
                menu.Items.Add(item);
            }

            menu.Items.Add(delete);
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

    private void Reparent(Guid moved, Guid? parent)
    {
        if (_editor.ShellScene is not { } scene || scene.FindById(moved) is not { } gameObject)
        {
            return;
        }

        var target = parent is { } id ? scene.FindById(id) : null;
        if ((parent is null || target is not null) && StructureDrag.CanReparent(gameObject, target))
        {
            _editor.ShellEdit("Reparent", () => gameObject.Transform.SetParent(target?.Transform));
            if (target is not null)
            {
                _open.Add(target.Id); // show where it went
            }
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

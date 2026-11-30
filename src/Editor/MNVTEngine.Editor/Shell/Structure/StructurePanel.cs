// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using MNVTEngine.Editor.Services;
using MNVTEngine.Scenes;

namespace MNVTEngine.Editor.Shell.Structure;

/// <summary>
/// The scene's objects as a tree with the eye, lock and pin columns: pinned objects first, then the roots and their
/// children, folded or open. A search shows the matching objects with the parents that lead to them. The rows are rebuilt
/// only when something they show changed (<see cref="StructureSnapshot"/>); a click selects, as in the Hierarchy.
/// </summary>
internal sealed class StructurePanel : DockPanel
{
    private readonly EditorApp _editor;
    private readonly TextBox _search = new() { PlaceholderText = "Search objects", FontSize = 12, MinHeight = 24, Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0), Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _rows = new();
    private readonly HashSet<Guid> _open = [];
    private readonly StructureActions _actions;
    private int _shown;

    public StructurePanel(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        Width = 280;
        _actions = new StructureActions(
            o =>
            {
                Focus(); // so Delete reaches the tree
                editor.ShellSelect(o);
            },
            o => Refold(o.Id),
            editor.ShellToggleHidden,
            editor.ShellToggleLocked,
            editor.ShellTogglePinned,
            Menu);
        var header = new StackPanel();
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions($"*,{StructureRow.ColumnWidth},{StructureRow.ColumnWidth},{StructureRow.ColumnWidth}") };
        columns.Children.Add(new TextBlock { Text = "Structure", FontSize = 13, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = ShellTheme.Text });
        foreach (var (icon, column) in new[] { (Icons.Eye, 1), (Icons.Lock, 2), (Icons.Pin, 3) })
        {
            var glyph = new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont, FontSize = 12, Foreground = ShellTheme.Muted, TextAlignment = Avalonia.Media.TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(glyph, column);
            columns.Children.Add(glyph);
        }

        header.Children.AddRange([columns, _search]);
        var top = new Border { Child = header, Padding = new Thickness(8), BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
        SetDock(top, Dock.Top);
        var edge = new Border { Width = 1, Background = ShellTheme.Line };
        SetDock(edge, Dock.Right);
        var scroll = new ScrollViewer { Content = _rows, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Background = Avalonia.Media.Brushes.Transparent };
        Children.AddRange([top, edge, scroll]);
        _ = new StructureDrag(scroll, _rows, Reparent);
        _search.TextChanged += (_, _) => Show(force: true);
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Delete && !_search.IsFocused && _editor.ShellSelected is { } selected)
            {
                _editor.ShellDelete(selected);
                e.Handled = true;
            }
        };
        Focusable = true;
    }

    /// <summary>Rebuilds the rows if the scene, the selection, the switches, the folds or the search changed.</summary>
    public void Show(bool force = false)
    {
        if (_editor.ShellScene is not { } scene || _editor.ShellVisibility is not { } visibility)
        {
            return;
        }

        var search = _search.Text?.Trim() ?? "";
        // The selection only repaints rows: rebuilding them would drop a row whose context menu is opening.
        var snapshot = StructureSnapshot.Of(scene, visibility, null, _open, search);
        if (!force && snapshot == _shown)
        {
            Highlight();
            return;
        }

        _shown = snapshot;
        _rows.Children.Clear();
        var pinned = scene.GameObjects.Where(o => !o.IsDestroyed && visibility.IsPinned(o)).ToArray();
        foreach (var gameObject in pinned)
        {
            _rows.Children.Add(Row(gameObject, 0, null, visibility));
        }

        if (pinned.Length > 0)
        {
            _rows.Children.Add(new Border { Height = 1, Background = ShellTheme.Line, Margin = new Thickness(0, 3) });
        }

        var matches = search.Length == 0 ? null : StructureSnapshot.Matching(scene, search);
        foreach (var root in scene.RootObjects)
        {
            Add(root, 0, visibility, matches);
        }
    }

    private void Highlight()
    {
        var selected = _editor.ShellSelectedId;
        foreach (var row in _rows.Children.OfType<StructureRow>())
        {
            row.Show(row.Id == selected);
        }
    }

    private void Add(GameObject gameObject, int depth, SceneVisibility visibility, HashSet<GameObject>? matches)
    {
        if (matches is not null && !matches.Contains(gameObject))
        {
            return;
        }

        var children = gameObject.Transform.Children;
        var open = matches is not null || _open.Contains(gameObject.Id);
        _rows.Children.Add(Row(gameObject, depth, children.Count == 0 ? null : open, visibility));
        if (open)
        {
            foreach (var child in children)
            {
                Add(child.GameObject, depth + 1, visibility, matches);
            }
        }
    }

    private StructureRow Row(GameObject gameObject, int depth, bool? open, SceneVisibility visibility) =>
        new(gameObject, depth, open, new StructureFlags(
            gameObject.Id == _editor.ShellSelectedId,
            gameObject.ActiveInHierarchy,
            visibility.IsHiddenSelf(gameObject),
            visibility.IsLockedSelf(gameObject),
            visibility.IsPinned(gameObject)), _actions);

    /// <summary>A row's menu: Create (as a child), Delete. Filled when it opens, so it lists the current component types.</summary>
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
            menu.Items.Add(delete);
        };
        menu.Items.Add(new MenuItem { Header = "" }); // something to open: the items come at Opening
        return menu;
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

        Show(force: true);
    }
}

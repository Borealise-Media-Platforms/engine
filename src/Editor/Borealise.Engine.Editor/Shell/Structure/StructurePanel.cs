// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Shell.Structure;

/// <summary>
/// The scene's objects as a tree under the scene's name (the playing copy's in Play Mode), the objects kept with
/// DontDestroyOnLoad under their own header, with the eye, lock and pin columns: pinned objects first, then the roots and their
/// children, folded or open. A search shows the matching objects with the parents that lead to them. Only
/// the rows that show something else change (<see cref="StructureSnapshot"/>, <see cref="RowChanges"/>), at most four times a second while a game makes
/// objects, so an open menu and the row under the mouse stay; a click selects, as in the Hierarchy. An object
/// selected elsewhere (in the scene) is revealed: what it is in opens, and its row is scrolled to.
/// </summary>
internal sealed partial class StructurePanel : Docking.ShellPanel
{
    private readonly EditorApp _editor;
    private readonly TextBox _search = new() { PlaceholderText = "Search objects", FontSize = 12, MinHeight = 24, Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0), Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _rows = new();
    private readonly HashSet<Guid> _open = [];
    private readonly StructureActions _actions;
    private readonly StructureDrag _drag;
    private readonly EmptyState _nothing, _empty;
    private const int PlayingEvery = 250;
    private int _shown;
    private long _builtAt;
    private int _revealed = -1; // the selection that was scrolled to
    private Guid? _chosenHere;

    public StructurePanel(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        _actions = new StructureActions(
            (o, e) =>
            {
                Focus(); // so Delete reaches the tree
                Click(o, e);
            },
            o => Refold(o.Id),
            editor.ShellToggleHidden,
            editor.ShellToggleLocked,
            editor.ShellTogglePinned,
            Menu,
            o => editor.ShellContext.OpenPrefabRequest = o.Prefab.Guid);
        _nothing = new EmptyState(Icons.Search, "") { IsVisible = false }.With("Clear the search", () => _search.Text = "");
        _empty = new EmptyState(Icons.Box, "The scene is empty.") { IsVisible = false };
        _empty.With("Add an object", () => ShellMenu.Open(_empty.Buttons.First(), _editor.ShellCreateEntries(null), _editor.Shell));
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
        var landing = new Border { BorderBrush = ShellTheme.Accent, BorderThickness = new Thickness(0, 2, 0, 0), Height = 2, IsVisible = false, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top };
        var scroll = new ScrollViewer { Content = new StackPanel { Children = { new Grid { Children = { _rows, landing } }, _nothing, _empty } }, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Background = Avalonia.Media.Brushes.Transparent };
        Children.AddRange([top, edge, scroll]);
        scroll.ContextMenu = EmptyMenu();
        _drag = new StructureDrag(scroll, _rows, landing, Put, Released, id => _editor.ShellScene?.FindById(id), id =>
        {
            _open.Add(id);
            Rebuild();
        });
        _search.TextChanged += (_, _) =>
        {
            Rebuild(force: true);
            if (string.IsNullOrWhiteSpace(_search.Text))
            {
                Reveal(); // what was found and selected is somewhere in the whole tree now
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape && _drag.Cancel())
            {
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.Delete && !_search.IsFocused && _editor.ShellSelected is { } selected)
            {
                _editor.ShellDelete(selected);
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.F2 && _editor.ShellSelected is not null)
            {
                _editor.ShellRename?.Invoke();
                e.Handled = true;
            }
            else if (e.Key is Avalonia.Input.Key.Up or Avalonia.Input.Key.Down && !_search.IsFocused)
            {
                Step(e.Key == Avalonia.Input.Key.Up ? -1 : 1);
                e.Handled = true;
            }
            else if (e.Key is Avalonia.Input.Key.Left or Avalonia.Input.Key.Right && !_search.IsFocused && _editor.ShellSelected is { } folded)
            {
                Fold(folded, open: e.Key == Avalonia.Input.Key.Right);
                e.Handled = true;
            }
        };
        Focusable = true;
    }

    public override string Title => "Structure";

    public override string Icon => Icons.ListTree;

    public override void Show()
    {
        if (_editor.ShellContext?.PlayMode.IsPlaying == true && Environment.TickCount64 - _builtAt < PlayingEvery)
        {
            Highlight();
        }
        else
        {
            Rebuild();
        }

        if (_editor.ShellContext?.Session.Selection is { } selection && selection.Version != _revealed)
        {
            _revealed = selection.Version;
            if (selection.Id is { } id && id != _chosenHere)
            {
                Reveal();
            }

            _chosenHere = null;
        }
    }

    /// <summary>Opens what the selected object is in and scrolls to its row. A search stays: what it does not find is not shown.</summary>
    private void Reveal()
    {
        if (_editor.ShellSelected is not { } selected)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_search.Text))
        {
            for (var above = selected.Transform.Parent; above is not null; above = above.Parent)
            {
                _open.Add(above.GameObject.Id);
            }

            Rebuild();
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(() => _rows.Children.OfType<StructureRow>().LastOrDefault(r => r.Id == selected.Id)?.BringIntoView(), Avalonia.Threading.DispatcherPriority.Loaded); // new rows have no place yet
    }

    /// <summary>Rebuilds the rows if the scene, the selection, the switches, the folds or the search changed.</summary>
    private void Rebuild(bool force = false)
    {
        if (_editor.ShellScene is not { } scene || _editor.ShellVisibility is not { } visibility)
        {
            return;
        }

        var search = _search.Text?.Trim() ?? "";
        // The selection only repaints rows: rebuilding them would drop a row whose context menu is opening.
        var title = _editor.ShellContext.PlayMode.IsPlaying ? $"{scene.Name} (playing)" : _editor.ShellContext.Session.DisplayName;
        var snapshot = HashCode.Combine(StructureSnapshot.Of(scene, visibility, null, _open, search), title);
        if (!force && snapshot == _shown)
        {
            Highlight();
            return;
        }

        (_shown, _builtAt) = (snapshot, Environment.TickCount64);
        var rows = new List<object>(); // each a StructureLook, a title or a line
        rows.Add(new Words(title, "The scene being edited; in Play Mode, the copy that plays."));
        var pinned = scene.GameObjects.Where(o => !o.IsDestroyed && visibility.IsPinned(o)).ToArray();
        foreach (var gameObject in pinned)
        {
            rows.Add(Look(gameObject, 0, null, visibility, pinned: true));
        }

        if (pinned.Length > 0)
        {
            rows.Add(new Line());
        }

        var matches = search.Length == 0 ? null : StructureSnapshot.Matching(scene, search);
        foreach (var root in scene.RootObjects.Where(r => !r.PersistsAcrossLoads))
        {
            Add(rows, root, 0, visibility, matches);
        }

        // Objects kept with DontDestroyOnLoad belong to no scene file and move into every scene loaded next.
        if (scene.PersistentObjects.ToArray() is { Length: > 0 } persistent)
        {
            rows.Add(new Words("DontDestroyOnLoad", "Objects kept with DontDestroyOnLoad: they move into every scene the game loads next."));
            foreach (var root in persistent)
            {
                Add(rows, root, 0, visibility, matches);
            }
        }

        _nothing.Show(matches?.Count == 0);
        _nothing.Words = $"Nothing here is called \"{search}\".";
        var playing = _editor.ShellContext.PlayMode.IsPlaying;
        _empty.Show(matches is null && !scene.GameObjects.Any(o => !o.IsDestroyed));
        _empty.Words = playing ? "The scene is empty. What is added while the game plays goes away with Stop." : "The scene is empty.";
        _empty.Buttons.First().IsEnabled = !playing;

        RowChanges.Apply(_rows.Children, rows, row => row is StructureRow one ? one.Look : row.Tag, look => look switch
        {
            StructureLook one => new StructureRow(one, _actions),
            Words words => Header(words),
            _ => new Border { Tag = look, Height = 1, Background = ShellTheme.Line, Margin = new Thickness(0, 3) },
        });
        Highlight();
    }

    private sealed record Words(string Text, string Tip);

    private sealed record Line;

    private static Border Header(Words title)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        line.Children.AddRange([
            new TextBlock { Text = Icons.Boxes, FontFamily = ShellTheme.IconFont, FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = title.Text, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = ShellTheme.Text, VerticalAlignment = VerticalAlignment.Center },
        ]);
        var header = new Border { Tag = title, Child = line, Padding = new Thickness(8, 4), BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
        ToolTip.SetTip(header, title.Tip);
        return header;
    }

    private void Highlight()
    {
        foreach (var row in _rows.Children.OfType<StructureRow>())
        {
            row.Show(_editor.ShellIsSelected(row.Id));
        }
    }

    private void Add(List<object> rows, GameObject gameObject, int depth, SceneVisibility visibility, HashSet<GameObject>? matches)
    {
        if (matches is not null && !matches.Contains(gameObject))
        {
            return;
        }

        var children = gameObject.Transform.Children;
        var open = matches is not null || _open.Contains(gameObject.Id);
        rows.Add(Look(gameObject, depth, children.Count == 0 ? null : open, visibility));
        if (open)
        {
            foreach (var child in children)
            {
                Add(rows, child.GameObject, depth + 1, visibility, matches);
            }
        }
    }

    private static StructureLook Look(GameObject gameObject, int depth, bool? open, SceneVisibility visibility, bool pinned = false) =>
        StructureLook.Of(gameObject, depth, open, new StructureFlags(
            gameObject.ActiveInHierarchy,
            visibility.IsHiddenSelf(gameObject),
            visibility.IsLockedSelf(gameObject),
            visibility.IsPinned(gameObject)), pinned);
}

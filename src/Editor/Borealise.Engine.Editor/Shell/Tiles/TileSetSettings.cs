// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Editor.Shell.Sheets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Tiles;

internal enum TileSetPage
{
    Shapes,
    Tags,
    AutoTiles,
    Animations,
}

/// <summary>
/// The right side of the Tile Set editor: the sheet and its grid, and a page each for the shapes and tags of the chosen tiles, the
/// auto tiles and the animations. A page that asks for tiles gets the next click on the sheet.
/// </summary>
internal sealed class TileSetSettings : StackPanel
{
    private static readonly (TileShape Shape, string Tip)[] Shapes =
    [
        (TileShape.Full, "All of it"), (TileShape.None, "Nothing: walked through"), (TileShape.Bottom, "Lower half"), (TileShape.Top, "Upper half"), (TileShape.Left, "Left half"), (TileShape.Right, "Right half"),
        (TileShape.SlopeUp, "Slope up to the right"), (TileShape.SlopeDown, "Slope down to the right"), (TileShape.CeilingUp, "Ceiling up to the right"), (TileShape.CeilingDown, "Ceiling down to the right"),
        (TileShape.SlopeUpLow, "Gentle slope up, first half"), (TileShape.SlopeUpHigh, "Gentle slope up, second half"), (TileShape.SlopeDownHigh, "Gentle slope down, first half"), (TileShape.SlopeDownLow, "Gentle slope down, second half"),
        (TileShape.Polygon, "Own shape: drag its corners below"),
    ];

    private readonly EditorApp _editor;
    private readonly SheetView _sheet;
    private readonly Action _edited;
    private readonly SortedSet<int> _chosen = [];
    private readonly List<PropertyRow> _sheetRows = [];
    private readonly List<PropertyRow> _pageRows = [];
    private readonly StackPanel _grid = new();
    private readonly StackPanel _page = new() { Margin = new Thickness(8, 4) };
    private readonly TabStrip _pages = new();
    private readonly TileShapeView _shape = new() { Width = 236, Height = 236, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6) };
    private readonly TileShapeView _playing = new() { Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6) };
    private TileSetDocument? _document;
    private Action<int, int>? _next;
    private string _asks = "";
    private int _auto;
    private int _animation;
    private string? _built;

    public TileSetSettings(EditorApp editor, SheetView sheet, Action edited)
    {
        (_editor, _sheet, _edited) = (editor, sheet, edited);
        foreach (var title in new[] { "Shapes", "Tags", "Auto tiles", "Animations" })
        {
            _pages.Items.Add(new TabStripItem { Content = new TextBlock { Text = title, FontSize = 12 }, Padding = new Thickness(8, 4), MinHeight = 0 });
        }

        _pages.SelectedIndex = 0;
        _pages.SelectionChanged += (_, _) =>
        {
            Ask(null);
            _built = null;
            _sheet.InvalidateVisual();
        };
        Rows();
        _shape.Moved = (corner, to) => Corner(corner, to);
        _shape.Added = (corner, at) => Corner(corner, at, insert: true);
        _shape.Removed = corner => Corner(corner, null);
        _shape.Done = _edited;
        Children.AddRange([Heading("Sheet", 8), _grid, _pages, _page]);
    }

    public TileSetPage Page => (TileSetPage)Math.Max(0, _pages.SelectedIndex);

    /// <summary>The tag marked on the sheet.</summary>
    public string? Marked { get; private set; }

    public AutoTile? Auto => _document?.Set.AutoTiles.ElementAtOrDefault(_auto);

    public TileAnimation? Animation => _document?.Set.Animations.ElementAtOrDefault(_animation);

    private TileSet Set => _document!.Set;

    /// <summary>Another file: nothing is chosen.</summary>
    public void Reset()
    {
        _chosen.Clear();
        (_auto, _animation, Marked, _built) = (0, 0, null, null);
        Ask(null);
    }

    /// <summary>Tiles were clicked on the sheet.</summary>
    public void Pick(int from, int to, bool more)
    {
        if (_next is { } next)
        {
            next(from, to);
            _built = null;
            return;
        }

        if (!more)
        {
            _chosen.Clear();
        }

        var tiles = _sheet.Between(from, to).ToList();
        if (more && tiles.TrueForAll(_chosen.Contains))
        {
            _chosen.ExceptWith(tiles);
        }
        else
        {
            _chosen.UnionWith(tiles);
        }

        if (Page == TileSetPage.Animations && Set.Animations.FindIndex(a => a.Tile == from) is >= 0 and var animated)
        {
            _animation = animated;
        }

        _built = null;
    }

    public void PickAll()
    {
        _chosen.UnionWith(Enumerable.Range(0, _sheet.Count));
        _built = null;
    }

    public void Show(TileSetDocument document)
    {
        _document = document;
        _sheet.Chosen = Page is TileSetPage.Shapes or TileSetPage.Tags || (Page == TileSetPage.Animations && _next is null) ? _chosen : [];
        _sheetRows.ForEach(r => r.Refresh());
        // The page is put together again only when something on it is another one: a field would lose the keyboard.
        var built = $"{Page}|{_next is not null}{_asks}|{string.Join(',', _chosen)}|{_auto}|{_animation}|{Marked}|{Page switch
        {
            TileSetPage.Shapes => string.Join(' ', _chosen.Select(t => Set.Info(t).Shape).Distinct()),
            TileSetPage.Tags => string.Join('\n', document.Tags) + '|' + string.Join('\n', _chosen.SelectMany(t => Set.Info(t).Tags)),
            TileSetPage.AutoTiles => string.Join('\n', Set.AutoTiles.Select(a => $"{a.Name} {a.First} {a.InsideCorners} {string.Join(',', a.Middles)}")),
            _ => string.Join('\n', Set.Animations.Select(a => $"{a.Tile}:{string.Join(',', a.Frames)}")),
        }}";
        if (built != _built)
        {
            _built = built;
            Build();
        }

        _pageRows.ForEach(r => r.Refresh());
        if (Page == TileSetPage.Animations && Animation is { Frames.Count: > 0 } animation && _sheet.Picture is { } sheet)
        {
            var now = Set.SourceRect(animation.Frames[(int)(Environment.TickCount64 / 1000.0 * Math.Max(0, animation.FramesPerSecond) % animation.Frames.Count)]);
            _playing.Tile = (sheet, new Rect(now.X, now.Y, now.Width, now.Height));
            _playing.InvalidateVisual();
        }

        if (Page == TileSetPage.Shapes && _chosen.Count > 0)
        {
            _shape.Points = Set.Info(_chosen.Min).Outline();
            _shape.Tile = _sheet.Picture is { } picture && Set.SourceRect(_chosen.Min) is var at ? (picture, new Rect(at.X, at.Y, at.Width, at.Height)) : null;
            _shape.InvalidateVisual();
        }
    }

    private void Rows()
    {
        void Row(PropertyRow row)
        {
            _sheetRows.Add(row);
            _grid.Children.Add(row);
        }

        void Number(string label, Func<TileSet, int> get, Action<TileSet, int> set, bool fits = true) => Row(PropertyEditors.Number(label, () => _document is null ? 0 : get(Set), v => Edit(() =>
        {
            set(Set, (int)Math.Clamp(v, 0, 65535));
            if (fits)
            {
                FitColumns();
            }
        }), 1, integer: true));

        Row(PropertyEditors.Pick("Texture", () => [.. _editor.ShellContext.Session.Assets.Assets.Where(a => a.Type == AssetTypes.Texture).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)a.Guid))],
            () => _document is not null && _editor.ShellContext.Session.Assets.TryGetPath(Set.Texture.Guid, out var path) ? Path.GetFileName(path) : "None",
            v => Edit(() => SetTexture(v is Guid guid ? new AssetRef(guid) : AssetRef.None))));
        Number("Tile width", s => s.TileWidth, (s, v) => s.TileWidth = v);
        Number("Tile height", s => s.TileHeight, (s, v) => s.TileHeight = v);
        Number("Margin", s => s.Margin, (s, v) => s.Margin = v);
        Number("Spacing", s => s.Spacing, (s, v) => s.Spacing = v);
        Number("Columns", s => s.Columns, (s, v) => s.Columns = v, fits: false);
    }

    private void SetTexture(AssetRef texture)
    {
        var first = Set.Texture.IsNone;
        Set.Texture = texture;
        _sheet.Show(SheetGrid.Of(Set));
        if (first && _sheet.SheetSize is { Width: > 0 } size)
        {
            var guess = SpriteSheet.Guess(size.Width, size.Height);
            (Set.TileWidth, Set.TileHeight) = (guess.CellWidth, guess.CellHeight);
        }

        FitColumns();
    }

    /// <summary>As many columns as the picture has room for.</summary>
    private void FitColumns()
    {
        if (_sheet.SheetSize is { Width: > 0 } size)
        {
            Set.Columns = (size.Width - Set.Margin + Set.Spacing) / (Set.TileWidth + Set.Spacing);
        }
    }

    private void Edit(Action change)
    {
        if (_document is not null)
        {
            change();
            _edited();
        }
    }

    /// <summary>The next click on the sheet is for this; null: it chooses tiles again.</summary>
    private void Ask(string? what, Action<int, int>? then = null, bool once = true)
    {
        _asks = what ?? "";
        _next = then is null ? null : (from, to) =>
        {
            Edit(() => then(from, to));
            if (once)
            {
                Ask(null);
            }
        };
        _built = null;
    }

    private void Build()
    {
        _page.Children.Clear();
        _pageRows.Clear();
        if (_next is not null)
        {
            _page.Children.Add(new Border
            {
                Background = ShellTheme.AccentSoft, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(3),
                Child = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = _asks, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, Button("Done", () => Ask(null)) } },
            });
        }

        switch (Page)
        {
            case TileSetPage.Shapes: BuildShapes(); break;
            case TileSetPage.Tags: BuildTags(); break;
            case TileSetPage.AutoTiles: BuildAuto(); break;
            default: BuildAnimations(); break;
        }
    }

    private void BuildShapes()
    {
        if (!Chosen("What is solid of the tiles for a Tilemap Collider 2D. Blue is solid."))
        {
            return;
        }

        var buttons = new WrapPanel();
        foreach (var (shape, tip) in Shapes)
        {
            var button = new ToggleButton
            {
                Content = new TileShapeView { Width = 30, Height = 30, Points = shape == TileShape.Polygon ? [new(0.1f, 0f), new(0.9f, 0f), new(1f, 0.5f), new(0.5f, 1f), new(0f, 0.6f)] : new TileInfo { Shape = shape }.Outline() },
                IsChecked = _chosen.All(t => Set.Info(t).Shape == shape), Padding = new Thickness(2), Margin = new Thickness(1), MinWidth = 0, MinHeight = 0,
            };
            ToolTip.SetTip(button, tip);
            button.Click += (_, _) =>
            {
                Edit(() => _document!.SetShape(_chosen, shape, shape == TileShape.Polygon && Set.Info(_chosen.Min).Outline().Count == 0 ? new TileInfo().Outline() : null));
                _built = null;
            };
            buttons.Children.Add(button);
        }

        _page.Children.AddRange([buttons, _shape, Note("Drag a corner; a double click on a side adds one, a right click takes one out. All chosen tiles get the same shape.")]);
    }

    private bool Corner(int corner, Mathematics.Vector2? to, bool insert = false)
    {
        if (_document is not { } document || _chosen.Count == 0 || !document.SetCorner(_chosen.Min, corner, to, insert))
        {
            return false;
        }

        document.SetShape(_chosen.Skip(1), TileShape.Polygon, document.Set.Info(_chosen.Min).Points);
        (_shape.Points, _shape.Tile) = (document.Set.Info(_chosen.Min).Outline(), _shape.Tile);
        _shape.InvalidateVisual();
        _sheet.InvalidateVisual();
        return true;
    }

    private void BuildTags()
    {
        if (!Chosen("Words the game can ask for: what is under a point, or what somebody touches."))
        {
            return;
        }

        foreach (var tag in _document!.Tags)
        {
            var having = _chosen.Count(t => Set.HasTag(t, tag));
            var box = new CheckBox { Content = tag, FontSize = 12, MinHeight = 0, IsThreeState = false, IsChecked = having == 0 ? false : having == _chosen.Count ? true : null };
            box.Click += (_, _) =>
            {
                Marked = tag;
                Edit(() => _document.SetTag(_chosen, tag, having < _chosen.Count));
                _built = null;
            };
            _page.Children.Add(box);
        }

        var name = new TextBox { PlaceholderText = "New tag, e.g. ice", FontSize = 12, Width = 170 };
        void Add()
        {
            if (!string.IsNullOrWhiteSpace(name.Text))
            {
                Marked = name.Text.Trim();
                Edit(() => _document.SetTag(_chosen, Marked, on: true));
                _built = null;
            }
        }

        name.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Add();
                e.Handled = true;
            }
        };
        _page.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 6), Children = { name, Button("Add", Add) } });
    }

    private void BuildAuto()
    {
        _page.Children.Add(Note("Tiles painted as one, whose edges and corners fit themselves."));
        Choices(Set.AutoTiles.Select(a => a.Name), _auto, i => _auto = i);
        _page.Children.Add(Button("+ Auto tiles", () => Ask("Click the top left tile of a block of 3 x 3 on the sheet.", (first, _) =>
        {
            Set.AutoTiles.Add(new AutoTile { Name = $"Ground {Set.AutoTiles.Count + 1}", First = first });
            _auto = Set.AutoTiles.Count - 1;
        })));
        if (Auto is not { } auto)
        {
            return;
        }

        // Undo makes new objects: the rows ask for the one there is.
        Put(PropertyEditors.Text("Name", () => Auto?.Name ?? "", v => Edit(() => Auto!.Name = v)));
        _page.Children.Add(Note("Thin pieces: the block is 4 x 4, its last column and row are for ground one tile wide."));
        Put(PropertyEditors.Switch("Thin pieces", () => Auto?.Size == 4, v => Edit(() => Auto!.Size = v ? 4 : 3)));
        Put(PropertyEditors.Number("Sprinkle", () => Auto?.Sprinkle ?? 0, v => Edit(() => Auto!.Sprinkle = (float)Math.Clamp(v, 0, 1)), 0.01));
        _page.Children.AddRange([
            Button("Set the block...", () => Ask("Click the top left tile of the block (green).", (first, _) => Auto!.First = first)),
            Button(auto.InsideCorners < 0 ? "Set the inside corners..." : "Take the inside corners out", () =>
            {
                if (Auto!.InsideCorners < 0)
                {
                    Ask("Click the top left one of the 2 x 2 tiles whose corners go inwards (pink).", (first, _) => Auto!.InsideCorners = first);
                }
                else
                {
                    Edit(() => Auto!.InsideCorners = -1);
                }
            }),
            Button("Choose more middles...", () => Ask("Click tiles to sprinkle into the middle, a flower or a stone; click one again to take it out.", (from, to) =>
            {
                foreach (var tile in _sheet.Between(from, to))
                {
                    if (!Auto!.Middles.Remove(tile))
                    {
                        Auto.Middles.Add(tile);
                    }
                }
            }, once: false)),
            Button("Delete these auto tiles", () => Edit(() =>
            {
                Set.AutoTiles.Remove(Auto!);
                _auto = 0;
            })),
        ]);
    }

    private void BuildAnimations()
    {
        _page.Children.Add(Note("Tiles that move: water, torches. The tile that is painted has a green frame."));
        Choices(Set.Animations.Select(a => $"Tile {a.Tile}"), _animation, i => _animation = i);
        _page.Children.Add(Button("+ Animation", () => Ask("Click the tile that is painted, or drag over all its frames.", (from, to) =>
        {
            Set.Animations.RemoveAll(a => a.Tile == from);
            Set.Animations.Add(new TileAnimation { Tile = from, Frames = [.. _sheet.Between(from, to)] });
            _animation = Set.Animations.Count - 1;
        })));
        if (Animation is not { } animation)
        {
            return;
        }

        Put(PropertyEditors.Number("Frames / s", () => Animation?.FramesPerSecond ?? 0, v => Edit(() => Animation!.FramesPerSecond = (float)v), 0.1));
        _page.Children.AddRange([
            _playing,
            Note($"Frames: {string.Join(", ", animation.Frames)}"),
            Button("Add frames...", () => Ask("Click the next frames one after the other, or drag over them.", (from, to) => Animation!.Frames.AddRange(_sheet.Between(from, to)), once: false)),
            Button("Take the last frame out", () => Edit(() =>
            {
                if (Animation!.Frames.Count > 0)
                {
                    Animation.Frames.RemoveAt(Animation.Frames.Count - 1);
                }
            })),
            Button("Delete this animation", () => Edit(() =>
            {
                Set.Animations.Remove(Animation!);
                _animation = 0;
            })),
        ]);
    }

    private void Choices(IEnumerable<string> names, int chosen, Action<int> choose)
    {
        var row = new WrapPanel();
        foreach (var (name, index) in names.Select((n, i) => (n, i)))
        {
            var button = new ToggleButton { Content = name, IsChecked = index == chosen, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2, 4, 2) };
            button.Click += (_, _) =>
            {
                Ask(null);
                choose(index);
                _built = null;
                _sheet.InvalidateVisual();
            };
            row.Children.Add(button);
        }

        _page.Children.Add(row);
    }

    /// <summary>Says how many tiles are chosen; false when there is none.</summary>
    private bool Chosen(string about)
    {
        _page.Children.Add(Note(about));
        _page.Children.Add(Heading(_chosen.Count == 0 ? "Choose tiles on the sheet" : _chosen.Count == 1 ? $"Tile {_chosen.Min}" : $"{_chosen.Count} tiles", 0));
        if (_chosen.Count == 0)
        {
            _page.Children.Add(Note("Click one or drag over some; Ctrl + click adds, Ctrl+A takes them all."));
        }

        return _chosen.Count > 0;
    }

    private void Put(PropertyRow row)
    {
        _pageRows.Add(row);
        _page.Children.Add(row);
    }

    private static TextBlock Heading(string text, double left) => new() { Text = text, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(left, 6, 0, 4) };

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => click();
        return button;
    }
}

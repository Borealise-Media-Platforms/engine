// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Sheets;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A tilemap's palette: paint in the Scene view (B), the tools, and the sheet, where a click takes a tile and a drag several of them
/// to paint with. The tile set of the map is made and opened from here.
/// </summary>
internal sealed class TilePaletteTool : ComponentTool
{
    private static double _height = 320; // the same for every map, as long as the editor runs
    private readonly EditorApp _editor;
    private readonly Tilemap _tilemap;
    private readonly CheckBox _paint = new() { Content = "Paint in Scene view (B)", FontSize = 12, MinHeight = 0 };
    private readonly ToggleButton _eraser = ShellTheme.IconButton(new ToggleButton(), Icons.Eraser, "Eraser (Ctrl + drag with any tool)", 26);
    private readonly List<(ToggleButton Button, TileTool Tool)> _tools = [];
    private readonly TextBlock _count = Note("");
    private readonly TextBlock _problem = Note("");
    private readonly WrapPanel _autos = new();
    private readonly Button _tileSet;
    private readonly SheetView _sheet;
    private readonly ScrollViewer _room;
    private string _shownAutos = "";

    public TilePaletteTool(EditorApp editor, Tilemap tilemap)
    {
        (_editor, _tilemap) = (editor, tilemap);
        _paint.Click += (_, _) => Paint(() => Brush.Active = _paint.IsChecked == true);
        _eraser.Click += (_, _) => Paint(() => (Brush.Stamp, Brush.Auto, Brush.Active) = (null, null, true));
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (tool, icon, tip) in new[]
        {
            (TileTool.Brush, Icons.Brush, "Brush"), (TileTool.Line, Icons.Slash, "Line: drag from one end to the other"),
            (TileTool.Rectangle, Icons.Square, "Rectangle (Shift + drag with the other tools)"), (TileTool.Fill, Icons.PaintBucket, "Fill: the tiles that touch and look alike, or a place closed off by tiles"),
            (TileTool.Select, Icons.SquareDashed, "Select a piece of the map: drag it to move it, Ctrl+C, Ctrl+X and Ctrl+V, Delete, arrows"),
        })
        {
            var button = ShellTheme.IconButton(new ToggleButton(), icon, tip, 26);
            button.Click += (_, _) => Paint(() => (Brush.Tool, Brush.Active) = (tool, true));
            _tools.Add((button, tool));
            tools.Children.Add(button);
        }

        tools.Children.AddRange([
            _eraser, ShellTheme.Separator(),
            Turn(Icons.FlipHorizontal, "Flip left to right (X)", TileTurn.FlipX), Turn(Icons.FlipVertical, "Flip upside down (Y)", TileTurn.FlipY),
            Turn(Icons.RotateCcw, "Turn left (Shift+Z)", TileTurn.CounterClockwise), Turn(Icons.RotateCw, "Turn right (Z)", TileTurn.Clockwise),
        ]);

        _sheet = new SheetView(editor) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _sheet.Picked += (from, to, _) => Paint(() =>
        {
            (Brush.Stamp, Brush.Auto, Brush.Active) = (TileStamp.FromSheet(from, to, _tilemap.Tiles.Columns), null, true);
            Brush.Tool = Brush.Tool == TileTool.Select ? TileTool.Brush : Brush.Tool;
        });
        _room = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _sheet, MaxHeight = _height, Background = ShellTheme.ChromeDark };
        var grip = new Border { Height = 6, Background = ShellTheme.Line, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeNorthSouth) };
        double? pulled = null;
        grip.PointerPressed += (_, e) =>
        {
            pulled = e.GetPosition(this).Y - _room.Bounds.Height;
            e.Pointer.Capture(grip);
        };
        grip.PointerMoved += (_, e) => _room.MaxHeight = _height = pulled is { } at ? Math.Clamp(e.GetPosition(this).Y - at, 80, 1600) : _height;
        grip.PointerReleased += (_, _) => pulled = null;

        var zoom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        zoom.Children.AddRange([
            ShellTheme.IconButton(Icons.ZoomOut, "Smaller (Ctrl + wheel)", _sheet.ZoomOut, 24), ShellTheme.IconButton(Icons.ZoomIn, "Larger (Ctrl + wheel)", _sheet.ZoomIn, 24),
            ShellTheme.IconButton(Icons.Scan, "Fit the width", _sheet.ZoomToFit, 24),
        ]);
        _tileSet = Button("", OpenTileSet);
        var bar = new DockPanel { Margin = new Thickness(0, 2) };
        DockPanel.SetDock(_tileSet, Dock.Left);
        bar.Children.AddRange([_tileSet, zoom]);
        Children.AddRange([Heading("Tile palette"), _paint, tools, _count, _autos, bar, _problem, _room, grip]);
    }

    /// <summary>A choice in the palette; the keys are for the scene from then on (X, Y, Z, B).</summary>
    private void Paint(Action choose)
    {
        choose();
        _editor.ShellFocusScene?.Invoke();
    }

    private TilePainter Brush => _editor.ShellContext.Tiles;

    public override void Refresh()
    {
        var brush = Brush;
        var tiles = _tilemap.Tiles;
        _paint.IsChecked = brush.Active;
        _eraser.Show(brush.Active && brush.Stamp is null && brush.Auto is null);
        RefreshAutos(brush, tiles);
        _count.Text = $"{_tilemap.Count} tiles. Left drag paints, with Ctrl it erases. I takes the tile under the mouse, Alt + drag takes several.";
        foreach (var (button, tool) in _tools)
        {
            button.Show(brush.Active && brush.Tool == tool);
        }

        _sheet.Fit(_room.Viewport.Width - 2);
        _sheet.Chosen = brush.Auto is null && brush.Stamp is { } stamp ? [.. stamp.Cells.Select(c => c.Tile).Distinct()] : [];
        _sheet.Show(SheetGrid.Of(tiles));
        (_problem.Text, _problem.IsVisible, _room.IsVisible) = (_sheet.Problem, _sheet.Problem is not null, _sheet.Problem is null);
        var named = !_tilemap.TileSet.IsNone;
        var name = named && _editor.ShellContext.Session.Assets.TryGetPath(_tilemap.TileSet.Guid, out var path) ? Path.GetFileNameWithoutExtension(path) : "tile set";
        _tileSet.Content = named ? $"Edit {name}" : "Make a tile set";
        ToolTip.SetTip(_tileSet, named ? "Opens the Tile Set editor: shapes, tags, auto tiles, animations" : "Puts the sheet, its grid, auto tiles and animations of this map in a file other maps can use, with shapes and tags for its tiles");
    }

    private Button Turn(string icon, string tip, TileTurn turn) => ShellTheme.IconButton(icon, tip, () => _editor.Shell(() =>
    {
        if (Brush.Turn(_tilemap, turn) > 0)
        {
            _editor.ShellContext.Changed("Turn Tiles");
        }
    }), 26);

    private void OpenTileSet() => _editor.Shell(() =>
    {
        var context = _editor.ShellContext;
        if (_tilemap.TileSet.IsNone)
        {
            new Panels.ProjectActions(context).MakeTileSet(_tilemap);
        }
        else if (context.Session.Assets.TryGetPath(_tilemap.TileSet.Guid, out _))
        {
            context.OpenTileSetRequest = context.Session.Assets.FullPath(_tilemap.TileSet.Guid);
        }
    });

    /// <summary>A button for each of the auto tiles: they are painted as one and fit their edges.</summary>
    private void RefreshAutos(TilePainter brush, TileSet tiles)
    {
        var names = string.Join('\n', tiles.AutoTiles.Select(a => a.Name));
        if (names != _shownAutos)
        {
            _shownAutos = names;
            _autos.Children.Clear();
            for (var i = 0; i < tiles.AutoTiles.Count; i++)
            {
                var index = i;
                var button = new ToggleButton { Content = tiles.AutoTiles[i].Name, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2, 4, 2) };
                ToolTip.SetTip(button, "Auto tiles: edges and corners fit themselves");
                button.Click += (_, _) => Paint(() =>
                {
                    (brush.Auto, brush.Active) = (index, true);
                    brush.Tool = brush.Tool == TileTool.Select ? TileTool.Brush : brush.Tool;
                });
                _autos.Children.Add(button);
            }
        }

        for (var i = 0; i < _autos.Children.Count; i++)
        {
            ((ToggleButton)_autos.Children[i]).IsChecked = brush.Auto == i;
        }
    }
}

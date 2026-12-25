// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.World2D;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A tilemap's palette: paint in the Scene view (B), the eraser, and the sheet's tiles as buttons cut from the texture
/// file; the Scene view paints with the chosen tile.
/// </summary>
internal sealed class TilePaletteTool : ComponentTool
{
    private const int MaxTiles = 1024;
    private readonly EditorApp _editor;
    private readonly Tilemap _tilemap;
    private readonly CheckBox _paint = new() { Content = "Paint in Scene view (B)", FontSize = 12, MinHeight = 0 };
    private readonly ToggleButton _eraser = new() { Content = "Eraser", FontSize = 12, Padding = new Thickness(8, 2) };
    private readonly List<(ToggleButton Button, TileTool Tool)> _tools = [];
    private readonly TextBlock _count = Note("");
    private readonly WrapPanel _autos = new();
    private readonly WrapPanel _tiles = new();
    private string _shownAutos = "";
    private readonly List<ToggleButton> _buttons = [];
    private (AssetRef Texture, int Width, int Height, int Columns, DateTime Written) _shown;

    public TilePaletteTool(EditorApp editor, Tilemap tilemap)
    {
        (_editor, _tilemap) = (editor, tilemap);
        _paint.Click += (_, _) => editor.ShellContext.Tiles.Active = _paint.IsChecked == true;
        _eraser.Click += (_, _) => (editor.ShellContext.Tiles.Tile, editor.ShellContext.Tiles.Auto) = (-1, null);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.AddRange([_paint, _eraser]);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var (tool, tip) in new[] { (TileTool.Brush, "Paint cell by cell"), (TileTool.Rectangle, "Drag a rectangle (Shift + drag with the other tools)"), (TileTool.Fill, "Replace the tiles that touch and look alike, or fill a place closed off by tiles") })
        {
            var button = new ToggleButton { Content = tool.ToString(), FontSize = 12, Padding = new Thickness(8, 2) };
            ToolTip.SetTip(button, tip);
            button.Click += (_, _) => (editor.ShellContext.Tiles.Tool, editor.ShellContext.Tiles.Active) = (tool, true);
            _tools.Add((button, tool));
            tools.Children.Add(button);
        }

        Children.AddRange([Heading("Tile palette"), row, tools, _count, _autos, _tiles]);
    }

    public override void Refresh()
    {
        var brush = _editor.ShellContext.Tiles;
        _paint.IsChecked = brush.Active;
        _eraser.IsChecked = brush.Tile < 0 && brush.Auto is null;
        RefreshAutos(brush);
        _count.Text = $"{_tilemap.Count} tiles. Left drag paints, with Ctrl it erases, with Shift it draws a rectangle. I takes the tile under the mouse.";
        foreach (var (button, tool) in _tools)
        {
            button.IsChecked = brush.Active && brush.Tool == tool;
        }

        var file = SheetFile();
        var shown = (_tilemap.Texture, _tilemap.TileWidth, _tilemap.TileHeight, _tilemap.Columns, file is null ? default : File.GetLastWriteTimeUtc(file));
        if (shown != _shown)
        {
            _shown = shown;
            Build(file);
        }

        for (var i = 0; i < _buttons.Count; i++)
        {
            _buttons[i].IsChecked = brush.Tile == i && brush.Auto is null;
        }
    }

    /// <summary>A button for each of the tilemap's auto tiles: they are painted as one and fit their edges.</summary>
    private void RefreshAutos(TilePainter brush)
    {
        var names = string.Join('\n', _tilemap.AutoTiles.Select(a => a.Name));
        if (names != _shownAutos)
        {
            _shownAutos = names;
            _autos.Children.Clear();
            for (var i = 0; i < _tilemap.AutoTiles.Count; i++)
            {
                var index = i;
                var button = new ToggleButton { Content = _tilemap.AutoTiles[i].Name, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2, 4, 2) };
                ToolTip.SetTip(button, "Auto tiles: edges and corners fit themselves");
                button.Click += (_, _) => (brush.Auto, brush.Active) = (index, true);
                _autos.Children.Add(button);
            }
        }

        for (var i = 0; i < _autos.Children.Count; i++)
        {
            ((ToggleButton)_autos.Children[i]).IsChecked = brush.Auto == i;
        }
    }

    private string? SheetFile()
    {
        var assets = _editor.ShellContext.Session.Assets;
        return !_tilemap.Texture.IsNone && assets.TryGetPath(_tilemap.Texture.Guid, out var path) ? Path.Combine(assets.AssetsDirectory, path) : null;
    }

    private void Build(string? file)
    {
        _tiles.Children.Clear();
        _buttons.Clear();
        if (file is null)
        {
            _tiles.Children.Add(Note("Assign a sheet texture to show the palette."));
            return;
        }

        Bitmap sheet;
        try
        {
            using var stream = File.OpenRead(file);
            sheet = new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _tiles.Children.Add(Note($"The sheet cannot be shown here: {ex.Message}"));
            return;
        }

        var size = sheet.PixelSize;
        var count = Math.Min(_tilemap.RowsIn(size.Height) * _tilemap.Columns, MaxTiles);
        for (var tile = 0; tile < count; tile++)
        {
            var rect = _tilemap.SourceRect(tile);
            if (rect.X + rect.Width > size.Width || rect.Y + rect.Height > size.Height)
            {
                break;
            }

            var index = tile;
            var image = new Image { Source = new CroppedBitmap(sheet, new PixelRect((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height)), Width = 32, Height = 32 };
            Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None); // pixel art stays crisp
            var button = new ToggleButton { Content = image, Padding = new Thickness(2), Margin = new Thickness(1), MinWidth = 0, MinHeight = 0 };
            ToolTip.SetTip(button, $"Tile {tile}");
            button.Click += (_, _) =>
            {
                var brush = _editor.ShellContext.Tiles;
                (brush.Tile, brush.Auto, brush.Active) = (index, null, true);
            };
            _buttons.Add(button);
            _tiles.Children.Add(button);
        }
    }
}

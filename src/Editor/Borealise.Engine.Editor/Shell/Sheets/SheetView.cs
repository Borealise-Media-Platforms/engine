// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Sheets;

/// <summary>
/// A texture cut into cells, as it lies in its picture, with a grid over it, at any zoom. A click takes a cell, a drag a rectangle of
/// them; what is drawn over them is up to <see cref="Overlay"/>. For the tile palette, the Tile Set and the Sprite Animation editor.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Avalonia controls are not disposed; the bitmap is released when the control leaves the tree.")]
internal sealed class SheetView : Control
{
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IPen MousePen = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly IPen ChosenPen = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x30)), 2);
    private static readonly IBrush Behind = new SolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x32));
    private readonly EditorApp _editor;
    private (Guid Texture, DateTime Written) _shown;
    private Bitmap? _sheet;
    private SheetGrid? _grid;
    private int? _from;
    private int? _under;
    private double _zoom;
    private double _room;

    public SheetView(EditorApp editor)
    {
        _editor = editor;
        (Focusable, ClipToBounds) = (true, true);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None); // pixel art stays crisp
    }

    /// <summary>What a cell is called.</summary>
    public string Word { get; init; } = "Tile";

    /// <summary>Cells in a frame.</summary>
    public IReadOnlyCollection<int> Chosen { get; set; } = [];

    /// <summary>A click or a drag that ended: from which tile, to which, and whether Ctrl or Shift was down.</summary>
    public event Action<int, int, bool>? Picked;

    /// <summary>Draws over the tiles.</summary>
    public Action<DrawingContext>? Overlay { get; set; }

    /// <summary>Why there is no sheet; null when it is shown.</summary>
    public string? Problem { get; private set; }

    /// <summary>The sheet itself, as long as this control shows it.</summary>
    public Bitmap? Picture => _sheet;

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _sheet?.Dispose();
        (_sheet, _shown) = (null, default); // read again when it is back, in another window perhaps
    }

    /// <summary>The sheet's size in its own pixels.</summary>
    public PixelSize SheetSize => _sheet?.PixelSize ?? default;

    public int Count => _grid is { } grid && _sheet is not null ? grid.Columns * grid.RowsIn(_sheet.PixelSize.Height) : 0;

    /// <summary>Pixels of the screen for one of the sheet; until one is chosen it fits the room it has.</summary>
    public double Zoom
    {
        get => _zoom > 0 ? _zoom : Fitting;
        set
        {
            _zoom = Math.Clamp(value, 0.1, 24);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    private double Fitting => _sheet is null || _room <= 0 ? 1 : Math.Clamp(_room / _sheet.PixelSize.Width, 0.1, 4);

    public void ZoomIn() => Zoom *= 1.3;

    public void ZoomOut() => Zoom /= 1.3;

    /// <summary>As wide as the room it is in.</summary>
    public void Fit(double room)
    {
        if (Math.Abs(room - _room) > 1)
        {
            _room = room;
            InvalidateMeasure();
        }
    }

    public void ZoomToFit()
    {
        _zoom = 0;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// <summary>Follows the cut; its picture is read again when the file changed.</summary>
    public void Show(SheetGrid grid)
    {
        _grid = grid;
        var assets = _editor.ShellContext.Session.Assets;
        var file = grid.Texture != Guid.Empty && assets.TryGetPath(grid.Texture, out var path) ? Path.Combine(assets.AssetsDirectory, path) : null;
        var now = (grid.Texture, file is null ? default : File.GetLastWriteTimeUtc(file));
        if (now != _shown || (_sheet is null && Problem is null))
        {
            _shown = now;
            Load(file);
            InvalidateMeasure();
        }

        InvalidateVisual();
    }

    private void Load(string? file)
    {
        _sheet?.Dispose();
        (_sheet, Problem) = (null, file is null ? "There is no sheet yet: give it a texture." : null);
        if (file is null)
        {
            return;
        }

        try
        {
            using var stream = File.OpenRead(file);
            _sheet = new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Problem = $"The sheet cannot be shown here: {ex.Message}";
        }
    }

    /// <summary>Where a tile is in this control.</summary>
    public Rect Place(int tile)
    {
        var source = _grid?.Cell(tile) ?? default;
        return new Rect(source.X * Zoom, source.Y * Zoom, source.Width * Zoom, source.Height * Zoom);
    }

    /// <summary>The tiles of a rectangle of the sheet, from one corner to the other.</summary>
    public IEnumerable<int> Between(int from, int to)
    {
        var columns = _grid?.Columns ?? 1;
        return TileArea.Between((from % columns, from / columns), (to % columns, to / columns)).Cells().Select(c => (c.Y * columns) + c.X);
    }

    protected override Size MeasureOverride(Size availableSize) => _sheet is null ? default : new Size(_sheet.PixelSize.Width * Zoom, _sheet.PixelSize.Height * Zoom);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_sheet is null || _grid is not { } grid)
        {
            return;
        }

        var all = new Rect(0, 0, _sheet.PixelSize.Width * Zoom, _sheet.PixelSize.Height * Zoom);
        context.FillRectangle(Behind, all);
        context.DrawImage(_sheet, new Rect(_sheet.Size), all);
        if (grid.CellWidth * Zoom >= 6)
        {
            for (var tile = 0; tile < Count; tile++)
            {
                context.DrawRectangle(GridPen, Place(tile));
            }
        }

        Overlay?.Invoke(context);
        foreach (var tile in Chosen)
        {
            context.DrawRectangle(ChosenPen, Place(tile).Deflate(1));
        }

        if (_from is { } from && _under is { } to)
        {
            context.DrawRectangle(ChosenPen, Place(from).Union(Place(to)));
        }
        else if (_under is { } under)
        {
            context.DrawRectangle(MousePen, Place(under));
        }
    }

    private int? TileAt(Point at)
    {
        if (_grid is not { } grid || _sheet is null || at.X < 0 || at.Y < 0)
        {
            return null;
        }

        var (column, row) = ((int)(((at.X / Zoom) - grid.Margin) / (grid.CellWidth + grid.Spacing)), (int)(((at.Y / Zoom) - grid.Margin) / (grid.CellHeight + grid.Spacing)));
        return column >= 0 && column < grid.Columns && row >= 0 && row < grid.RowsIn(_sheet.PixelSize.Height) ? (row * grid.Columns) + column : null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus(); // the keys are for what is on the sheet now, not for a field typed in before
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && TileAt(e.GetPosition(this)) is { } tile)
        {
            (_from, _under) = (tile, tile);
            e.Pointer.Capture(this);
            e.Handled = true;
            InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        var under = TileAt(e.GetPosition(this)) ?? (_from is null ? null : _under);
        if (under != _under)
        {
            _under = under;
            ToolTip.SetTip(this, under is { } tile ? $"{Word} {tile}" : null);
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_from is null)
        {
            _under = null;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerReleased(e);
        if (_from is { } from)
        {
            _from = null;
            Picked?.Invoke(from, _under ?? from, (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0);
            InvalidateVisual();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            Zoom *= Math.Pow(1.2, e.Delta.Y);
            e.Handled = true;
        }

        base.OnPointerWheelChanged(e);
    }
}

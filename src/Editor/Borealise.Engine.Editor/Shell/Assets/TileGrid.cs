// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// Files as tiles with their pictures, or as a list when the tiles are small (<see cref="TileLayout"/>). It stands in a
/// <see cref="ScrollViewer"/> and draws only what shows there; pictures are asked for as they come into view. Picking works as in a file
/// manager: Ctrl and Shift, the arrows, Ctrl+A. A press on something picked waits for the release, since it may start a drag.
/// </summary>
internal sealed class TileGrid : Control
{
    private const double Threshold = 5;
    private static readonly IBrush Hovered = new SolidColorBrush(Color.FromRgb(0x25, 0x27, 0x2C));
    private static readonly Pen Marked = new(ShellTheme.Accent, 2);
    private static readonly Typeface Letters = new(FontFamily.Default);
    private static readonly Typeface Icon = new(ShellTheme.IconFont);
    private readonly Thumbnails _thumbnails;
    private readonly ScrollViewer _scroll;
    private readonly DispatcherTimer _pingOver = new() { Interval = TimeSpan.FromSeconds(1.6) };
    private IReadOnlyList<ProjectEntry> _entries = [];
    private IReadOnlyList<string> _keys = [];
    private double _size = 72;
    private int _hover = -1;
    private (string Key, Point At)? _pressed;
    private string? _target;
    private string? _ping;

    public TileGrid(Thumbnails thumbnails)
    {
        _thumbnails = thumbnails;
        (Focusable, FocusAdorner, ClipToBounds) = (true, null, true);
        _scroll = new ScrollViewer { Content = this, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        _scroll.ScrollChanged += (_, _) => InvalidateVisual();
        _pingOver.Tick += (_, _) => Ping(null);
    }

    /// <summary>What to put into a window: the files with their scroll bar.</summary>
    public ScrollViewer View => _scroll;

    public PickedFiles Picked { get; } = new();

    /// <summary>Shows where a file is when files of several folders are together (a search).</summary>
    public bool ShowsFolders { get; set; }

    /// <summary>The user picked something else (told on release, so a drag does not count).</summary>
    public event Action? Chosen;

    /// <summary>A double click or Enter.</summary>
    public event Action<ProjectEntry>? Opened;

    /// <summary>The arrow of a picture with cuts was clicked: show them, or hide them.</summary>
    public event Action<ProjectEntry>? Unfolded;

    public IReadOnlyList<ProjectEntry> Entries
    {
        get => _entries;
        set
        {
            _entries = value;
            _keys = [.. value.Select(e => e.Key)];
            Picked.Keep(new HashSet<string>(_keys, StringComparer.Ordinal));
            _hover = -1;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>The side of a tile.</summary>
    public double Size
    {
        get => _size;
        set
        {
            if (value != _size)
            {
                _size = value;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }
    }

    public IReadOnlyList<ProjectEntry> PickedEntries => [.. _entries.Where(e => Picked.Has(e.Key))];

    /// <summary>The one picked last.</summary>
    public ProjectEntry? Current => _entries.FirstOrDefault(e => e.Key == Picked.Current);

    private TileLayout Layout => new(_entries.Count, Math.Max(1, Bounds.Width), _size);

    public ProjectEntry? EntryAt(Point at) => new Rect(Bounds.Size).Contains(at) && Layout.Hit(at.X, at.Y) is >= 0 and var index ? _entries[index] : null;

    /// <summary>Marks the folder something would be dropped into; null: none.</summary>
    public void Light(string? key)
    {
        if (key != _target)
        {
            _target = key;
            InvalidateVisual();
        }
    }

    /// <summary>Scrolls to a file and marks it for a moment, without picking it; null ends that.</summary>
    public void Ping(string? key)
    {
        _pingOver.Stop();
        _ping = key;
        if (key is not null)
        {
            Reveal(key);
            _pingOver.Start();
        }

        InvalidateVisual();
    }

    public void Reveal(string key)
    {
        if (Index(key) is >= 0 and var index)
        {
            Dispatcher.UIThread.Post(() => // after the layout: the files may have just come
            {
                var layout = Layout;
                if (index < layout.Count)
                {
                    var (x, y) = layout.At(index);
                    this.BringIntoView(new Rect(x, y, layout.CellWidth, layout.CellHeight));
                }
            }, DispatcherPriority.Background);
        }
    }

    public void PickAll()
    {
        Picked.Only(_keys);
        InvalidateVisual();
        Chosen?.Invoke();
    }

    /// <summary>Picks from outside, without telling <see cref="Chosen"/>.</summary>
    public void Show(params IEnumerable<string> keys)
    {
        Picked.Only(keys);
        InvalidateVisual();
    }

    /// <summary>An arrow key, Home, End or a page; false when the key is none of them.</summary>
    public bool Go(Avalonia.Input.Key key, bool range)
    {
        var layout = Layout;
        var page = Math.Max(1, (int)(_scroll.Viewport.Height / layout.CellHeight) - 1);
        var from = Picked.Current is { } current ? Index(current) : -1;
        int to;
        switch (key)
        {
            case Avalonia.Input.Key.Left: to = layout.Step(from, -1, 0); break;
            case Avalonia.Input.Key.Right: to = layout.Step(from, 1, 0); break;
            case Avalonia.Input.Key.Up: to = layout.Step(from, 0, -1); break;
            case Avalonia.Input.Key.Down: to = layout.Step(from, 0, 1); break;
            case Avalonia.Input.Key.PageUp: to = from < 0 ? 0 : Math.Max(from % layout.Columns, from - (page * layout.Columns)); break;
            case Avalonia.Input.Key.PageDown: to = Math.Min(layout.Count - 1, Math.Max(0, from) + (page * layout.Columns)); break;
            case Avalonia.Input.Key.Home: to = 0; break;
            case Avalonia.Input.Key.End: to = layout.Count - 1; break;
            default: return false;
        }

        if (to >= 0 && to < _keys.Count)
        {
            Picked.Pick(_keys, _keys[to], toggle: false, range);
            Reveal(_keys[to]);
            InvalidateVisual();
            Chosen?.Invoke();
        }

        return true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _thumbnails.Ready += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _thumbnails.Ready -= InvalidateVisual;
        _pingOver.Stop();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width;
        return new Size(width, new TileLayout(_entries.Count, Math.Max(1, width), _size).Height);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        var entry = EntryAt(point.Position);
        _pressed = null;
        if (point.Properties.IsRightButtonPressed)
        {
            if (entry is not null && !Picked.Has(entry.Key))
            {
                Picked.Only(entry.Key); // the menu is about what is under the mouse
                InvalidateVisual();
                Chosen?.Invoke();
            }

            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (entry is { Cuts: > 0 } && Unfolded is { } unfold && Arrow(Layout, Layout.Hit(point.Position.X, point.Position.Y)).Contains(point.Position))
        {
            unfold(entry);
            return;
        }

        var (toggle, range) = (e.KeyModifiers.HasFlag(KeyModifiers.Control), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        if (entry is null)
        {
            if (!toggle && !range)
            {
                Picked.Clear();
            }
        }
        else if (e.ClickCount == 2 && !toggle && !range)
        {
            Picked.Only(entry.Key);
            InvalidateVisual();
            Opened?.Invoke(entry);
            return;
        }
        else
        {
            _pressed = (entry.Key, point.Position);
            if (toggle || range || !Picked.Has(entry.Key))
            {
                Picked.Pick(_keys, entry.Key, toggle, range);
            }
        }

        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (_pressed is { } pressed && Math.Abs(at.X - pressed.At.X) + Math.Abs(at.Y - pressed.At.Y) > Threshold)
        {
            _pressed = null; // a drag: what is picked stays, and Properties stay on what they show
        }

        Hover(e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? -1 : Layout.Hit(at.X, at.Y));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hover(-1);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressed is { } pressed && e.InitialPressMouseButton == Avalonia.Input.MouseButton.Left)
        {
            if (e.KeyModifiers == KeyModifiers.None)
            {
                Picked.Only(pressed.Key);
                InvalidateVisual();
            }

            Chosen?.Invoke();
        }

        _pressed = null;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // so the empty place hears the mouse
        var layout = Layout;
        var (from, to) = layout.Shown(_scroll.Offset.Y, _scroll.Viewport.Height);
        for (var i = from; i < to; i++)
        {
            var (x, y) = layout.At(i);
            var cell = new Rect(x, y, layout.CellWidth, layout.CellHeight);
            var entry = _entries[i];
            var back = Picked.Has(entry.Key) || entry.Key == _target ? ShellTheme.AccentSoft : i == _hover ? Hovered : null;
            if (layout.IsList)
            {
                DrawLine(context, entry, cell, back);
            }
            else
            {
                DrawTile(context, entry, cell, back);
            }

            if (entry.Cuts > 0 && Unfolded is not null)
            {
                var arrow = Arrow(layout, i);
                context.DrawRectangle(ShellTheme.ChromeDark, null, arrow, 3, 3);
                var glyph = Text(entry.Unfolded ? Icons.ChevronDown : Icons.ChevronRight, 12, Icon, ShellTheme.Text, double.PositiveInfinity, 1);
                context.DrawText(glyph, new Point(arrow.Center.X - (glyph.Width / 2), arrow.Center.Y - (glyph.Height / 2)));
            }

            if (entry.Key == _ping || entry.Key == _target)
            {
                context.DrawRectangle(null, Marked, cell.Deflate(2), 4, 4);
            }
        }
    }

    private void DrawLine(DrawingContext context, ProjectEntry entry, Rect cell, IBrush? back)
    {
        if (back is not null)
        {
            context.FillRectangle(back, cell);
        }

        Picture(context, entry, new Rect(cell.X + 6, cell.Y + 3, 16, 16));
        var name = Text(entry.Name, 12, Letters, NameBrush(entry), Math.Max(20, cell.Width - 34), 1);
        context.DrawText(name, new Point(cell.X + 28, cell.Y + ((cell.Height - name.Height) / 2)));
        if (ShowsFolders && Folder(entry) is { Length: > 0 } folder && cell.Width - 60 - name.Width is > 40 and var room)
        {
            var where = Text(folder, 11, Letters, back == ShellTheme.AccentSoft ? ShellTheme.MutedOnChosen : ShellTheme.Muted, room, 1);
            context.DrawText(where, new Point(cell.X + 44 + name.Width, cell.Y + ((cell.Height - where.Height) / 2)));
        }
    }

    /// <summary>Where the arrow of a picture with cuts is: at the right of its tile, halfway up the picture; in a list at the end of its line.</summary>
    private Rect Arrow(TileLayout layout, int index)
    {
        var (x, y) = layout.At(index);
        return layout.IsList ? new Rect(x + layout.CellWidth - 22, y + ((layout.CellHeight - 16) / 2), 18, 16) : new Rect(x + layout.CellWidth - 20, y + 6 + ((_size - 22) / 2), 18, 22);
    }

    private void DrawTile(DrawingContext context, ProjectEntry entry, Rect cell, IBrush? back)
    {
        if (back is not null)
        {
            context.DrawRectangle(back, null, cell.Deflate(2), 4, 4);
        }

        if (entry.Part is not null)
        {
            context.FillRectangle(CutBack, new Rect(cell.X, cell.Y + 4, cell.Width, _size + 4)); // one band behind the cuts of a picture
        }

        Picture(context, entry, new Rect(cell.X + ((cell.Width - _size) / 2), cell.Y + 6, _size, _size));
        var name = Text(entry.Name, 11, Letters, NameBrush(entry), cell.Width - 8, 2);
        name.TextAlignment = TextAlignment.Center;
        context.DrawText(name, new Point(cell.X + 4, cell.Y + _size + 9));
    }

    private static IBrush NameBrush(ProjectEntry entry) => entry.Problems is null ? ShellTheme.Text : ShellTheme.Error;

    private static string Folder(ProjectEntry entry) => entry.InScripts ? "Scripts" : (Path.GetDirectoryName(entry.Path) ?? "").Replace('\\', '/');

    private void Picture(DrawingContext context, ProjectEntry entry, Rect place)
    {
        if (entry.Guid is { } guid && _thumbnails.For(guid, entry.Place) is { } picture)
        {
            Draw(context, picture, place);
            return;
        }

        var glyph = Text(entry.Icon, _size < TileLayout.SmallestTile ? 13 : _size * 0.55, Icon, entry.IsFolder ? FolderBrush : ShellTheme.Muted, double.PositiveInfinity, 1);
        context.DrawText(glyph, new Point(place.Center.X - (glyph.Width / 2), place.Center.Y - (glyph.Height / 2)));
    }

    private static readonly IBrush CutBack = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    private static readonly IBrush FolderBrush = new SolidColorBrush(Color.FromRgb(0xB8, 0x9A, 0x5E));

    /// <summary>A picture in the middle of a place, as large as fits; a small one keeps its pixels sharp.</summary>
    internal static void Draw(DrawingContext context, Bitmap picture, Rect place)
    {
        var scale = Math.Min(place.Width / picture.PixelSize.Width, place.Height / picture.PixelSize.Height);
        var size = new Size(picture.PixelSize.Width * scale, picture.PixelSize.Height * scale);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = scale > 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality }))
        {
            context.DrawImage(picture, new Rect(new Point(place.Center.X - (size.Width / 2), place.Center.Y - (size.Height / 2)), size));
        }
    }

    private static FormattedText Text(string text, double size, Typeface face, IBrush brush, double width, int lines)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush);
        if (!double.IsInfinity(width))
        {
            (formatted.MaxTextWidth, formatted.MaxLineCount, formatted.Trimming) = (Math.Max(1, width), lines, TextTrimming.CharacterEllipsis);
        }

        return formatted;
    }

    private void Hover(int index)
    {
        if (index != _hover)
        {
            _hover = index;
            ToolTip.SetTip(this, index >= 0 && index < _entries.Count ? _entries[index].Tip : null);
            InvalidateVisual();
        }
    }

    private int Index(string key)
    {
        for (var i = 0; i < _keys.Count; i++)
        {
            if (_keys[i] == key)
            {
                return i;
            }
        }

        return -1;
    }
}

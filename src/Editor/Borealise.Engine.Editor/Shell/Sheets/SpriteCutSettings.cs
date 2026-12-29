// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Mathematics;
using Rect = Borealise.Engine.Mathematics.Rect;

namespace Borealise.Engine.Editor.Shell.Sheets;

/// <summary>
/// The settings of the Sprite Cutter: cutting the whole picture at once, by a grid or by the shapes in it, and what is said of the chosen cuts.
/// </summary>
internal sealed class SpriteCutSettings : StackPanel
{
    private const string Grid = "Grid", Shapes = "Shapes", Own = "Custom";
    private static readonly (string Name, Vector2 At)[] Pivots =
    [
        ("Center", new(0.5f, 0.5f)), ("Bottom", new(0.5f, 0f)), ("Top", new(0.5f, 1f)), ("Left", new(0f, 0.5f)), ("Right", new(1f, 0.5f)),
        ("Bottom left", new(0f, 0f)), ("Bottom right", new(1f, 0f)), ("Top left", new(0f, 1f)), ("Top right", new(1f, 1f)),
    ];

    private readonly SpriteCutCanvas _canvas;
    private readonly Action<Action<SpriteCutDocument>> _change;
    private readonly List<PropertyRow> _rows = [], _cutRows = [], _gridRows = [], _shapeRows = [];
    private readonly StackPanel _cut = new();
    private readonly TextBlock _chosen = Heading("");
    private readonly Button _go;
    private readonly TextBlock _hint = Note("");
    private SpriteCutDocument? _document;
    private string _way = Grid;
    private SheetGrid _grid = new(default, 16, 16, 1);
    private int _least = 4, _distance = 1;
    private Vector2 _pivot = new(0.5f, 0.5f);
    private bool _planned;

    /// <param name="anew">Puts these cuts in the place of all there are, after asking when some that are used would go.</param>
    public SpriteCutSettings(SpriteCutCanvas canvas, Action<Action<SpriteCutDocument>> change, Action<IReadOnlyList<SpriteCut>> anew)
    {
        (_canvas, _change) = (canvas, change);
        Children.Add(Heading("Cut the whole picture"));
        Put(this, _rows, PropertyEditors.Choice("By", [Grid, Shapes], () => _way, v => Set(() => _way = v)));
        GridRow("Cell width", g => g.CellWidth, (g, v) => g with { CellWidth = Math.Max(1, v) });
        GridRow("Cell height", g => g.CellHeight, (g, v) => g with { CellHeight = Math.Max(1, v) });
        GridRow("Columns", g => Fitted(g).Columns, (g, v) => g with { CellWidth = Share(_document!.Picture.Width, g, v) });
        GridRow("Rows", g => g.RowsIn(_document?.Picture.Height ?? 1), (g, v) => g with { CellHeight = Share(_document!.Picture.Height, g, v) });
        GridRow("Margin", g => g.Margin, (g, v) => g with { Margin = Math.Max(0, v) });
        GridRow("Spacing", g => g.Spacing, (g, v) => g with { Spacing = Math.Max(0, v) });
        Put(this, _shapeRows, PropertyEditors.Number("Smallest shape", () => _least, v => Set(() => _least = (int)Math.Clamp(v, 1, 4096)), 1, integer: true));
        Put(this, _shapeRows, PropertyEditors.Number("Join within", () => _distance, v => Set(() => _distance = (int)Math.Clamp(v, 0, 256)), 1, integer: true));
        Put(this, _rows, PropertyEditors.Choice("Pivot", [.. Pivots.Select(p => p.Name)], () => NameOf(_pivot), v => Set(() => _pivot = At(v))));
        _go = new Button { FontSize = 12, Padding = new Thickness(10, 3), Margin = new Thickness(8, 4, 0, 2) };
        _go.Classes.Add("accent");
        _go.Click += (_, _) =>
        {
            if (_document is { } document)
            {
                var cuts = document.Anew(Places(), _pivot);
                EndPlan();
                anew(cuts);
            }
        };
        Children.AddRange([_go, _hint, _chosen, _cut]);
        Put(_cut, _cutRows, PropertyEditors.Text("Name", () => First?.Name ?? "", v => Change(d => d.Rename(_canvas.Chosen, v.Trim().Length > 0 ? v.Trim() : d.Name)), differs: _ => Differ(c => c.Name)));
        Put(_cut, _cutRows, PropertyEditors.Vector("Place", 4, () => First is { Rect: var r } ? [r.X, r.Y, r.Width, r.Height] : [], (v, part) => Change(d => d.Change(_canvas.Chosen, c =>
        {
            float[] now = [c.Rect.X, c.Rect.Y, c.Rect.Width, c.Rect.Height];
            now[part] = (float)v[part]; // of several cuts only what was typed is made the same
            return c with { Rect = d.Fitted(new Rect(now[0], now[1], Math.Max(1f, now[2]), Math.Max(1f, now[3]))) };
        })), 1, ["X", "Y", "W", "H"], part => Differ(c => part switch { 0 => c.Rect.X, 1 => c.Rect.Y, 2 => c.Rect.Width, _ => c.Rect.Height })));
        Put(_cut, _cutRows, PropertyEditors.Choice("Pivot", [.. Pivots.Select(p => p.Name), Own], () => NameOf(First?.Pivot ?? default), v =>
        {
            if (v != Own)
            {
                Change(d => d.Change(_canvas.Chosen, c => c with { Pivot = At(v) }));
            }
        }, _ => Differ(c => c.Pivot)));
        Put(_cut, _cutRows, PropertyEditors.Vector("", 2, () => First is { Pivot: var p } ? [p.X, p.Y] : [], (v, part) => Change(d => d.Change(_canvas.Chosen, c => c with { Pivot = part == 0 ? c.Pivot with { X = (float)v[0] } : c.Pivot with { Y = (float)v[1] } })), 0.01,
            differs: part => Differ(c => part == 0 ? c.Pivot.X : c.Pivot.Y)));
        Put(_cut, _cutRows, PropertyEditors.Vector("Border", 4, () => First is { Border: var b } ? [b.X, b.Y, b.Z, b.W] : [], (v, part) => Change(d => d.Change(_canvas.Chosen, c =>
        {
            float[] now = [c.Border.X, c.Border.Y, c.Border.Z, c.Border.W];
            now[part] = (float)Math.Round(v[part]);
            return c with { Border = new Vector4(now[0], now[1], now[2], now[3]) };
        })), 1, ["L", "T", "R", "B"], part => Differ(c => part switch { 0 => c.Border.X, 1 => c.Border.Y, 2 => c.Border.Z, _ => c.Border.W })));
        _cut.Children.Add(Note("The border is the frame that keeps its size when the picture is stretched: a panel, a button, a speech bubble."));
    }

    private SpriteCut? First => _document is { } d && _canvas.Chosen.Count > 0 && _canvas.Chosen.Min < d.Cuts.Count ? d.Cuts[_canvas.Chosen.Min] : null;

    /// <summary>Another picture: its cells as they seem to be, or its shapes when it does not look like cells.</summary>
    public void Reset(SpriteCutDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        (_document, _way) = (document, Grid);
        _grid = SheetGrid.Guess(document.Texture, document.Picture.Width, document.Picture.Height);
        if (document.Cuts.Count == 0)
        {
            Plan(); // at once: one sees what the button would do
        }
        else
        {
            EndPlan();
        }
    }

    public void Show()
    {
        var (count, grid) = (_canvas.Chosen.Count, _way == Grid);
        _gridRows.ForEach(r => r.IsVisible = grid);
        _shapeRows.ForEach(r => r.IsVisible = !grid);
        _chosen.Text = count switch { 0 => "Cut: choose one, or draw one on the picture", 1 => "Cut", _ => $"{count} cuts" };
        _cut.IsVisible = First is not null;
        _go.Content = _planned ? $"Cut into {_canvas.Plan.Count}" : "Cut";
        _hint.Text = grid ? "Empty cells are left out. Cuts that stay where they were keep their names and what uses them."
            : "Pieces with no more empty pixels between them than \"Join within\" are one shape.";
        foreach (var row in _rows.Concat(grid ? _gridRows : _shapeRows).Concat(First is null ? [] : _cutRows))
        {
            row.Refresh();
        }
    }

    /// <summary>The cutting that was being set up is done, or left for something else.</summary>
    public void EndPlan()
    {
        (_planned, _canvas.Plan) = (false, []);
        _canvas.InvalidateVisual();
    }

    private void Plan()
    {
        (_planned, _canvas.Plan) = (true, Places());
        _canvas.InvalidateVisual();
        Show();
    }

    private IReadOnlyList<Rect> Places() => _document is not { } document ? [] : _way == Grid ? document.Cells(_grid) : ShapeFinder.Find(document.Picture, _least, _distance);

    private SheetGrid Fitted(SheetGrid grid) => grid.Fitted(_document?.Picture.Width ?? 1);

    /// <summary>How long a cell is when so many of them fill a side.</summary>
    private static int Share(int side, SheetGrid grid, int count) => Math.Max(1, (side - (2 * grid.Margin) - ((Math.Max(1, count) - 1) * grid.Spacing)) / Math.Max(1, count));

    private void GridRow(string label, Func<SheetGrid, int> get, Func<SheetGrid, int, SheetGrid> set) =>
        Put(this, _gridRows, PropertyEditors.Number(label, () => get(_grid), v => Set(() => _grid = set(_grid, (int)Math.Clamp(v, 0, 16384))), 1, integer: true));

    private void Set(Action set)
    {
        if (_document is not null)
        {
            set();
            Plan();
        }
    }

    private void Change(Action<SpriteCutDocument> change) => _change(change);

    private bool Differ<T>(Func<SpriteCut, T> of) => _document is { } d && _canvas.Chosen.Where(i => i < d.Cuts.Count).Select(i => of(d.Cuts[i])).Distinct().Skip(1).Any();

    private static string NameOf(Vector2 pivot) => Pivots.FirstOrDefault(p => p.At == pivot).Name ?? Own;

    private static Vector2 At(string name) => Pivots.First(p => p.Name == name).At;

    private static void Put(StackPanel on, List<PropertyRow> rows, PropertyRow row)
    {
        rows.Add(row);
        on.Children.Add(row);
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(8, 8, 0, 4) };

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(8, 2), HorizontalAlignment = HorizontalAlignment.Left };
}

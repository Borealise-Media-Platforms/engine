// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Editor.Shell.Sheets;
using Borealise.Engine.Serialization;
using EngineVector2 = Borealise.Engine.Mathematics.Vector2;

namespace Borealise.Engine.Editor.Shell.Sprites;

/// <summary>
/// The right side of the Sprite Animation editor: the clip's speed and what it does at its end, what is said of the chosen frames, the
/// sheet and how it is cut, and a clip for each row of the sheet in one go.
/// </summary>
internal sealed class SpriteAnimationSettings : StackPanel
{
    private static readonly string[] Modes = ["Loop", "Once", "Ping-pong", "Ping-pong once"];
    private readonly EditorApp _editor;
    private readonly SheetView _sheet;
    private readonly FrameStrip _strip;
    private readonly Action _edited;
    private readonly List<PropertyRow> _rows = [];
    private readonly TextBlock _chosen = Heading("");
    private readonly StackPanel _frame = new();
    private readonly StackPanel _more = new() { Margin = new Thickness(8, 0) };
    private SpriteAnimationDocument? _document;

    public SpriteAnimationSettings(EditorApp editor, SheetView sheet, FrameStrip strip, Action edited)
    {
        (_editor, _sheet, _strip, _edited) = (editor, sheet, strip, edited);
        Children.Add(Heading("Clip"));
        Put(this, PropertyEditors.Number("Frames / s", () => _document?.FrameRate ?? 0, v => Edit(d => d.FrameRate = (float)Math.Clamp(v, 0.1, 240)), 0.1));
        Put(this, PropertyEditors.Choice("At the end", Modes, () => Modes[(int)(_document?.Mode ?? 0)], v => Edit(d => d.Mode = (AnimationMode)Array.IndexOf(Modes, v))));
        Children.AddRange([_chosen, _frame]);
        Put(_frame, PropertyEditors.Number("Seconds", () => First?.Seconds ?? 0, v => Change(f => f with { Seconds = v > 0 ? (float)Math.Min(v, 3600) : null }), 0.01));
        Put(_frame, PropertyEditors.Text("Event", () => First?.Event ?? "", v => Change(f => f with { Event = v.Trim() })));
        Put(_frame, PropertyEditors.Text("Event value", () => First?.Value ?? "", v => Change(f => f with { Value = v })));
        Put(_frame, PropertyEditors.Vector("Pivot", 2, () => Pivot is var p ? [p.X, p.Y] : [], v => Change(f => f with { Pivot = new EngineVector2((float)v[0], (float)v[1]) }), 0.01));
        var pivots = new WrapPanel { Margin = new Thickness(8, 0) };
        pivots.Children.AddRange([
            Button("Pivot for all frames", () => Edit(d =>
            {
                d.Pivot = Pivot;
                d.Change(Enumerable.Range(0, d.Frames.Count), f => f with { Pivot = null });
            })),
            Button("No pivot of its own", () => Change(f => f with { Pivot = null })),
        ]);
        _frame.Children.AddRange([pivots, Note("0 seconds: as long as the clip's speed says. Drag the cross in the picture to move the pivot. Scripts hear events in OnAnimationEvent.")]);

        Children.Add(Heading("Sheet"));
        Put(this, PropertyEditors.Pick("Texture", () => [.. _editor.ShellContext.Session.Assets.Assets.Where(a => a.Type == AssetTypes.Texture).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)a.Guid))],
            () => _document is { } d && _editor.ShellContext.Session.Assets.TryGetPath(d.Sheet.Texture, out var path) ? Path.GetFileName(path) : "None", SetTexture));
        Cut("Frame width", s => s.CellWidth, (s, v) => s with { CellWidth = Math.Max(1, v) });
        Cut("Frame height", s => s.CellHeight, (s, v) => s with { CellHeight = Math.Max(1, v) });
        Cut("Margin", s => s.Margin, (s, v) => s with { Margin = v });
        Cut("Spacing", s => s.Spacing, (s, v) => s with { Spacing = v });
        Children.AddRange([Heading("More clips of this sheet"), _more]);
        Reset();
    }

    private SpriteFrame? First => _document is { } d && _strip.Chosen.Count > 0 && _strip.Chosen.Min < d.Frames.Count ? d.Frames[_strip.Chosen.Min] : null;

    private EngineVector2 Pivot => First?.Pivot ?? _document?.Pivot ?? new EngineVector2(0.5f, 0.5f);

    /// <summary>Another file.</summary>
    public void Reset()
    {
        _more.Children.Clear();
        _more.Children.AddRange([Note("A sheet often has a movement in each row: idle, run, jump."), Button("Clips of the rows...", ListRows)]);
    }

    public void Show(SpriteAnimationDocument document)
    {
        _document = document;
        _chosen.Text = _strip.Chosen.Count switch { 0 => "Frame: choose one below the sheet", 1 => $"Frame {_strip.Chosen.Min}", var n => $"{n} frames" };
        _frame.IsVisible = _strip.Chosen.Count > 0;
        _rows.ForEach(r => r.Refresh());
    }

    private void Cut(string label, Func<SheetGrid, int> get, Func<SheetGrid, int, SheetGrid> set) => Put(this, PropertyEditors.Number(label, () => _document is { } d ? get(d.Sheet) : 0, v => Edit(d =>
    {
        var before = d.Sheet;
        var cut = set(before, (int)Math.Clamp(v, 0, 65535));
        d.Sheet = _sheet.SheetSize is { Width: > 0 } size ? cut.Fitted(size.Width) : cut;
        Reset();
    }), 1, integer: true));

    private void SetTexture(object? value) => Edit(d =>
    {
        var (first, guid) = (d.Sheet.Texture == Guid.Empty || d.Frames.Count == 0, value is Guid chosen ? chosen : Guid.Empty);
        d.Sheet = d.Sheet with { Texture = guid };
        _sheet.Show(d.Sheet);
        if (_sheet.SheetSize is { Width: > 0 } size)
        {
            d.Sheet = first ? SheetGrid.Guess(guid, size.Width, size.Height) : d.Sheet.Fitted(size.Width);
        }

        Reset();
    });

    /// <summary>The rows of the sheet with a name for each; what has one becomes a clip next to this one.</summary>
    private void ListRows()
    {
        var assets = _editor.ShellContext.Session.Assets;
        if (_document is not { } document || !assets.TryGetPath(document.Sheet.Texture, out var picture))
        {
            return;
        }

        IReadOnlyList<(int Row, IReadOnlyList<int> Cells)> rows;
        try
        {
            rows = document.Sheet.Rows(Graphics.Image.Load(Path.Combine(assets.AssetsDirectory, picture)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _more.Children.Add(Note(ex.Message));
            return;
        }

        _more.Children.Clear();
        _more.Children.Add(Note("Name the movements; a row without a name is left out. They get this clip's speed and what it does at its end."));
        var names = new List<(TextBox Name, IReadOnlyList<int> Cells)>();
        foreach (var (row, cells) in rows)
        {
            var name = new TextBox { Text = $"{Path.GetFileNameWithoutExtension(picture)}-{row + 1}", FontSize = 12, Width = 170 };
            names.Add((name, cells));
            _more.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 1),
                Children = { name, new TextBlock { Text = $"row {row + 1}: {cells.Count.ToString(CultureInfo.InvariantCulture)} frame(s)", FontSize = 11, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center } },
            });
        }

        _more.Children.Add(Button("Make the clips", () =>
        {
            var clips = names.Where(n => !string.IsNullOrWhiteSpace(n.Name.Text)).Select(n => (Name: n.Name.Text!.Trim(), Json: document.Like(n.Cells))).ToList();
            var folder = (Path.GetDirectoryName(Path.GetRelativePath(assets.AssetsDirectory, document.FullPath)) ?? "").Replace('\\', '/');
            _editor.Shell(() =>
            {
                var actions = new Panels.ProjectActions(_editor.ShellContext);
                clips.ForEach(c => actions.CreateAnimation(folder, c.Name, c.Json));
            });
            Reset();
            _more.Children.Add(Note($"Made {clips.Count}: {string.Join(", ", clips.Select(c => c.Name))}"));
        }));
        _more.Children.Add(Button("Cancel", Reset));
    }

    private void Change(Func<SpriteFrame, SpriteFrame> change) => Edit(d => d.Change(_strip.Chosen, change));

    private void Edit(Action<SpriteAnimationDocument> change)
    {
        if (_document is { } document)
        {
            change(document);
            _edited();
        }
    }

    private void Put(StackPanel on, PropertyRow row)
    {
        _rows.Add(row);
        on.Children.Add(row);
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(8, 8, 0, 4) };

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 2) };

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => click();
        return button;
    }
}

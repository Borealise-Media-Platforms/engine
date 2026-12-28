// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using PointerEventArgs = Avalonia.Input.PointerEventArgs;
using TextBlock = Avalonia.Controls.TextBlock;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>The ready things: a click puts one into what is selected, a drag puts it where it is dropped on the preview.</summary>
internal sealed class UIPalette : StackPanel
{
    private const double StartsAfter = 4;

    private static readonly Dictionary<string, string> Pictures = new(StringComparer.Ordinal)
    {
        ["Text"] = Icons.Type, ["Button"] = Icons.MousePointerClick, ["Image"] = Icons.Image, ["Bar"] = Icons.RectangleHorizontal, ["Counter"] = Icons.ListChecks,
        ["Window"] = Icons.AppWindow, ["List"] = Icons.ScrollText, ["Switch"] = Icons.CircleDot, ["Slider"] = Icons.SlidersHorizontal, ["Text field"] = Icons.TextCursorInput,
        ["Main menu"] = Icons.LayoutTemplate, ["Pause"] = Icons.Pause, ["Game over"] = Icons.Flag, ["Counter and bar"] = Icons.PanelTop,
    };

    private readonly UIPreview _preview;
    private readonly Action<UIPiece> _add;
    private readonly Action<UIPiece, Point> _drop;
    private (UIPiece Piece, Point From, bool Started)? _drag;

    /// <param name="preview">Where a drag ends.</param>
    /// <param name="add">Puts a piece into what is selected.</param>
    /// <param name="drop">Puts a piece at a point of the preview control.</param>
    public UIPalette(UIPreview preview, Action<UIPiece> add, Action<UIPiece, Point> drop)
    {
        (_preview, _add, _drop) = (preview, add, drop);
        Margin = new Thickness(4, 2);
        foreach (var (title, screens) in new[] { ("Drag onto the picture", false), ("Ready screens", true) })
        {
            Children.Add(new TextBlock { Text = title, FontSize = 11, Foreground = ShellTheme.Muted, Margin = new Thickness(4, 4, 0, 2) });
            var tiles = new WrapPanel();
            tiles.Children.AddRange(UIPieces.All.Where(p => p.IsScreen == screens).Select(Tile));
            Children.Add(tiles);
        }
    }

    private Border Tile(UIPiece piece)
    {
        var tile = new Border
        {
            Width = 78, Height = 37, Margin = new Thickness(1), CornerRadius = new CornerRadius(4), Background = ShellTheme.Line, Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center, Spacing = 0,
                Children =
                {
                    new TextBlock { Text = Pictures.GetValueOrDefault(piece.Name, Icons.Square), FontFamily = ShellTheme.IconFont, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = piece.Name, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                },
            },
        };
        ToolTip.SetTip(tile, piece.Tip);
        tile.PointerEntered += (_, _) => tile.Background = ShellTheme.AccentSoft;
        tile.PointerExited += (_, _) => tile.Background = ShellTheme.Line;
        tile.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
            {
                _drag = (piece, e.GetPosition(this), false);
                e.Pointer.Capture(tile);
                e.Handled = true;
            }
        };
        tile.PointerMoved += (_, e) => Move(e);
        tile.PointerReleased += (_, e) => Release(e);
        tile.PointerCaptureLost += (_, _) => Stop();
        return tile;
    }

    private void Move(PointerEventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        var by = e.GetPosition(this) - drag.From;
        if (drag.Started || Math.Abs(by.X) + Math.Abs(by.Y) >= StartsAfter)
        {
            _drag = drag with { Started = true };
            _preview.DropAt(e.GetPosition(_preview), drag.Piece.IsScreen, drag.Piece.Name);
        }
    }

    private void Release(PointerReleasedEventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        var at = e.GetPosition(_preview);
        Stop();
        e.Pointer.Capture(null);
        _preview.Focus(); // undo, arrows and Delete go on with what was put there
        if (!drag.Started)
        {
            _add(drag.Piece);
        }
        else if (_preview.Holds(at))
        {
            _drop(drag.Piece, at);
        }
    }

    private void Stop()
    {
        _drag = null;
        _preview.DropAt(null, false, "");
    }
}

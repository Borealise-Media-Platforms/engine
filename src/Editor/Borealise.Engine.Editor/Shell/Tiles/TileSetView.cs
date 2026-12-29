// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Editor.Shell.Sheets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Tiles;

/// <summary>
/// The Tile Set tab: the sheet of a tile set (<c>.brlstiles</c>) with what is solid of its tiles, their tags, the auto tiles and the
/// animations, and beside it the settings of what is chosen (<see cref="TileSetSettings"/>). Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and
/// redo; the maps in the open scene show a change once it is saved.
/// </summary>
internal sealed class TileSetView : ShellPanel
{
    private static readonly IPen BlockPen = new Pen(new SolidColorBrush(Color.FromRgb(0x5C, 0xE0, 0x8A)), 2);
    private static readonly IPen InsidePen = new Pen(new SolidColorBrush(Color.FromRgb(0xE0, 0x7A, 0xE0)), 2);
    private static readonly IBrush Marked = new SolidColorBrush(Color.FromArgb(0x70, 0x5C, 0xE0, 0x8A));
    private static readonly IBrush Shade = new SolidColorBrush(Color.FromArgb(0xC0, 0x13, 0x14, 0x17));
    private readonly EditorApp _editor;
    private readonly EditSteps _steps;
    private readonly SheetView _sheet;
    private readonly TileSetSettings _settings;
    private readonly ScrollViewer _room;
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _message = new() { Foreground = ShellTheme.Muted, Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
    private readonly EmptyState _empty;
    private readonly TextBlock _noSheet = new() { Foreground = ShellTheme.Muted, Margin = new Thickness(12), TextWrapping = TextWrapping.Wrap };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("*,4,340"), IsVisible = false };
    private readonly ToolBar _toolbar = new() { Margin = new Thickness(4, 3), IsVisible = false };
    private TileSetDocument? _document;
    private bool _front;

    public TileSetView(EditorApp editor)
    {
        _editor = editor;
        _steps = new EditSteps(this, () => _document?.Commit());
        _sheet = new SheetView(editor) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Overlay = DrawOver };
        _settings = new TileSetSettings(editor, _sheet, Edited);
        _sheet.Picked += _settings.Pick;
        _toolbar.AddFile(_file, () => Save(), () => Change(d => d.Undo()), () => Change(d => d.Redo()))
            .Add(ShellTheme.IconButton(Icons.ZoomOut, "Smaller (Ctrl + wheel)", _sheet.ZoomOut, 28), rank: 1, line: true)
            .Add(ShellTheme.IconButton(Icons.ZoomIn, "Larger (Ctrl + wheel)", _sheet.ZoomIn, 28), rank: 1)
            .Add(ShellTheme.IconButton(Icons.Scan, "Fit the width", _sheet.ZoomToFit, 28), rank: 1);
        _room = new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = new Panel { Children = { _sheet, _noSheet } }, Background = ShellTheme.ChromeDark };
        var settings = new ScrollViewer { Content = _settings, Padding = new Thickness(0, 0, 10, 0) };
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(settings, 2);
        _body.Children.AddRange([_room, splitter, settings]);
        SetDock(_toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        _message.IsVisible = false;
        _empty = EmptyState.OfFiles(editor, Icons.Grid3x3, "No tile set is open. A tilemap's palette also makes one of the map's own settings.", Borealise.Engine.Serialization.AssetTypes.TileSet, "New tile set", (actions, folder) => actions.CreateTileSet(folder));
        SetDock(_empty, Avalonia.Controls.Dock.Top);
        Children.AddRange([_toolbar, _message, _empty, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        editor.ShellDrafts.Add(() => Drafts);
        editor.ShellDiskChecks.Add(() =>
        {
            var what = OutsideChange.None;
            Change(d => what = d.CheckDisk());
            return (_document?.FullPath ?? "", what);
        });
        editor.ShellMoved.Add((from, to) =>
        {
            if (_document is { } document && EditorFiles.After(document.FullPath, from, to) is { } now)
            {
                document.MovedTo(now);
            }
        });
    }

    public override string Title => "Tile Set";

    public override string Icon => Icons.Grid3x3;

    public override bool HasOwnObjects => true;

    public override bool HasOwnProperties => true;

    public override IReadOnlyList<Draft> Drafts => _document is { IsDirty: true } document ? [new Draft(Path.GetFileName(document.FullPath), Save, document.FullPath, () => document.Committed)] : [];

    private EditorContext Context => _editor.ShellContext;

    public override IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> OpenFiles => _document is { } open ? [new(open.FullPath)] : [];

    public override void Reopen(IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> files) => Context.OpenTileSetRequest = files[^1].File;

    public override void CloseFiles()
    {
        _document = null;
        (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (false, false, false);
    }

    public override bool WantsFront()
    {
        if (Context?.OpenTileSetRequest is { } path)
        {
            Context.OpenTileSetRequest = null;
            _editor.GuardDrafts(path == _document?.FullPath ? [] : Drafts, () => Open(path));
        }

        var front = _front;
        _front = false;
        return front;
    }

    public override void Show()
    {
        _empty.Show(_document is null);
        if (_document is not { } document)
        {
            return;
        }

        ToolBar.ShowFile(_file, document.FullPath, document.IsDirty);
        _sheet.Fit(_room.Viewport.Width - 4);
        _sheet.Show(SheetGrid.Of(document.Set));
        (_noSheet.Text, _noSheet.IsVisible) = (_sheet.Problem, _sheet.Problem is not null);
        _settings.Show(document);
    }

    private void Open(string fullPath)
    {
        _front = true;
        if (_document is { IsDirty: true } open && open.FullPath == fullPath)
        {
            return; // it is open already: back to it, with what was changed
        }

        try
        {
            _document = new TileSetDocument(fullPath);
            _settings.Reset();
            _sheet.ZoomToFit();
            (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (true, true, false);
        }
        catch (Exception ex) when (ex is SerializationException or IOException or UnauthorizedAccessException)
        {
            Fail($"{Path.GetFileName(fullPath)}: {ex.Message}", ex, $"Open tile set {fullPath}");
        }
    }

    private void Edited()
    {
        _steps.Edited();
        _sheet.InvalidateVisual();
    }

    private void Change(Action<TileSetDocument> change)
    {
        if (_document is { } document)
        {
            change(document);
            _sheet.InvalidateVisual();
        }
    }

    private bool Save()
    {
        (TopLevel.GetTopLevel(this) as ICommitsTyped)?.CommitTyped();
        try
        {
            if (_document is { } document)
            {
                _editor.KeepOutsideVersion(document.Disk, document.FullPath);
                document.Save();
                Context.Session.Assets.Refresh(); // the scene shows it now, not in a moment
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail(ex.Message, ex, $"Save tile set {_document?.FullPath}");
            return false;
        }
    }

    private void Fail(string message, Exception ex, string action)
    {
        (_message.Text, _message.Foreground, _message.IsVisible) = (message, ShellTheme.Error, true);
        EditorLog.ActionFailed(Context.Logger, ex, action);
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return;
        }

        Action? action = e.Key switch
        {
            Avalonia.Input.Key.S when !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Save(),
            _ when e.Source is TextBox => null, // the field undoes its own typing
            Avalonia.Input.Key.Z when !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Change(d => d.Undo()),
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y => () => Change(d => d.Redo()),
            Avalonia.Input.Key.A => _settings.PickAll,
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    /// <summary>What the chosen page of the settings is about, over the sheet.</summary>
    private void DrawOver(DrawingContext context)
    {
        if (_document?.Set is not { } set)
        {
            return;
        }

        void Block(int first, int size, IPen pen) => context.DrawRectangle(pen, _sheet.Place(first).Union(_sheet.Place(first + ((size - 1) * (set.Columns + 1)))));
        void Label(int tile, string text)
        {
            var line = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, Brushes.White);
            var at = _sheet.Place(tile);
            context.FillRectangle(Shade, new Rect(at.X, at.Y, line.Width + 4, line.Height));
            context.DrawText(line, new Point(at.X + 2, at.Y));
        }

        switch (_settings.Page)
        {
            case TileSetPage.Shapes:
                for (var tile = 0; tile < _sheet.Count; tile++)
                {
                    foreach (var part in set.Info(tile).Outlines())
                    {
                        TileShapeView.Draw(context, _sheet.Place(tile), part, edges: set.Info(tile).Shape != TileShape.Full);
                    }
                }

                break;
            case TileSetPage.Tags:
                foreach (var info in set.Tiles.Where(t => t.Tags.Length > 0))
                {
                    if (_settings.Marked is { } tag && info.HasTag(tag))
                    {
                        context.FillRectangle(Marked, _sheet.Place(info.Tile));
                    }

                    Label(info.Tile, info.Tags.Length == 1 ? info.Tags[0] : info.Tags.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                break;
            case TileSetPage.AutoTiles when _settings.Auto is { } auto:
                Block(auto.First, auto.Size, BlockPen);
                if (auto.InsideCorners >= 0)
                {
                    Block(auto.InsideCorners, 2, InsidePen);
                }

                auto.Middles.ForEach(m => context.FillRectangle(Marked, _sheet.Place(m)));
                break;
            case TileSetPage.Animations:
                foreach (var animation in set.Animations)
                {
                    context.DrawRectangle(BlockPen, _sheet.Place(animation.Tile).Deflate(1));
                }

                foreach (var (frame, index) in (_settings.Animation?.Frames ?? []).Select((f, i) => (f, i)))
                {
                    Label(frame, $"{index + 1}");
                }

                break;
        }
    }
}

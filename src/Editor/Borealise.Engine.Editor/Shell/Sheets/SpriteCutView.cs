// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Sheets;

/// <summary>
/// The Sprite Cutter tab: one picture cut into many sprites, by a grid, by the shapes in it or by hand (<see cref="SpriteCutCanvas"/>). The cuts are
/// kept in the picture's .meta; sprites, UI and particles take them like whole pictures. Ctrl+S saves, Ctrl+Z and Ctrl+Y undo and redo, Delete
/// takes the chosen cuts out, F goes to them, the arrows move them by a pixel.
/// </summary>
internal sealed class SpriteCutView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly SpriteCutCanvas _canvas;
    private readonly SpriteCutList _list;
    private readonly SpriteCutSettings _settings;
    private readonly EditSteps _steps;
    private readonly ToolBar _toolbar = new() { Margin = new Thickness(4, 3), IsVisible = false };
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(8, 0) };
    private readonly TextBlock _message = new() { Foreground = ShellTheme.Error, Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly DockPanel _resized = new() { Margin = new Thickness(8, 2), IsVisible = false };
    private readonly TextBlock _resizedWords = new() { FontSize = 12, Foreground = ShellTheme.Warning, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("*,4,340"), IsVisible = false };
    private readonly EmptyState _empty;
    private SpriteCutDocument? _document;
    private DateTime _read;
    private bool _front;
    private bool _asking;

    public SpriteCutView(EditorApp editor)
    {
        _editor = editor;
        _steps = new EditSteps(this, () => _document?.Commit());
        _canvas = new SpriteCutCanvas { Change = Change, ChosenChanged = () => ChoseOn(canvas: true) };
        _list = new SpriteCutList(_canvas.Chosen) { Picked = _ => ChoseOn(canvas: false) };
        _settings = new SpriteCutSettings(_canvas, Change, Anew);
        _toolbar.AddFile(_file, () => Save(), () => Change(d => d.Undo()), () => Change(d => d.Redo()))
            .Add(ShellTheme.IconButton(Icons.ZoomOut, "Smaller (wheel)", () => _canvas.Nearer(1 / 1.5f), 28), rank: 1, line: true)
            .Add(ShellTheme.IconButton(Icons.ZoomIn, "Larger (wheel)", () => _canvas.Nearer(1.5f), 28), rank: 1)
            .Add(ShellTheme.IconButton(Icons.Scan, "All of the picture", _canvas.Fit, 28), rank: 1)
            .Add(ShellTheme.IconButton(Icons.Trash2, "Take the chosen cuts out (Delete)", Delete, 28), rank: 2, line: true)
            .Add(_count, rank: 3, least: 50);
        ToolTip.SetTip(_count, "Drag on an empty place to draw a cut. Alt+click a shape to cut it out exactly. Middle button or Space: move the picture.");

        var scale = new Button { Content = "Scale the cuts with it", FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(8, 0, 0, 0) };
        scale.Click += (_, _) => Change(d => d.ScaleWithPicture());
        SetDock(scale, Avalonia.Controls.Dock.Right);
        _resized.Children.AddRange([scale, _resizedWords]);

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,4,*") };
        var settings = new ScrollViewer { Content = _settings, Padding = new Thickness(0, 0, 10, 0), MaxHeight = 520 };
        Grid.SetRow(_list.View, 2);
        right.Children.AddRange([settings, _list.View]);
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(right, 2);
        _body.Children.AddRange([_canvas, splitter, right]);
        SetDock(_toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        SetDock(_resized, Avalonia.Controls.Dock.Top);
        _empty = new EmptyState(Icons.Scissors, "Double-click a picture in Project to cut it into sprites.");
        SetDock(_empty, Avalonia.Controls.Dock.Top);
        Children.AddRange([_toolbar, _message, _resized, _empty, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        editor.ShellDrafts.Add(() => Drafts);
        editor.ShellDiskChecks.Add(() =>
        {
            var what = _document?.CheckDisk() ?? OutsideChange.None;
            if (what == OutsideChange.Reloaded)
            {
                Look();
            }

            return (_document?.MetaPath ?? "", what);
        });
        editor.ShellMoved.Add((from, to) =>
        {
            if (_document is { } document && EditorFiles.After(document.FullPath, from, to) is { } now)
            {
                document.MovedTo(now);
            }
        });
    }

    public override string Title => "Sprite Cutter";

    public override string Icon => Icons.Scissors;

    public override bool HasOwnObjects => true;

    public override bool HasOwnProperties => true;

    public override IReadOnlyList<Draft> Drafts => _document is { IsDirty: true } document ? [new Draft($"{Path.GetFileName(document.FullPath)} (cuts)", Save, document.MetaPath, () => document.Committed)] : [];

    public override IReadOnlyList<Services.OpenFile> OpenFiles => _document is { } open ? [new(open.FullPath)] : [];

    private EditorContext Context => _editor.ShellContext;

    public override void Reopen(IReadOnlyList<Services.OpenFile> files) => Context.OpenSpriteCutsRequest = (files[^1].File, null);

    public override void CloseFiles()
    {
        _document = null;
        TakePicture(null);
        _canvas.Chosen.Clear();
        (_canvas.Document, _list.Document) = (null, null);
        (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible, _resized.IsVisible) = (false, false, false, false);
    }

    public override bool WantsFront()
    {
        if (Context?.OpenSpriteCutsRequest is var (path, cut))
        {
            Context.OpenSpriteCutsRequest = null;
            _editor.GuardDrafts(path == _document?.FullPath ? [] : Drafts, () =>
            {
                Open(path);
                Choose(cut);
            });
        }

        var front = _front;
        _front = false;
        return front;
    }

    private void Open(string fullPath)
    {
        _front = true;
        if (_document?.FullPath == fullPath)
        {
            return; // it is open already: back to it, with what was changed
        }

        try
        {
            var assets = Context.Session.Assets;
            if (!assets.TryGetGuid(AssetPaths.ToRelative(assets.AssetsDirectory, fullPath), out var guid))
            {
                throw new InvalidDataException("It is not in the project's Assets, or not imported yet.");
            }

            var document = new SpriteCutDocument(assets, guid);
            CloseFiles();
            (_document, _canvas.Document, _list.Document, _read) = (document, document, document, File.GetLastWriteTimeUtc(fullPath));
            TakePicture(document.Picture);
            _canvas.Fit();
            _settings.Reset(document);
            (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (true, true, false);
            Look();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or KeyNotFoundException)
        {
            Fail($"{Path.GetFileName(fullPath)}: {ex.Message}", ex, $"Open {fullPath} in the Sprite Cutter");
        }
    }

    private void Choose(string? part)
    {
        if (part is not null && _document?.Cuts.FindIndex(c => c.SubAsset == part) is >= 0 and var cut)
        {
            _canvas.Chosen.Clear();
            _canvas.Chosen.Add(cut);
            _list.Reveal(cut);
            ChoseOn(canvas: false);
        }
    }

    /// <summary>The picture on the screen: with the engine's own decoder, so that every format it knows can be cut.</summary>
    private void TakePicture(Graphics.Image? image)
    {
        var before = _canvas.Picture;
        Bitmap? picture = null;
        if (image is not null)
        {
            var pin = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
            try
            {
                picture = new Bitmap(PixelFormat.Rgba8888, AlphaFormat.Unpremul, pin.AddrOfPinnedObject(), new PixelSize(image.Width, image.Height), new Vector(96, 96), image.Width * 4);
            }
            finally
            {
                pin.Free();
            }
        }

        (_canvas.Picture, _list.Picture) = (picture, picture);
        before?.Dispose();
    }

    public override void Show()
    {
        _empty.Show(_document is null);
        if (_document is not { } document)
        {
            return;
        }

        if (File.Exists(document.FullPath) && File.GetLastWriteTimeUtc(document.FullPath) is var written && written != _read)
        {
            _read = written;
            try
            {
                document.ReadPicture();
                TakePicture(document.Picture);
                Look();
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                Fail($"{Path.GetFileName(document.FullPath)}: {ex.Message}", ex, $"Read {document.FullPath} again");
            }
        }

        ToolBar.ShowFile(_file, document.FullPath, document.IsDirty);
        _count.Text = $"{Words.Count(document.Cuts.Count, "cut")}, {document.Picture.Width} x {document.Picture.Height}";
        _resized.IsVisible = document.IsOtherSize;
        if (document.IsOtherSize && document.CutFor is { } was)
        {
            _resizedWords.Text = $"The picture was {was.X:0} x {was.Y:0} when it was cut and is {document.Picture.Width} x {document.Picture.Height} now.";
        }

        _settings.Show();
    }

    /// <summary>After a change: what is chosen is still there, and everything is drawn as it is now.</summary>
    private void Look()
    {
        var count = _document?.Cuts.Count ?? 0;
        _canvas.Chosen.RemoveWhere(i => i >= count);
        _canvas.InvalidateVisual();
        _list.InvalidateMeasure();
        _list.InvalidateVisual();
    }

    private void Change(Action<SpriteCutDocument> change)
    {
        if (_document is { } document)
        {
            change(document);
            Look();
            _steps.Edited();
        }
    }

    private void ChoseOn(bool canvas)
    {
        _settings.EndPlan();
        if (_canvas.Chosen.Count > 0)
        {
            if (canvas)
            {
                _list.Reveal(_canvas.Chosen.Max);
            }
            else
            {
                _canvas.Reveal(_canvas.Chosen.Max);
            }
        }

        Look();
        _settings.Show();
    }

    private void Anew(IReadOnlyList<SpriteCut> cuts)
    {
        if (_document is { } document)
        {
            _ = AskAsync(document.Cuts.Where(c => cuts.All(n => n.Id != c.Id)), () => Change(d =>
            {
                d.Replace(cuts);
                _canvas.Chosen.Clear();
            }));
        }
    }

    private void Delete()
    {
        if (_document is { } document && _canvas.Chosen.Count > 0)
        {
            var going = _canvas.Chosen.Select(i => document.Cuts[i]).ToList();
            _ = AskAsync(going, () => Change(d =>
            {
                d.Remove(going.Select(c => d.Cuts.IndexOf(c)));
                _canvas.Chosen.Clear();
            }));
        }
    }

    /// <summary>Asks first when something in the project shows cuts that are about to go.</summary>
    private async Task AskAsync(IEnumerable<SpriteCut> going, Action then)
    {
        if (_document is not { } document || _asking)
        {
            return;
        }

        _asking = true;
        try
        {
            var session = Context.Session;
            var uses = document.Uses(going, [(session.ScenePath ?? "The open scene", session.History.Snapshot)]);
            if (uses.Count == 0 || TopLevel.GetTopLevel(this) is not Window window || await new Dialogs.CutsInUseDialog(uses).AskAsync(window).ConfigureAwait(true))
            {
                then();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail($"It could not be looked up what uses the cuts: {ex.Message}", ex, "Look up what uses cuts");
        }
        finally
        {
            _asking = false;
        }
    }

    private bool Save()
    {
        (TopLevel.GetTopLevel(this) as ICommitsTyped)?.CommitTyped();
        try
        {
            if (_document is { } document)
            {
                _editor.KeepOutsideVersion(document.Disk, document.MetaPath);
                foreach (var problem in document.Save())
                {
                    EditorLog.Warning(Context.Logger, $"{Path.GetFileName(document.FullPath)}: {problem}");
                }
            }

            _message.IsVisible = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyNotFoundException)
        {
            Fail(ex.Message, ex, $"Save the cuts of {_document?.FullPath}");
            return false;
        }
    }

    private void Fail(string message, Exception ex, string action)
    {
        (_message.Text, _message.IsVisible) = (message, true);
        EditorLog.ActionFailed(Context.Logger, ex, action);
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        var (control, shift, typing) = (e.KeyModifiers.HasFlag(KeyModifiers.Control), e.KeyModifiers.HasFlag(KeyModifiers.Shift), e.Source is TextBox);
        Action? action = e.Key switch
        {
            Avalonia.Input.Key.S when control && !shift => () => Save(),
            _ when typing || _document is null => null, // the field undoes its own typing
            Avalonia.Input.Key.Z when control && !shift => () => Change(d => d.Undo()),
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y when control => () => Change(d => d.Redo()),
            Avalonia.Input.Key.A when control => () =>
            {
                _canvas.Chosen.UnionWith(Enumerable.Range(0, _document!.Cuts.Count));
                ChoseOn(canvas: false);
            },
            Avalonia.Input.Key.Delete => Delete,
            Avalonia.Input.Key.F when !control => _canvas.ShowChosen,
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }
}

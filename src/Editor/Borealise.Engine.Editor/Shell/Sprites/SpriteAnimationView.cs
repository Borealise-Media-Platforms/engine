// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Editor.Shell.Sheets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Sprites;

/// <summary>
/// The Sprite Animation tab: a clip (<c>.brlsanim</c>) made by clicking pictures on its sheet, with its frames in a strip under it and a
/// preview that plays. Space plays and stops, the arrows go from frame to frame, Delete takes frames out, Ctrl+D doubles them; Ctrl+S
/// saves, Ctrl+Z and Ctrl+Y undo and redo.
/// </summary>
internal sealed class SpriteAnimationView : ShellPanel
{
    private static readonly IBrush Shade = new SolidColorBrush(Color.FromArgb(0xC0, 0x13, 0x14, 0x17));
    private static readonly double[] Speeds = [0.1, 0.25, 0.5, 1, 2];
    private readonly EditorApp _editor;
    private readonly SheetView _sheet;
    private readonly FrameStrip _strip;
    private readonly SpritePreview _preview;
    private readonly SpriteAnimationSettings _settings;
    private readonly EditSteps _steps;
    private readonly ScrollViewer _room;
    private readonly ToggleButton _play = ShellTheme.IconButton(new ToggleButton(), Icons.Play, "Play and stop (Space)", 28);
    private readonly ToggleButton _onion = ShellTheme.IconButton(new ToggleButton(), Icons.Layers, "See the frame before through this one", 28);
    private readonly ComboBox _speed = new() { ItemsSource = Speeds.Select(s => $"{s.ToString(System.Globalization.CultureInfo.InvariantCulture)}x").ToList(), SelectedIndex = 3, FontSize = 12 };
    private readonly TextBlock _time = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(6, 0) };
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _problems = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = ShellTheme.Error, Margin = new Thickness(8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _message = new() { Foreground = ShellTheme.Muted, Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
    private readonly EmptyState _empty;
    private readonly TextBlock _noSheet = new() { Foreground = ShellTheme.Muted, Margin = new Thickness(12), TextWrapping = TextWrapping.Wrap };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("*,4,340"), IsVisible = false };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = new();
    private float _played;
    private readonly ToolBar _toolbar = new() { Margin = new Thickness(4, 3), IsVisible = false };
    private SpriteAnimationDocument? _document;
    private bool _front;

    public SpriteAnimationView(EditorApp editor)
    {
        _editor = editor;
        _steps = new EditSteps(this, () => _document?.Commit());
        _sheet = new SheetView(editor) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Overlay = DrawOver, Word = "Picture" };
        _sheet.Picked += (from, to, _) => Change(d =>
        {
            // After the frame that was put in last, or is chosen: clicks one after the other come in that order.
            var cells = _sheet.Between(from, to).ToList();
            Choose(d.Insert(_strip!.Chosen.Count > 0 ? _strip.Chosen.Max + 1 : d.Frames.Count, cells), cells.Count);
        });
        _strip = new FrameStrip
        {
            Clicked = frame => Stop(frame),
            Dropped = before => Change(d => Choose(d.Move(_strip!.Chosen, before), _strip.Chosen.Count)),
        };
        _preview = new SpritePreview
        {
            PivotMoved = to =>
            {
                Stop(_strip!.Shown);
                Change(d => d.Change(_strip.Chosen.Contains(_strip.Shown) ? _strip.Chosen : [_strip.Shown], f => f with { Pivot = to }));
            },
        };
        _settings = new SpriteAnimationSettings(editor, _sheet, _strip, _steps.Edited);
        _play.Click += (_, _) => Play(_play.IsChecked == true);
        _onion.Click += (_, _) => Paint();
        _speed.SelectionChanged += (_, _) => Restart();
        _timer.Tick += (_, _) => Tick();
        _toolbar.AddFile(_file, () => Save(), () => Change(d => d.Undo()), () => Change(d => d.Redo()))
            .Add(ShellTheme.IconButton(Icons.ZoomOut, "Smaller (Ctrl + wheel)", _sheet.ZoomOut, 28), rank: 1, line: true)
            .Add(ShellTheme.IconButton(Icons.ZoomIn, "Larger (Ctrl + wheel)", _sheet.ZoomIn, 28), rank: 1)
            .Add(ShellTheme.IconButton(Icons.Scan, "Fit the width", _sheet.ZoomToFit, 28), rank: 1)
            .Add(ShellTheme.IconButton(Icons.Copy, "Double the chosen frames (Ctrl+D)", Double, 28), rank: 2, line: true)
            .Add(ShellTheme.IconButton(Icons.Trash2, "Take the chosen frames out (Delete)", Delete, 28), rank: 2)
            .Add(_problems, rank: 3, least: 50);

        _room = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Panel { Children = { _sheet, _noSheet } }, Background = ShellTheme.ChromeDark };
        var strip = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _strip, Height = FrameStrip.High + 14 };
        var left = new DockPanel();
        SetDock(strip, Avalonia.Controls.Dock.Bottom);
        left.Children.AddRange([strip, _room]);

        var player = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(4, 3) };
        player.Children.AddRange([
            ShellTheme.IconButton(Icons.ChevronLeft, "The frame before (Left)", () => Go(-1), 28), _play, ShellTheme.IconButton(Icons.ChevronRight, "The next frame (Right)", () => Go(1), 28),
            _speed, _onion, _time,
        ]);
        var right = new StackPanel { Children = { _preview, player, _settings } };
        var settings = new ScrollViewer { Content = right, Padding = new Thickness(0, 0, 10, 0) };
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(settings, 2);
        _body.Children.AddRange([left, splitter, settings]);
        SetDock(_toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        _message.IsVisible = false;
        _empty = EmptyState.OfFiles(editor, Icons.Clapperboard, "No sprite animation is open.", Borealise.Engine.Serialization.AssetTypes.Animation, "New sprite animation", (actions, folder) => actions.CreateSpriteAnimation(folder));
        SetDock(_empty, Avalonia.Controls.Dock.Top);
        Children.AddRange([_toolbar, _message, _empty, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        editor.ShellDrafts.Add(() => Drafts);
        editor.ShellDiskChecks.Add(() =>
        {
            var what = OutsideChange.None;
            Look(d => what = d.CheckDisk());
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

    public override string Title => "Sprite Animation";

    public override string Icon => Icons.Clapperboard;

    public override bool HasOwnObjects => true;

    public override bool HasOwnProperties => true;

    public override IReadOnlyList<Draft> Drafts => _document is { IsDirty: true } document ? [new Draft(Path.GetFileName(document.FullPath), Save, document.FullPath, () => document.Committed)] : [];

    private EditorContext Context => _editor.ShellContext;

    public override IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> OpenFiles => _document is { } open ? [new(open.FullPath)] : [];

    public override void Reopen(IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> files) => Context.OpenSpriteAnimationRequest = files[^1].File;

    public override void CloseFiles()
    {
        Play(false);
        (_document, _strip.Document, _preview.Document) = (null, null, null);
        (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (false, false, false);
    }

    public override bool WantsFront()
    {
        if (Context?.OpenSpriteAnimationRequest is { } path)
        {
            Context.OpenSpriteAnimationRequest = null;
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
        var problems = document.Problems;
        var fresh = document.Frames.Count == 0 && document.Sheet.Texture != Guid.Empty;
        _problems.Text = problems.Count == 0 ? "" : fresh ? "Click the pictures of the movement, one after the other" : problems[0];
        _problems.Foreground = fresh ? ShellTheme.Muted : ShellTheme.Error;
        ToolTip.SetTip(_problems, problems.Count == 0 ? null : string.Join("\n", problems));
        _sheet.Fit(_room.Viewport.Width - 4);
        _sheet.Show(document.Sheet);
        (_noSheet.Text, _noSheet.IsVisible) = (_sheet.Problem, _sheet.Problem is not null);
        (_strip.Sheet, _preview.Sheet) = (_sheet.Picture, _sheet.Picture);
        _settings.Show(document);
        Paint();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Play(false); // nobody sees it
        (_strip.Sheet, _preview.Sheet) = (null, null);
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
            Play(false);
            _document = new SpriteAnimationDocument(fullPath);
            (_strip.Document, _preview.Document) = (_document, _document);
            Choose(0, 0);
            _settings.Reset();
            _sheet.ZoomToFit();
            (_toolbar.IsVisible, _body.IsVisible, _message.IsVisible) = (true, true, false);
        }
        catch (Exception ex) when (ex is SerializationException or IOException or UnauthorizedAccessException)
        {
            Fail($"{Path.GetFileName(fullPath)}: {ex.Message}", ex, $"Open sprite animation {fullPath}");
        }
    }

    private void Choose(int first, int count)
    {
        _strip.Choose(first, count);
        _strip.Shown = Math.Max(0, first + count - 1);
    }

    private void Look(Action<SpriteAnimationDocument> change)
    {
        if (_document is { } document)
        {
            change(document);
            _strip.Chosen.RemoveWhere(i => i >= document.Frames.Count);
            _strip.Shown = Math.Clamp(_strip.Shown, 0, Math.Max(0, document.Frames.Count - 1));
            _strip.InvalidateMeasure();
            Paint();
        }
    }

    private void Change(Action<SpriteAnimationDocument> change)
    {
        Look(change);
        _steps.Edited();
    }

    private void Delete() => Change(d =>
    {
        var first = _strip.Chosen.Count > 0 ? _strip.Chosen.Min : 0;
        d.Remove(_strip.Chosen);
        Choose(Math.Min(first, d.Frames.Count - 1), 1);
    });

    private void Double() => Change(d => Choose(d.Duplicate(_strip.Chosen), _strip.Chosen.Count));

    private void Go(int by)
    {
        if (_document is { Frames.Count: > 0 and var count })
        {
            Stop((_strip.Shown + by + count) % count);
            _strip.Choose(_strip.Shown);
        }
    }

    private void Stop(int frame)
    {
        Play(false);
        _strip.Shown = frame;
        Paint();
    }

    private void Play(bool on)
    {
        on &= _document?.Clip is not null;
        _play.Show(on);
        _timer.IsEnabled = on;
        _played = 0f;
        Restart();
    }

    private void Restart()
    {
        _clock.Restart();
        Paint();
    }

    private void Tick()
    {
        if (_document?.Clip is not { } clip)
        {
            Play(false);
            return;
        }

        _played += (float)(_clock.Elapsed.TotalSeconds * Speeds[Math.Max(0, _speed.SelectedIndex)]);
        _clock.Restart();
        if (!clip.Loop && _played > clip.Duration + 0.5f)
        {
            _played = 0f; // once more, after a rest
        }

        var frame = clip.FrameAt(_played);
        if (frame != _strip.Shown)
        {
            _strip.Shown = frame;
            Paint();
        }
    }

    private void Paint()
    {
        _preview.Frame = _strip.Shown;
        var count = _document?.Frames.Count ?? 0;
        _preview.Onion = _onion.IsChecked == true && count > 1 && !(_strip.Shown == 0 && _document!.Mode != AnimationMode.Loop) ? (_strip.Shown + count - 1) % count : null;
        _onion.Show(_onion.IsChecked == true);
        _time.Text = _document?.Clip is { } clip ? $"{_strip.Shown + 1} of {count}, {clip.Duration.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} s" : "";
        _preview.InvalidateVisual();
        _strip.InvalidateVisual();
        _sheet.InvalidateVisual();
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
                Context.Session.Assets.Refresh(); // the game shows it now, not in a moment
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail(ex.Message, ex, $"Save sprite animation {_document?.FullPath}");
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
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var typing = e.Source is TextBox;
        Action? action = e.Key switch
        {
            Avalonia.Input.Key.S when control && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Save(),
            _ when typing || _document is null => null, // the field undoes its own typing
            Avalonia.Input.Key.Z when control && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Change(d => d.Undo()),
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y when control => () => Change(d => d.Redo()),
            Avalonia.Input.Key.A when control => () => _strip.Choose(0, _document!.Frames.Count),
            Avalonia.Input.Key.D when control => Double,
            Avalonia.Input.Key.Space => () => Play(!_timer.IsEnabled),
            Avalonia.Input.Key.Left => () => Go(-1),
            Avalonia.Input.Key.Right => () => Go(1),
            Avalonia.Input.Key.Delete => Delete,
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    /// <summary>On the sheet: which pictures are frames, and the one that is shown.</summary>
    private void DrawOver(DrawingContext context)
    {
        if (_document is not { } document)
        {
            return;
        }

        foreach (var cell in document.Frames.Select((f, i) => (f.Cell, At: i)).GroupBy(f => f.Cell))
        {
            var numbers = string.Join(", ", cell.Take(4).Select(f => f.At)) + (cell.Count() > 4 ? "..." : "");
            var line = new FormattedText(numbers, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, Brushes.White);
            var at = _sheet.Place(cell.Key);
            context.FillRectangle(Shade, new Rect(at.X, at.Y, line.Width + 4, line.Height));
            context.DrawText(line, new Point(at.X + 2, at.Y));
        }

        if (_strip.Shown < document.Frames.Count)
        {
            context.DrawRectangle(new Pen(ShellTheme.Accent, 2), _sheet.Place(document.Frames[_strip.Shown].Cell));
        }
    }
}

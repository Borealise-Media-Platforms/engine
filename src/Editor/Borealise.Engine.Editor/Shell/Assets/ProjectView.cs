// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// The Assets folder and the C# scripts project: the path to the folder shown, a search over the whole project with a kind to look for,
/// the folder tree, and the files as tiles with pictures (<see cref="TileGrid"/>), whose size a slider sets, down to a list. Click an
/// asset to inspect it, double-click to open it or to go into a folder; drag files onto a folder to move them, onto a field in
/// Properties, onto the Scene view and the tool panels. Files dropped from the desktop are copied in (<see cref="FileImport"/>).
/// Right-click for the menus (<see cref="ProjectMenus"/>); Enter opens, F2 renames, Delete deletes, Ctrl+D duplicates, Backspace goes up.
/// </summary>
internal sealed class ProjectView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly StackPanel _path = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly TextBlock _counted = new() { Foreground = ShellTheme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly FolderTree _tree = new() { Width = double.NaN };
    private readonly TileGrid _grid;
    private readonly Border _files;
    private readonly EmptyState _empty = new(Icons.FolderOpen, ""); // without a background: a right click and a drop reach the list
    private readonly TextBlock _note = new() { Foreground = ShellTheme.Warning, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly DockPanel _noteBar = new() { IsVisible = false, Margin = new Thickness(8, 2) };
    private readonly TextBox _search = new() { PlaceholderText = "Search the project", FontSize = 12, MinHeight = 24, MinWidth = 0, Padding = new Thickness(6, 2), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ComboBox _kind = new() { ItemsSource = AssetKind.All.Select(k => k.Name).ToArray(), SelectedIndex = 0, FontSize = 12, MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _size = new() { Minimum = TileLayout.Least, Maximum = TileLayout.Most, Margin = new Thickness(0, -10), Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _sizeSettled = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly AssetDrag _drag;
    private ProjectActions _actions = null!;
    private ProjectMenus _menus = null!;
    private readonly HashSet<Guid> _opened = []; // pictures whose cuts are shown after them
    private FolderKey _folder = new(false, "");
    private Guid? _seen; // the asset the editor had selected when the files were last matched to it
    private (int Assets, int Problems, bool Searching) _counts;
    private (string Text, int Kind) _searched;
    private long _searchedAt;
    private (string[] Folders, string[] Scripts) _disk = ([], []); // for the search; looked through in the background
    private Task<(string[] Folders, string[] Scripts)>? _walk;
    private long _walkedAt = -WalkEvery;
    private const int WalkEvery = 2000;
    private IReadOnlyList<string> _pickSoon = []; // paths of files just made, picked as soon as the database has them
    private bool _front;
    private bool _copying;

    public ProjectView(EditorApp editor, EngineView view)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        _grid = new TileGrid(editor.ShellThumbnails);
        _grid.Chosen += Chosen;
        _grid.Opened += Open;
        _grid.Unfolded += entry =>
        {
            if (entry.Guid is { } guid && !_opened.Remove(guid))
            {
                _opened.Add(guid);
            }

            _searched = default;
            Show();
        };
        _grid.KeyDown += OnKeys;
        _grid.ContextRequested += (_, e) =>
        {
            var entry = e.TryGetPosition(_grid, out var at) ? _grid.EntryAt(at) : _grid.Current;
            (entry is null ? _menus.Background() : _menus.For(_grid.PickedEntries is { Count: > 1 } many && many.Contains(entry) ? many : [entry])).Open(_grid);
            e.Handled = true;
        };
        _tree.Picked += folder =>
        {
            _search.Text = "";
            _kind.SelectedIndex = 0;
            Navigate(folder);
        };
        _search.TextChanged += (_, _) => Show();
        _search.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape)
            {
                _search.Text = "";
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.Down && _grid.Entries.Count > 0)
            {
                _grid.Focus();
                _grid.Go(Avalonia.Input.Key.Home, range: false);
                e.Handled = true;
            }
        };
        _kind.SelectionChanged += (_, _) => Show();
        ToolTip.SetTip(_kind, "Show only files of one kind, from the whole project");
        ToolTip.SetTip(_size, "The size of the pictures; all the way to the left is a list");
        _size.ValueChanged += (_, e) =>
        {
            if (_menus is null || _editor.ShellContext is not { } context)
            {
                return; // the slider settling into its range, before it is told the size
            }

            _grid.Size = e.NewValue;
            if (context.Preferences.Files.TileSize != e.NewValue)
            {
                context.Preferences.Files.TileSize = e.NewValue;
                _sizeSettled.Stop();
                _sizeSettled.Start();
            }
        };
        _sizeSettled.Tick += (_, _) =>
        {
            _sizeSettled.Stop();
            _editor.ShellSavePreferences();
        };

        // The path loses its beginning, not its end: what is asked of it is where one is.
        var way = new EndPanel(_path, _counted);
        var tools = new ToolBar(6) { HorizontalAlignment = HorizontalAlignment.Right }
            .Add(_search, ToolFit.Always, full: 180, least: 90)
            .Add(_kind, rank: 2, full: 120, least: 80, word: "Kind")
            .Add(_size, rank: 1, full: 90, least: 60, word: "Size of the pictures", menu: () => [.. new[] { ("List", TileLayout.Least), ("Small", 64d), ("Medium", 96d), ("Large", TileLayout.Most) }.Select(s => new MenuEntry(s.Item1, Action: () => _size.Value = s.Item2))]);
        var bar = new Grid { Margin = new Thickness(6, 3), ColumnDefinitions = new ColumnDefinitions("*,2*") };
        bar.ColumnDefinitions[1].MaxWidth = 408;
        Grid.SetColumn(tools, 1);
        bar.Children.AddRange([way, tools]);
        SetDock(bar, Avalonia.Controls.Dock.Top);
        var closeNote = ShellTheme.IconButton(Icons.X, "Close", () => _noteBar.IsVisible = false, 20);
        SetDock(closeNote, Avalonia.Controls.Dock.Right);
        _noteBar.Children.AddRange([closeNote, _note]);
        SetDock(_noteBar, Avalonia.Controls.Dock.Top);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("200,4,*") };
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        _files = new Border { BorderThickness = new Thickness(2), BorderBrush = Avalonia.Media.Brushes.Transparent, Child = new Grid { Children = { _grid.View, _empty } } };
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(_files, 2);
        body.Children.AddRange([new ScrollViewer { Content = _tree }, splitter, _files]);
        Children.AddRange([bar, _noteBar, body]);
        _empty.With("Import files...", () => _ = PickFilesAsync()).With("New...", () => _menus.Background().Open(_grid));
        editor.ShellProjectFolder = () => _folder.InScripts ? "" : _folder.Relative;
        editor.ShellOpenFile = entry =>
        {
            if (entry.Guid is { } guid)
            {
                editor.ShellContext.Session.Selection.SelectAsset(guid); // a picture has no editor: Properties show it
            }

            Open(entry);
        };
        _drag = new AssetDrag(body, editor, view, Dragged, OverFolder);
        DragDrop.SetAllowDrop(body, true);
        DragDrop.AddDragOverHandler(body, (_, e) => e.DragEffects = FromDesktop(e) is not null ? DragDropEffects.Copy : DragDropEffects.None);
        DragDrop.AddDragLeaveHandler(body, (_, _) => Light(null));
        DragDrop.AddDropHandler(body, Dropped);
        editor.ShellReveal = Reveal;
    }

    public override string Title => "Project";

    public override string Icon => Icons.Folder;

    private ProjectActions Actions => _actions ??= new ProjectActions(_editor.ShellContext);

    private bool Searching => _kind.SelectedIndex > 0 || !string.IsNullOrWhiteSpace(_search.Text);

    public override bool WantsFront()
    {
        var front = _front;
        _front = false;
        return front;
    }

    public override void Show()
    {
        if (_editor.ShellContext is not { } context)
        {
            return;
        }

        if (_menus is null)
        {
            _menus = new ProjectMenus(_editor, Actions, _grid, () => _folder, Open, Duplicate, () => _ = PickFilesAsync(), Show);
            _size.Value = _grid.Size = context.Preferences.Files.TileSize;
        }

        var scripts = Actions.ScriptsRoot;
        if (_folder.InScripts && (scripts is null || !Directory.Exists(Path.Combine(scripts, _folder.Relative))))
        {
            _folder = new FolderKey(false, "");
        }

        _tree.Show(context.Session.Assets.AssetsDirectory, scripts, _folder);
        ShowEntries(scripts);
        var counts = (context.Session.Assets.Assets.Count, context.Session.Assets.Diagnostics.Count, Searching);
        if (counts != _counts)
        {
            _counts = counts;
            ShowPath(scripts);
        }

        _empty.Words = Searching ? "Nothing in the project is called that." : _folder.InScripts ? "Empty folder. Create a C# component from the Script Editor." : "Drop files here.";
        _empty.Show(_grid.Entries.Count == 0);
        foreach (var button in _empty.Buttons)
        {
            button.IsVisible = !Searching && !_folder.InScripts;
        }

        PickNewFiles();
        var asset = context.Session.Selection.Asset;
        if (asset != _seen)
        {
            _seen = asset;
            _grid.Show(asset is { } guid && _grid.Entries.FirstOrDefault(e => e.Guid == guid) is { } entry ? [entry.Key] : []);
        }
    }

    private void ShowEntries(string? scripts)
    {
        ProjectEntry[] entries;
        if (Searching)
        {
            Walk(scripts);
            var search = ((_search.Text ?? "").Trim(), _kind.SelectedIndex);
            if (search == _searched && Environment.TickCount64 - _searchedAt < 1000)
            {
                return; // the files of the whole project are not looked through ten times a second
            }

            (_searched, _searchedAt) = (search, Environment.TickCount64);
            entries = Found(scripts, search.Item1, AssetKind.All[Math.Max(0, search.SelectedIndex)]);
        }
        else
        {
            _searched = default;
            entries = _folder.InScripts ? ScriptEntries(scripts!) : AssetEntries();
        }

        if (!entries.SequenceEqual(_grid.Entries))
        {
            _grid.ShowsFolders = Searching;
            _grid.Entries = entries;
            ShowPath(scripts);
        }
    }

    /// <summary>Reads the folders and the scripts' files anew when they are old, away from this thread: a project can have thousands.</summary>
    private void Walk(string? scripts)
    {
        if (_walk is { IsCompleted: true } done)
        {
            if (done.IsCompletedSuccessfully)
            {
                (_disk, _searched) = (done.Result, default); // the search looks again
            }

            (_walk, _walkedAt) = (null, Environment.TickCount64);
        }
        else if (_walk is null && Environment.TickCount64 - _walkedAt >= WalkEvery)
        {
            var assets = _editor.ShellContext.Session.Assets.AssetsDirectory;
            _walk = Task.Run(() => (ProjectActions.Everything(assets).Folders, scripts is null ? [] : ProjectActions.Everything(scripts, skipBuildOutput: true).Files));
        }
    }

    private ProjectEntry[] AssetEntries()
    {
        var (folder, folders, files) = Actions.List(_folder.Relative);
        _folder = _folder with { Relative = folder };
        return
        [
            .. folders.Select(f => new ProjectEntry(f, ProjectActions.Combine(folder, f), IsFolder: true, InScripts: false)),
            .. files.Select(f => ProjectActions.Combine(folder, f)).SelectMany(path => WithCuts(path, Record(path))),
        ];
    }

    /// <summary>The file, and after it its cuts when they are shown.</summary>
    private IEnumerable<ProjectEntry> WithCuts(string path, AssetRecord? record)
    {
        var entry = Entry(path, record);
        if (record is null || _editor.ShellCuts(record) is not { Count: > 0 } cuts)
        {
            return [entry];
        }

        var open = _opened.Contains(record.Guid);
        entry = entry with { Cuts = cuts.Count, Unfolded = open };
        return open ? cuts.Select(c => ProjectEntry.Of(record, c)).Prepend(entry) : [entry];
    }

    private AssetRecord? Record(string path) => _editor.ShellContext.Session.Assets is var assets && assets.TryGetGuid(path, out var guid) ? assets.Get(guid) : null;

    private static ProjectEntry Entry(string path, AssetRecord? record) => new(Path.GetFileName(path), path, false, false, record?.Guid, record?.Type,
        record?.Status == AssetImportStatus.Failed ? string.Join('\n', record.Messages) : null, record?.SourceHash);

    private ProjectEntry[] ScriptEntries(string root)
    {
        var full = Path.Combine(root, _folder.Relative);
        return
        [
            .. Directory.GetDirectories(full).Where(d => !ProjectActions.IsBuildOutput(d)).Order(StringComparer.OrdinalIgnoreCase)
                .Select(d => new ProjectEntry(Path.GetFileName(d), ProjectActions.Combine(_folder.Relative, Path.GetFileName(d)), IsFolder: true, InScripts: true)),
            .. Directory.GetFiles(full).Order(StringComparer.OrdinalIgnoreCase).Select(f => new ProjectEntry(Path.GetFileName(f), f, IsFolder: false, InScripts: true)),
        ];
    }

    /// <summary>The files of the whole project with these words in their names; folders too while every kind is asked for.</summary>
    private ProjectEntry[] Found(string? scripts, string text, AssetKind kind)
    {
        var assets = _editor.ShellContext.Session.Assets;
        var everything = kind.Types.Length == 0;
        IEnumerable<ProjectEntry> found = assets.Assets.Where(a => kind.Has(a.Type) && AssetKind.Matches(a.Name, text)).Select(a => Entry(a.Path, a));
        if (everything)
        {
            found = found.Concat(_disk.Folders.Where(d => AssetKind.Matches(Path.GetFileName(d), text))
                .Select(d => new ProjectEntry(Path.GetFileName(d), AssetPaths.ToRelative(assets.AssetsDirectory, d), IsFolder: true, InScripts: false)));
        }

        if (text.Length > 0 && kind.Has(AssetTypes.Texture))
        {
            found = found.Concat(assets.Assets.SelectMany(a => _editor.ShellCuts(a).Where(c => AssetKind.Matches(c.Name, text)).Select(c => ProjectEntry.Of(a, c))));
        }

        if (scripts is not null && kind.Has(AssetKind.CSharp))
        {
            found = found.Concat(_disk.Scripts.Where(f => (everything || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) && AssetKind.Matches(Path.GetFileName(f), text))
                .Select(f => new ProjectEntry(Path.GetFileName(f), f, IsFolder: false, InScripts: true)));
        }

        return [.. found.OrderBy(e => !e.IsFolder).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The way to the folder shown, each part a button; then the counts (or the scripts project's place).</summary>
    private void ShowPath(string? scripts)
    {
        _path.Children.Clear();
        var words = "";
        if (Searching)
        {
            words = $"{_grid.Entries.Count} found in the project";
        }
        else
        {
            var parts = _folder.Relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
            _path.Children.Add(Crumb(_folder.InScripts ? "Scripts" : "Assets", ""));
            for (var i = 0; i < parts.Length; i++)
            {
                _path.Children.Add(new TextBlock { Text = "/", Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center });
                _path.Children.Add(Crumb(parts[i], string.Join('/', parts[..(i + 1)])));
            }

            var assets = _editor.ShellContext.Session.Assets;
            words = _folder.InScripts ? $"   C# scripts project: {scripts}" : $"   {assets.Assets.Count} assets, {assets.Diagnostics.Count} problems";
        }

        _counted.Text = words;
    }

    private Button Crumb(string name, string relative)
    {
        var button = new Button { Content = name, FontSize = 12, Padding = new Thickness(6, 1), MinHeight = 0, Background = Avalonia.Media.Brushes.Transparent };
        button.Click += (_, _) => Navigate(_folder with { Relative = relative });
        return button;
    }

    private void Navigate(FolderKey folder)
    {
        _folder = folder;
        Show();
        ShowPath(Actions.ScriptsRoot);
    }

    private void Leave()
    {
        _search.Text = "";
        _kind.SelectedIndex = 0;
    }

    /// <summary>Goes to an asset's folder and marks the file for a moment.</summary>
    private void Reveal(Guid guid)
    {
        if (_editor.ShellContext.Session.Assets.Get(guid) is not { } record)
        {
            return;
        }

        _front = true;
        Leave();
        Navigate(new FolderKey(false, (Path.GetDirectoryName(record.Path) ?? "").Replace('\\', '/')));
        _grid.Ping(Entry(record.Path, record).Key);
    }

    private void Chosen()
    {
        _pickSoon = [];
        if (_grid.Current is { Guid: { } guid })
        {
            _seen = guid;
            _editor.ShellContext.Session.Selection.SelectAsset(guid);
        }
    }

    private void PickNewFiles()
    {
        if (_pickSoon.Count == 0)
        {
            return;
        }

        var made = _grid.Entries.Where(e => !e.InScripts && _pickSoon.Contains(e.Path) && (e.IsFolder || e.Guid is not null)).ToList();
        if (made.Count == _pickSoon.Count)
        {
            _pickSoon = [];
            _grid.Show(made.Select(e => e.Key));
            _grid.Reveal(made[^1].Key);
            if (made[^1].Guid is { } guid)
            {
                _seen = guid;
                _editor.ShellContext.Session.Selection.SelectAsset(guid);
            }
        }
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        var picked = _grid.PickedEntries;
        switch (e.Key, e.KeyModifiers)
        {
            case (_, KeyModifiers.None or KeyModifiers.Shift) when _grid.Go(e.Key, e.KeyModifiers == KeyModifiers.Shift):
                break;
            case (Avalonia.Input.Key.Enter, KeyModifiers.None) when _grid.Current is { } current:
                Open(current);
                break;
            case (Avalonia.Input.Key.F2, KeyModifiers.None) when _grid.Current is { } current && ProjectMenus.CanChange(current):
                _menus.Rename(current);
                break;
            case (Avalonia.Input.Key.Delete, KeyModifiers.None) when picked.Count > 0 && picked.All(ProjectMenus.CanChange):
                _menus.Delete(picked);
                break;
            case (Avalonia.Input.Key.Back, KeyModifiers.None) when !Searching && _folder.Relative.Length > 0:
                Navigate(_folder with { Relative = (Path.GetDirectoryName(_folder.Relative) ?? "").Replace('\\', '/') });
                break;
            case (Avalonia.Input.Key.Escape, KeyModifiers.None) when Searching:
                Leave();
                break;
            case (Avalonia.Input.Key.D, KeyModifiers.Control):
                Duplicate(picked); // never the scene's object, also with nothing picked here
                break;
            case (Avalonia.Input.Key.A, KeyModifiers.Control):
                _grid.PickAll();
                break;
            case (Avalonia.Input.Key.F, KeyModifiers.Control):
                _search.Focus();
                _search.SelectAll();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Open(ProjectEntry entry)
    {
        if (entry.IsFolder)
        {
            Leave();
            Navigate(new FolderKey(entry.InScripts, entry.Path));
        }
        else if (entry.InScripts && BlocksOf(entry) is { } blocks)
        {
            _editor.OpenBlocks(blocks);
        }
        else
        {
            entry.Open(_editor.ShellContext);
        }
    }

    /// <summary>The object made of blocks that a file under Scripts/Blocks is about: its blocks, or the script they became.</summary>
    private string? BlocksOf(ProjectEntry entry)
    {
        const string Blocks = ".blocks.json";
        var name = entry.Name.EndsWith(Blocks, StringComparison.Ordinal) ? entry.Name[..^Blocks.Length] : Path.GetFileNameWithoutExtension(entry.Name);
        return entry.Path.Replace('\\', '/').StartsWith("Blocks/", StringComparison.Ordinal) && Build.Blocks.BlockPage.Names(_editor.ShellContext.Session.Project).Contains(name) ? name : null;
    }

    private void Duplicate(IReadOnlyList<ProjectEntry> entries)
    {
        string[] paths = [.. entries.Where(ProjectMenus.CanDuplicate).Select(e => e.Path)];
        if (paths.Length == 0)
        {
            return;
        }

        var copies = Actions.Duplicate(paths);
        if (copies.Count < ProjectFiles.Topmost(paths).Count)
        {
            Say("Not everything could be duplicated; the Console says why.");
        }

        _pickSoon = copies;
        _editor.ShellRefreshAssets();
    }

    /// <summary>What a press drags: everything picked when the file under the pointer is, that file first.</summary>
    private IReadOnlyList<ProjectEntry> Dragged(PointerEventArgs e)
    {
        var inside = new Rect(_grid.View.Viewport).Contains(e.GetPosition(_grid.View));
        return inside && _grid.EntryAt(e.GetPosition(_grid)) is { InScripts: false } entry && _grid.Picked.Has(entry.Key) && Drags(entry)
            ? [entry, .. _grid.PickedEntries.Where(p => p != entry && Drags(p))]
            : [];
    }

    private static bool Drags(ProjectEntry entry) => entry.Part is not null || ProjectMenus.CanChange(entry);

    private bool OverFolder(PointerEventArgs e, bool drop)
    {
        var folder = FolderAt(e.GetPosition);
        var files = _drag.Files;
        var usable = folder is { InScripts: false } && !files.Any(f => f.Part is not null) && !files.All(f => Holds(folder, f)) && !files.Any(f => f.IsFolder && ProjectFiles.IsInside(folder.Relative, f.Path));
        Light(usable && !drop ? folder : null);
        if (usable && drop)
        {
            var problems = Actions.MoveInto([.. files.Select(f => f.Path)], folder!.Relative);
            if (problems.Count > 0)
            {
                Say(string.Join('\n', problems.Take(5)) + (problems.Count > 5 ? $"\nand {problems.Count - 5} more" : ""));
            }

            _pickSoon = [];
            Show();
        }

        return folder is not null;
    }

    private static bool Holds(FolderKey folder, ProjectEntry file) => (Path.GetDirectoryName(file.Path) ?? "").Replace('\\', '/') == folder.Relative;

    /// <summary>The folder to drop on: one of the tree or among the files, or the one shown, whose empty place is under the pointer.</summary>
    private FolderKey? FolderAt(Func<Visual, Point> at)
    {
        if (_tree.FolderAt(at(_tree)) is { } inTree && new Rect(_tree.Bounds.Size).Contains(at(_tree)))
        {
            return inTree;
        }

        if (!new Rect(_grid.View.Bounds.Size).Contains(at(_grid.View)))
        {
            return null;
        }

        return _grid.EntryAt(at(_grid)) is { IsFolder: true } folder ? new FolderKey(folder.InScripts, folder.Path) : Searching ? null : _folder;
    }

    private void Light(FolderKey? folder)
    {
        _tree.Light(folder);
        var tile = folder is null ? null : _grid.Entries.FirstOrDefault(e => e.IsFolder && e.InScripts == folder.InScripts && e.Path == folder.Relative);
        _grid.Light(tile?.Key);
        _files.BorderBrush = folder is not null && folder == _folder && !Searching ? ShellTheme.Accent : Avalonia.Media.Brushes.Transparent;
    }

    private FolderKey? FromDesktop(DragEventArgs e)
    {
        var folder = e.DataTransfer.Contains(DataFormat.File) && !_copying ? FolderAt(e.GetPosition) : null;
        Light(folder);
        return folder;
    }

    private void Dropped(object? sender, DragEventArgs e)
    {
        var folder = FromDesktop(e);
        Light(null);
        string[] files = [.. (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>()];
        if (folder is not null && files.Length > 0)
        {
            e.Handled = true;
            Dispatcher.UIThread.Post(() => _ = ImportAsync(files, folder)); // the file manager waits for this handler to end
        }
        else if (folder is not null)
        {
            Say("Only files of this computer can be dropped here. Save it to the disk first.");
        }
    }

    private async Task PickFilesAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } window)
        {
            return;
        }

        var folder = _folder;
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import files", AllowMultiple = true }).ConfigureAwait(true);
        string[] paths = [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
        if (paths.Length > 0)
        {
            await ImportAsync(paths, folder).ConfigureAwait(true);
        }
    }

    /// <summary>Copies files from elsewhere into a folder of the project; asks when some of their places are taken.</summary>
    private async Task ImportAsync(IReadOnlyList<string> files, FolderKey folder)
    {
        if (_copying || (folder.InScripts ? Actions.ScriptsRoot : _editor.ShellContext.Session.Assets.AssetsDirectory) is not { } root)
        {
            return;
        }

        _copying = true;
        try
        {
            var target = Path.Combine(root, folder.Relative);
            var plan = await Task.Run(() => FileImport.Plan(files, target)).ConfigureAwait(true);
            var answer = TakenPlaces.KeepBoth;
            if (plan.Taken is { Count: > 0 } taken)
            {
                if (TopLevel.GetTopLevel(this) is not Window window || await new Dialogs.TakenPlacesDialog([.. taken.Select(t => Path.GetRelativePath(target, t.Target))]).AskAsync(window).ConfigureAwait(true) is not { } said)
                {
                    return;
                }

                answer = said;
            }

            Say($"Copying {plan.Items.Count} {(plan.Items.Count == 1 ? "file" : "files")}...");
            var assets = _editor.ShellContext.Session.Assets;
            var identities = assets.Assets.Select(a => a.Guid).ToHashSet(); // the database is not asked from another thread
            var trash = Path.Combine(_editor.ShellContext.Session.Project.RootDirectory, "Library", "Trash");
            var clock = Stopwatch.StartNew();
            var (copied, problems) = await Task.Run(() => plan.Run(answer, identities.Contains, trash)).ConfigureAwait(true);
            var log = $"Copied {copied.Count} {(copied.Count == 1 ? "file" : "files")} into {(folder.InScripts ? "Scripts" : "Assets")}/{folder.Relative} in {clock.Elapsed.TotalSeconds:0.0} s";
            EditorLog.Info(_editor.ShellContext.Logger, log);
            string[] wrong = [.. plan.Problems, .. problems];
            Say(wrong.Length == 0 ? null : string.Join('\n', wrong.Take(5)) + (wrong.Length > 5 ? $"\nand {wrong.Length - 5} more" : ""));
            if (!folder.InScripts)
            {
                // What the drop put straight into the folder is picked: its files, and its folders.
                _pickSoon = folder != _folder || Searching ? [] : [.. copied.Concat(plan.Folders).Where(p => AssetPaths.Comparer.Equals(Path.GetDirectoryName(p), Path.TrimEndingDirectorySeparator(Path.GetFullPath(target)))).Select(p => AssetPaths.ToRelative(root, p))];
            }

            _editor.ShellRefreshAssets();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            EditorLog.ActionFailed(_editor.ShellContext.Logger, ex, "Copy files into the project");
            Say(ex.Message);
        }
        finally
        {
            _copying = false;
        }
    }

    /// <summary>A line over the files; null takes it away.</summary>
    private void Say(string? text) => (_note.Text, _noteBar.IsVisible) = (text, text is not null);
}

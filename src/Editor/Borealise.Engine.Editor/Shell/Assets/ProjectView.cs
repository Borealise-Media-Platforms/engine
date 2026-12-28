// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// The Assets folder and the C# scripts project, as the ImGui Project panel had them: the path to the folder shown, the
/// folder tree, and the folder's entries. Click an asset to inspect it, double-click to open it (scenes, layouts,
/// terrains, animators, text in the Script Editor) or a folder to go in; drag an asset onto a folder to move it, or
/// onto the Scene view and the tool panels as before. Right-click for the menus (<see cref="ProjectMenus"/>);
/// Enter opens, F2 renames, Delete deletes.
/// </summary>
internal sealed class ProjectView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly StackPanel _path = new() { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(6, 3) };
    private readonly FolderTree _tree = new() { Width = 200 };
    private readonly ListBox _list = new() { Background = ShellTheme.Chrome };
    private readonly TextBlock _empty = new() { Foreground = ShellTheme.Muted, FontSize = 12, Margin = new Thickness(8), IsHitTestVisible = false };
    private readonly Thumbnails _thumbnails;
    private ProjectActions _actions = null!;
    private ProjectMenus _menus = null!;
    private FolderKey _folder = new(false, "");
    private ProjectEntry[] _entries = [];
    private bool _syncing;
    private ProjectEntry? _plain; // a folder or a script picked in the list: no asset, so the editor's selection does not hold it
    private Guid? _plainOver;
    private (int Assets, int Problems) _counts;

    public ProjectView(EditorApp editor, EngineView view)
    {
        _editor = editor;
        _thumbnails = new Thumbnails(editor);
        Background = ShellTheme.Chrome;
        _list.ItemTemplate = new FuncDataTemplate<ProjectEntry?>((entry, _) => ProjectEntry.Row(entry, _thumbnails.For));
        _list.Styles.Add(ShellTheme.CompactItems());
        _list.SelectionChanged += (_, _) => Selected();
        _list.DoubleTapped += (_, e) => Open(EntryAt(e));
        _list.ContextRequested += (_, e) =>
        {
            var entry = EntryAt(e);
            (entry is null ? _menus.Background() : _menus.For(entry)).Open(_list);
            e.Handled = true;
        };
        _list.KeyDown += OnKeys;
        _tree.Picked += Navigate;
        SetDock(_path, Avalonia.Controls.Dock.Top);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("200,4,*") };
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Columns };
        var files = new Grid();
        files.Children.AddRange([_list, _empty]);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(files, 2);
        _tree.Width = double.NaN;
        body.Children.AddRange([new ScrollViewer { Content = _tree }, splitter, files]);
        Children.AddRange([_path, body]);
        _ = new AssetDrag(body, editor, view, e => EntryAt(e) is { InScripts: false, IsFolder: false } entry ? entry.Path : null, FolderAt, (path, folder) =>
        {
            Actions.MoveInto(path, folder);
            Show();
        });
    }

    public override string Title => "Project";

    public override string Icon => Icons.Folder;

    private ProjectActions Actions => _actions ??= new ProjectActions(_editor.ShellContext);

    public override void Show()
    {
        var context = _editor.ShellContext;
        _menus ??= new ProjectMenus(_editor, Actions, _list, () => _folder, Open, Show);
        var scripts = Actions.ScriptsRoot;
        if (_folder.InScripts && (scripts is null || !Directory.Exists(Path.Combine(scripts, _folder.Relative))))
        {
            _folder = new FolderKey(false, "");
        }

        _tree.Show(context.Session.Assets.AssetsDirectory, scripts, _folder);
        var entries = _folder.InScripts ? ScriptEntries(scripts!) : AssetEntries();
        var counts = (context.Session.Assets.Assets.Count, context.Session.Assets.Diagnostics.Count);
        if (counts != _counts)
        {
            _counts = counts;
            ShowPath(scripts);
        }

        if (!entries.SequenceEqual(_entries))
        {
            _entries = entries;
            _syncing = true;
            _list.ItemsSource = entries;
            _syncing = false;
            ShowPath(scripts);
        }

        _empty.Text = _folder.InScripts ? "Empty folder. Create a C# component from the Script Editor." : "Empty folder. Right-click to create an asset.";
        _empty.IsVisible = entries.Length == 0;
        _syncing = true;
        var asset = context.Session.Selection.Asset;
        if (_plain is { } plain && (asset != _plainOver || !entries.Contains(plain)))
        {
            _plain = null;
        }

        _list.SelectedItem = _plain ?? entries.FirstOrDefault(e => e.Guid is { } guid && guid == asset);
        _syncing = false;
    }

    private ProjectEntry[] AssetEntries()
    {
        var assets = _editor.ShellContext.Session.Assets;
        var (folder, folders, files) = Actions.List(_folder.Relative);
        _folder = _folder with { Relative = folder };
        return
        [
            .. folders.Select(f => new ProjectEntry(f, ProjectActions.Combine(folder, f), IsFolder: true, InScripts: false)),
            .. files.Select(f =>
            {
                var path = ProjectActions.Combine(folder, f);
                var record = assets.TryGetGuid(path, out var guid) ? assets.Get(guid) : null;
                return new ProjectEntry(f, path, false, false, record is null ? null : guid, record?.Type,
                    record?.Status == AssetImportStatus.Failed ? string.Join('\n', record.Messages) : null);
            }),
        ];
    }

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

    /// <summary>The way to the folder shown, each part a button; then the counts (or the scripts project's place).</summary>
    private void ShowPath(string? scripts)
    {
        _path.Children.Clear();
        var parts = _folder.Relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
        _path.Children.Add(Crumb(_folder.InScripts ? "Scripts" : "Assets", ""));
        for (var i = 0; i < parts.Length; i++)
        {
            _path.Children.Add(new TextBlock { Text = "/", Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center });
            _path.Children.Add(Crumb(parts[i], string.Join('/', parts[..(i + 1)])));
        }

        var assets = _editor.ShellContext.Session.Assets;
        _path.Children.Add(new TextBlock
        {
            Text = _folder.InScripts ? $"   C# scripts project: {scripts}" : $"   {assets.Assets.Count} assets, {assets.Diagnostics.Count} problems",
            Foreground = ShellTheme.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
        });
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
    }

    private void Selected()
    {
        if (_syncing)
        {
            return;
        }

        if (_list.SelectedItem is ProjectEntry { Guid: { } guid })
        {
            _plain = null;
            _editor.ShellContext.Session.Selection.SelectAsset(guid);
        }
        else
        {
            (_plain, _plainOver) = (_list.SelectedItem as ProjectEntry, _editor.ShellContext.Session.Selection.Asset);
        }
    }

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || _list.SelectedItem is not ProjectEntry entry)
        {
            return;
        }

        if (e.Key == Avalonia.Input.Key.Enter)
        {
            Open(entry);
        }
        else if (e.Key == Avalonia.Input.Key.F2 && ProjectMenus.CanChange(entry))
        {
            _menus.Rename(entry);
        }
        else if (e.Key == Avalonia.Input.Key.Delete && ProjectMenus.CanChange(entry))
        {
            _menus.Delete(entry);
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void Open(ProjectEntry? entry)
    {
        if (entry?.IsFolder == true)
        {
            Navigate(_folder with { Relative = entry.Path });
        }
        else if (entry is { InScripts: true } && BlocksOf(entry) is { } blocks)
        {
            _editor.OpenBlocks(blocks);
        }
        else
        {
            entry?.Open(_editor.ShellContext);
        }
    }

    /// <summary>The object made of blocks that a file under Scripts/Blocks is about: its blocks, or the script they became.</summary>
    private string? BlocksOf(ProjectEntry entry)
    {
        const string Blocks = ".blocks.json";
        var name = entry.Name.EndsWith(Blocks, StringComparison.Ordinal) ? entry.Name[..^Blocks.Length] : Path.GetFileNameWithoutExtension(entry.Name);
        return entry.Path.Replace('\\', '/').StartsWith("Blocks/", StringComparison.Ordinal) && Build.Blocks.BlockPage.Names(_editor.ShellContext.Session.Project).Contains(name) ? name : null;
    }

    /// <summary>The entry under the pointer, by hit test: the pressed row keeps the pointer during a drag.</summary>
    private ProjectEntry? EntryAt(RoutedEventArgs e) =>
        e is PointerEventArgs pointer
            ? (_list.InputHitTest(pointer.GetPosition(_list)) as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as ProjectEntry
            : (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as ProjectEntry;

    /// <summary>An Assets folder to drop on: a folder row of the list, a folder of the tree, or the list's background (the folder shown).</summary>
    private string? FolderAt(PointerEventArgs e)
    {
        if (_tree.AssetsFolderAt(e) is { } folder)
        {
            return folder;
        }

        var inList = new Rect(_list.Bounds.Size).Contains(e.GetPosition(_list));
        return !inList || _folder.InScripts ? null : EntryAt(e) is { } entry ? entry.IsFolder ? entry.Path : _folder.Relative : _folder.Relative;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Borealise.Engine.Editor.Panels;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>A folder of the tree: in Assets or in the scripts project, relative to its root ("" for the root).</summary>
internal sealed record FolderKey(bool InScripts, string Relative);

/// <summary>
/// The Project view's folder tree: Assets with its folders, then the C# scripts project (without build output). It is
/// rebuilt only when the folders change; what was collapsed stays collapsed. Picking a folder shows it in the list.
/// </summary>
internal sealed class FolderTree : TreeView
{
    private readonly HashSet<FolderKey> _collapsed = [];
    private string _signature = "";
    private bool _building;

    public FolderTree() => SelectionChanged += (_, _) =>
    {
        if (!_building && SelectedItem is TreeViewItem { Tag: FolderKey key })
        {
            Picked?.Invoke(key);
        }
    };

    protected override Type StyleKeyOverride => typeof(TreeView);

    public event Action<FolderKey>? Picked;

    /// <summary>Rebuilds the tree when the folders under the roots changed, and marks <paramref name="current"/>.</summary>
    public void Show(string assets, string? scripts, FolderKey current)
    {
        var folders = Folders(assets, false).Concat(scripts is null ? [] : Folders(scripts, true)).ToList();
        var signature = string.Join('|', folders.Select(f => $"{f.InScripts}:{f.Relative}"));
        _building = true;
        if (signature != _signature)
        {
            _signature = signature;
            var items = new List<TreeViewItem> { Node(assets, new FolderKey(false, ""), "Assets") };
            if (scripts is not null)
            {
                items.Add(Node(scripts, new FolderKey(true, ""), "Scripts"));
            }

            ItemsSource = items;
        }

        SelectedItem = ItemsSource?.Cast<TreeViewItem>().SelectMany(Flatten).FirstOrDefault(i => Equals(i.Tag, current));
        _building = false;
    }

    /// <summary>The folder at a point of the tree, for drops; null over nothing.</summary>
    public FolderKey? FolderAt(Avalonia.Point at) =>
        (this.InputHitTest(at) as Avalonia.Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag as FolderKey;

    /// <summary>Marks the folder something would be dropped into; null: none.</summary>
    public void Light(FolderKey? folder)
    {
        if (folder == _lit)
        {
            return;
        }

        _lit = folder;
        foreach (var item in ItemsSource?.Cast<TreeViewItem>().SelectMany(Flatten) ?? [])
        {
            if (item.Header is Panel header)
            {
                header.Background = folder is not null && Equals(item.Tag, folder) ? ShellTheme.AccentSoft : null;
            }
        }
    }

    private FolderKey? _lit;

    private static IEnumerable<FolderKey> Folders(string root, bool scripts) =>
        Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
            .Where(d => !scripts || !Path.GetRelativePath(root, d).Split(Path.DirectorySeparatorChar).Any(p => ProjectActions.IsBuildOutput(p)))
            .Select(d => new FolderKey(scripts, Path.GetRelativePath(root, d).Replace('\\', '/')))
            .Order(Comparer<FolderKey>.Create((a, b) => string.Compare(a.Relative, b.Relative, StringComparison.OrdinalIgnoreCase)));

    private void Remember(Avalonia.Interactivity.RoutedEventArgs e, TreeViewItem item, FolderKey key, bool collapsed)
    {
        if (e.Source != item)
        {
            return; // the events bubble up from child folders
        }

        if (collapsed)
        {
            _collapsed.Add(key);
        }
        else
        {
            _collapsed.Remove(key);
        }
    }

    private static IEnumerable<TreeViewItem> Flatten(TreeViewItem item) => [item, .. item.Items.OfType<TreeViewItem>().SelectMany(Flatten)];

    private TreeViewItem Node(string full, FolderKey key, string name)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.AddRange([
            new TextBlock { Text = key is { InScripts: true, Relative: "" } ? Icons.FileCode : Icons.Folder, FontFamily = ShellTheme.IconFont, FontSize = 13, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
        ]);
        if (key is { InScripts: true, Relative: "" })
        {
            ToolTip.SetTip(header, "The game's C# code (the scripts project), outside Assets");
        }

        var item = new TreeViewItem { Header = header, Tag = key, IsExpanded = !_collapsed.Contains(key), MinHeight = 22, Padding = new Avalonia.Thickness(0) };
        item.Expanded += (_, e) => Remember(e, item, key, collapsed: false);
        item.Collapsed += (_, e) => Remember(e, item, key, collapsed: true);
        foreach (var child in Directory.GetDirectories(full).Where(d => !key.InScripts || !ProjectActions.IsBuildOutput(d)).Order(StringComparer.OrdinalIgnoreCase))
        {
            var childName = Path.GetFileName(child);
            item.Items.Add(Node(child, key with { Relative = ProjectActions.Combine(key.Relative, childName) }, childName));
        }

        return item;
    }
}

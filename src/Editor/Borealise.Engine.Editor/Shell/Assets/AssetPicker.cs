// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// The list an <see cref="AssetField"/> opens: every asset it takes, as tiles with pictures, and None. The search has the keyboard at
/// once; the arrows move the mark, Enter or a click takes the file, Escape closes.
/// </summary>
internal static class AssetPicker
{
    public static void Open(Control at, EditorApp editor, AssetWish wish, AssetRef current, Action<AssetRef> take)
    {
        var assets = editor.ShellContext.Session.Assets;
        var all = new List<(ProjectEntry Entry, AssetRef Value)>();
        if (wish.None is { } none)
        {
            all.Add((new ProjectEntry(none, "", IsFolder: false, InScripts: false), AssetRef.None));
        }

        foreach (var asset in assets.Assets.Where(wish.Fits).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Path, StringComparer.OrdinalIgnoreCase))
        {
            if (wish.Meshes && asset.Type == AssetTypes.Model)
            {
                all.AddRange(editor.ShellMeshes(asset).Select(mesh => (Entry(asset, $"{asset.Name} / {mesh}", Runtime.ModelCache.MeshSubAssetPrefix + mesh), new AssetRef(asset.Guid, Runtime.ModelCache.MeshSubAssetPrefix + mesh))));
            }
            else
            {
                all.Add((Entry(asset, asset.Name, null), new AssetRef(asset.Guid)));
                if (wish.Cuts)
                {
                    all.AddRange(editor.ShellCuts(asset).Select(cut => ProjectEntry.Of(asset, cut)).Select(entry => (entry, entry.Asset)));
                }
            }
        }

        var search = new TextBox { PlaceholderText = "Search", FontSize = 12, MinHeight = 26 };
        var grid = new TileGrid(editor.ShellThumbnails) { Size = 64, ShowsFolders = true };
        var empty = new TextBlock { Text = $"The project has no such file. This needs {wish.What}.", Foreground = ShellTheme.Muted, FontSize = 12, Margin = new Thickness(8), TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false, IsHitTestVisible = false };
        var panel = new DockPanel { Width = 420, Height = 340 };
        DockPanel.SetDock(search, Dock.Top);
        panel.Children.AddRange([search, new Panel { Margin = new Thickness(0, 6, 0, 0), Children = { grid.View, empty } }]);
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedRight, ShowMode = FlyoutShowMode.Standard };
        var going = false;

        void Find()
        {
            var text = search.Text ?? "";
            grid.Entries = [.. all.Select(a => a.Entry).Where(e => AssetKind.Matches(e.Name, text))];
            empty.IsVisible = grid.Entries.Count == 0 || (all.Count <= 1 && wish.None is not null && text.Length == 0);
            empty.Margin = new Thickness(8, grid.Entries.Count == 0 ? 8 : 130, 8, 8);
            if (grid.Picked.Count == 0 && grid.Entries.Count > 0)
            {
                grid.Show(grid.Entries[0].Key);
            }
        }

        void Take(ProjectEntry entry)
        {
            flyout.Hide();
            take(all.First(a => a.Entry.Key == entry.Key).Value);
        }

        search.TextChanged += (_, _) =>
        {
            grid.Picked.Clear(); // the first one found is marked, for Enter
            Find();
        };
        panel.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            var typed = search.IsKeyboardFocusWithin && !string.IsNullOrEmpty(search.Text) && e.Key is Avalonia.Input.Key.Left or Avalonia.Input.Key.Right or Avalonia.Input.Key.Home or Avalonia.Input.Key.End; // those are for the text
            going = true;
            e.Handled = !typed && grid.Go(e.Key, range: false);
            going = false;
            if (e.Key == Avalonia.Input.Key.Enter && grid.Current is { } marked)
            {
                e.Handled = true;
                Take(marked);
            }
        }, RoutingStrategies.Tunnel);
        grid.Chosen += () =>
        {
            if (!going && grid.Current is { } clicked)
            {
                Take(clicked);
            }
        };
        flyout.Opened += (_, _) =>
        {
            Find();
            if (all.FirstOrDefault(a => a.Value == current).Entry is { } now)
            {
                grid.Show(now.Key);
                grid.Reveal(now.Key);
            }

            search.Focus();
        };
        flyout.ShowAt(at);
    }

    private static ProjectEntry Entry(AssetRecord asset, string name, string? part) =>
        new(name, asset.Path, IsFolder: false, InScripts: false, asset.Guid, asset.Type, Hash: asset.SourceHash, Part: part);
}

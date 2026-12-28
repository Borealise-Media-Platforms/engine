// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// A line of the Project view's list: a folder, an asset (with its type, and why its import failed) or a file of the C#
/// scripts project. <see cref="Path"/> is relative to Assets, or the full path in the scripts project.
/// </summary>
internal sealed record ProjectEntry(string Name, string Path, bool IsFolder, bool InScripts, Guid? Guid = null, string? Type = null, string? Problems = null)
{
    /// <summary>The row shown for an entry: its icon (a texture's own image) and name, red when its import failed.</summary>
    public static Control Row(ProjectEntry? entry, Func<string, Bitmap?> thumbnail)
    {
        ArgumentNullException.ThrowIfNull(thumbnail);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Background = Brushes.Transparent };
        if (entry is null)
        {
            return row; // a container being recycled
        }

        if (entry.Type == AssetTypes.Texture && thumbnail(entry.Path) is { } image)
        {
            row.Children.Add(new Image { Source = image, Width = 16, Height = 16 });
        }
        else
        {
            row.Children.Add(new TextBlock { Text = entry.Icon, FontFamily = ShellTheme.IconFont, FontSize = 13, Width = 16, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center });
        }

        row.Children.Add(new TextBlock { Text = entry.Name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = entry.Problems is null ? ShellTheme.Text : ShellTheme.Error });
        ToolTip.SetTip(row, entry.Problems ?? entry.Type ?? (entry.IsFolder || entry.InScripts ? null : "Not imported"));
        return row;
    }

    public string Icon => IsFolder ? Icons.Folder
        : InScripts ? System.IO.Path.GetExtension(Name).ToLowerInvariant() switch
        {
            ".cs" => Icons.FileCode,
            ".csproj" or ".sln" or ".slnx" => Icons.FileCog,
            ".json" => Icons.FileJson,
            _ => Icons.File,
        }
        : Panels.ProjectPanel.AssetIcon(Type);

    /// <summary>Text assets the Script Editor opens (and the external editor, from the menu).</summary>
    public bool IsText => InScripts || Type is AssetTypes.Script or AssetTypes.Text or AssetTypes.Json or AssetTypes.Shader or AssetTypes.Web;

    /// <summary>Opens a file where it is edited: scenes, UI layouts, animators, terrains, text in the Script Editor.</summary>
    public void Open(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (InScripts)
        {
            context.OpenScriptRequest = Path; // the Script Editor, or the external editor (Edit > Preferences)
            return;
        }

        if (Guid is not { } guid)
        {
            return;
        }

        var full = context.Session.Assets.FullPath(guid);
        switch (Type)
        {
            case AssetTypes.Scene: context.OpenSceneRequest = Path; break;
            case AssetTypes.UILayout: context.OpenUILayoutRequest = full; break;
            case AssetTypes.TileSet: context.OpenTileSetRequest = full; break;
            case AssetTypes.Animation: context.OpenSpriteAnimationRequest = full; break;
            case AssetTypes.AnimatorController: context.OpenAnimatorRequest = full; break;
            case AssetTypes.Text when File.Exists(full) && new FileInfo(full).Length < 1 << 20 && Conversation.IsConversation(File.ReadAllText(full)):
                context.OpenConversationRequest = guid;
                break;
            case AssetTypes.Terrain: context.OpenTerrainRequest = guid; break;
            case AssetTypes.Script or AssetTypes.Text or AssetTypes.Json or AssetTypes.Shader or AssetTypes.Material:
                context.OpenScriptRequest = full;
                break;
        }
    }
}

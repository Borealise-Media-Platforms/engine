// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// A selected asset in Properties, as the ImGui Inspector had it: name, path, type and import status with its messages
/// and facts, then by type a texture's image and import settings, or Open / Instantiate / Edit, and what it references
/// and what references it (click to select). Materials and models, whose previews the engine draws, keep their editors
/// in the ImGui Inspector.
/// </summary>
internal sealed class AssetView : StackPanel
{
    private readonly EditorApp _editor;
    private (Guid Guid, string? Path, AssetImportStatus Status, int Messages) _shown;
    private MaterialEditor? _material;
    private ModelEditor? _model;

    public AssetView(EditorApp editor) => (_editor, Spacing, Margin) = (editor, 4, new Thickness(10, 8));

    private EditorContext Context => _editor.ShellContext;

    /// <summary>Rebuilds when another asset is selected, or it was renamed or imported.</summary>
    public void Show(Guid guid)
    {
        var record = Context.Session.Assets.Get(guid);
        var shown = (guid, record?.Path, record?.Status ?? AssetImportStatus.Failed, record?.Messages.Count ?? -1);
        if (shown != _shown)
        {
            _shown = shown;
            Build(guid, record);
        }

        _material?.Refresh();
        _model?.Refresh();
    }

    private void Build(Guid guid, AssetRecord? record)
    {
        Children.Clear();
        (_material, _model) = (null, null);
        if (record is null)
        {
            Children.Add(Note("The selected asset no longer exists."));
            return;
        }

        var assets = Context.Session.Assets;
        Children.AddRange([
            new TextBlock { Text = record.Name, FontSize = 14, FontWeight = Avalonia.Media.FontWeight.SemiBold },
            Note(record.Path),
            Note($"{record.Type} - guid {record.Guid}"),
            new TextBlock
            {
                Text = record.Status == AssetImportStatus.Importing ? "Importing in the background..." : record.Status.ToString(),
                FontSize = 12,
                Foreground = record.Status switch { AssetImportStatus.Failed => ShellTheme.Error, AssetImportStatus.Importing => ShellTheme.Warning, _ => ShellTheme.Success },
            },
            .. record.Messages.Select(m => new TextBlock { Text = m, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap }),
            .. record.Properties.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => Note($"{p.Key}: {p.Value}")),
        ]);

        if (record.Type == AssetTypes.Texture)
        {
            if (Image(assets.FullPath(guid)) is { } image)
            {
                Children.Add(image);
            }

            var cuts = assets.GetTextureSettings(guid).Sprites.Count;
            Children.Add(Button(cuts > 0 ? $"Edit its {Services.Words.Count(cuts, "cut")}" : "Cut into sprites", () => Context.OpenSpriteCutsRequest = assets.FullPath(guid)));
            Children.Add(Button("Make a sprite animation", () => new Panels.ProjectActions(Context).CreateSpriteAnimation((Path.GetDirectoryName(record.Path) ?? "").Replace('\\', '/'), guid)));
            Children.Add(new TextureSettingsEditor(Context, record));
        }
        else if (record.Type == AssetTypes.Prefab)
        {
            Children.Add(Button("Instantiate in scene", () => Context.InstantiatePrefab(guid, null)));
        }
        else if (record.Type == AssetTypes.Scene)
        {
            Children.Add(Button("Open scene", () => Context.OpenSceneRequest = record.Path));
        }
        else if (record.Type == AssetTypes.UILayout)
        {
            Children.Add(Button("Edit in UI Editor", () => Context.OpenUILayoutRequest = assets.FullPath(guid)));
        }
        else if (record.Type == AssetTypes.AnimatorController)
        {
            Children.Add(Button("Edit in Animator", () => Context.OpenAnimatorRequest = assets.FullPath(guid)));
        }
        else if (record.Type == AssetTypes.Animation)
        {
            Children.Add(Button("Edit in Sprite Animation", () => Context.OpenSpriteAnimationRequest = assets.FullPath(guid)));
        }
        else if (record.Type == AssetTypes.TileSet)
        {
            Children.Add(Button("Edit in Tile Set", () => Context.OpenTileSetRequest = assets.FullPath(guid)));
        }
        else if (record.Type == AssetTypes.CameraPicture)
        {
            Children.Add(new CameraPictureEditor(Context, record));
        }
        else if (record.Type == AssetTypes.Script)
        {
            Children.Add(Button("Edit in Script Editor", () => Context.OpenScriptInternallyRequest = assets.FullPath(guid)));
        }
        else if (record.Type == AssetTypes.Material)
        {
            Children.Add(_material = new MaterialEditor(_editor, _editor.ShellAssetEditors.Material, guid));
        }
        else if (record.Type == AssetTypes.Model)
        {
            Children.Add(_model = new ModelEditor(_editor, _editor.ShellAssetEditors.Model, guid));
        }

        References("References", record.Dependencies.Select(assets.Get));
        References("Referenced by", assets.GetDependents(guid));
    }

    private void References(string title, IEnumerable<AssetRecord?> records)
    {
        var list = records.ToList();
        if (list.Count == 0)
        {
            return;
        }

        var body = new StackPanel();
        foreach (var record in list)
        {
            if (record is null)
            {
                body.Children.Add(new TextBlock { Text = "(missing asset)", FontSize = 12, Foreground = ShellTheme.Error });
                continue;
            }

            var link = new Button { Content = record.Path, FontSize = 12, Background = Avalonia.Media.Brushes.Transparent, Padding = new Thickness(4, 1), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
            link.Click += (_, _) => Context.Session.Selection.SelectAsset(record.Guid);
            body.Children.Add(link);
        }

        Children.Add(new Expander { Header = $"{title} ({list.Count})", Content = body, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0) });
    }

    /// <summary>The texture's file as an image, at most 256 wide; null for formats the shell cannot decode.</summary>
    private static Image? Image(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var bitmap = new Bitmap(stream);
            var image = new Image { Source = bitmap, MaxWidth = Math.Min(256, bitmap.PixelSize.Width * 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4) };
            Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null; // SVG and the like: the import settings still apply
        }
    }

    internal static TextBlock Note(string text) =>
        new() { Text = text, FontSize = 12, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    internal static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 3), Margin = new Thickness(0, 4, 0, 0) };
        button.Click += (_, _) => click();
        return button;
    }
}

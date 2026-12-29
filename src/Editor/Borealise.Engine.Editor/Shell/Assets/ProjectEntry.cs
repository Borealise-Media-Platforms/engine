// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// A file of the Project view: a folder, an asset (with its type, and why its import failed) or a file of the C#
/// scripts project. <see cref="Path"/> is relative to Assets, or the full path in the scripts project.
/// </summary>
/// <param name="Hash">The content, as the asset database knows it: with a new one the tile is drawn again.</param>
/// <param name="Part">The part of the asset it stands for, as references name it: a cut of a picture (<c>sprite/...</c>), in a picker a mesh of a model.</param>
/// <param name="Place">Where the cut is in its picture.</param>
/// <param name="Cuts">How many cuts a picture has.</param>
/// <param name="Unfolded">Whether they are shown after it.</param>
internal sealed record ProjectEntry(string Name, string Path, bool IsFolder, bool InScripts, Guid? Guid = null, string? Type = null, string? Problems = null, string? Hash = null, string? Part = null, Mathematics.Rect? Place = null, int Cuts = 0, bool Unfolded = false)
{
    /// <summary>What tells it from every other entry.</summary>
    public string Key => $"{(InScripts ? "s" : "a")}:{Path}{(Part is null ? "" : "#" + Part)}";

    public string Tip => Problems is { } problems ? $"{Path}\n{problems}" : Place is { } place ? $"{Name}\n{Path}\n{place.Width:0.#} x {place.Height:0.#}" : $"{(InScripts ? Name : Path)}{(Type is { } type ? $"\n{type}" : IsFolder || InScripts || Path.Length == 0 ? "" : "\nNot imported")}";

    /// <summary>The asset, or its part, as a reference.</summary>
    public AssetRef Asset => Guid is { } guid ? new AssetRef(guid, Part) : AssetRef.None;

    /// <summary>A cut as an entry of its own.</summary>
    public static ProjectEntry Of(AssetRecord picture, SpriteCut cut) =>
        new(cut.Name, picture.Path, IsFolder: false, InScripts: false, picture.Guid, picture.Type, Hash: picture.SourceHash, Part: cut.SubAsset, Place: cut.Rect);

    public string Icon => IsFolder ? Icons.Folder
        : InScripts ? System.IO.Path.GetExtension(Name).ToLowerInvariant() switch
        {
            ".cs" => Icons.FileCode,
            ".csproj" or ".sln" or ".slnx" => Icons.FileCog,
            ".json" => Icons.FileJson,
            _ => Icons.File,
        }
        : Path.Length == 0 ? Icons.X // None, in a picker
        : Panels.ProjectPanel.AssetIcon(Type);

    /// <summary>Text assets the Script Editor opens (and the external editor, from the menu).</summary>
    public bool IsText => InScripts || Type is AssetTypes.Script or AssetTypes.Text or AssetTypes.Json or AssetTypes.Shader or AssetTypes.Web;

    /// <summary>Opens a file where it is edited: scenes, prefabs by themselves, UI layouts, animators, terrains, pictures in the Sprite Cutter, text in the Script Editor.</summary>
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
            case AssetTypes.Prefab: context.OpenPrefabRequest = guid; break;
            case AssetTypes.UILayout: context.OpenUILayoutRequest = full; break;
            case AssetTypes.Texture: context.OpenSpriteCutsRequest = (full, Part); break;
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

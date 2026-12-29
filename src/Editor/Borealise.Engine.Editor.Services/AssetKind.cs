// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

/// <summary>A kind of files to look for: its name and the asset types in it.</summary>
public sealed record AssetKind(string Name, params string[] Types)
{
    /// <summary>What the Project panel can be narrowed to. The first is everything.</summary>
    public static IReadOnlyList<AssetKind> All { get; } =
    [
        new("All kinds"),
        new("Pictures", AssetTypes.Texture, AssetTypes.CameraPicture),
        new("Animations", AssetTypes.Animation, AssetTypes.AnimatorController),
        new("Tile sets", AssetTypes.TileSet),
        new("Scenes", AssetTypes.Scene),
        new("Prefabs", AssetTypes.Prefab),
        new("UI layouts", AssetTypes.UILayout),
        new("Sounds", AssetTypes.Audio),
        new("Fonts", AssetTypes.Font),
        new("Scripts", AssetTypes.Script, AssetTypes.CilAssembly, CSharp),
        new("Text and data", AssetTypes.Text, AssetTypes.Json, AssetTypes.Web),
        new("Materials", AssetTypes.Material, AssetTypes.Shader),
        new("Particles", AssetTypes.ParticleSystem),
        new("Models", AssetTypes.Model, AssetTypes.Terrain),
    ];

    /// <summary>What a file of the C# scripts project counts as; it is no asset.</summary>
    public const string CSharp = "CSharp";

    public bool Has(string? type) => Types.Length == 0 || (type is not null && Types.Contains(type));

    /// <summary>Whether a file's name has every word of <paramref name="text"/> in it, in any order.</summary>
    public static bool Matches(string name, string text)
    {
        ArgumentNullException.ThrowIfNull(name);
        return text is null || text.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>An asset type in plain words: "a picture", "a sound".</summary>
    public static string Say(string? type) => type switch
    {
        AssetTypes.Texture or AssetTypes.CameraPicture => "a picture",
        AssetTypes.Animation => "an animation",
        AssetTypes.AnimatorController => "an animator",
        AssetTypes.TileSet => "a tile set",
        AssetTypes.Scene => "a scene",
        AssetTypes.Prefab => "a prefab",
        AssetTypes.UILayout => "a UI layout",
        AssetTypes.Audio => "a sound",
        AssetTypes.Font => "a font",
        AssetTypes.Script => "a script",
        AssetTypes.Text => "a text file",
        AssetTypes.Json => "a JSON file",
        AssetTypes.Material => "a material",
        AssetTypes.Shader => "a shader",
        AssetTypes.ParticleSystem => "a particle system",
        AssetTypes.Model => "a model",
        AssetTypes.Terrain => "a terrain",
        AssetTypes.Web => "a web page file",
        _ => "another kind of file",
    };
}

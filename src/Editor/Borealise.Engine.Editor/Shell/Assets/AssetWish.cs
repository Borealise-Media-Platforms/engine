// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>What an asset field takes.</summary>
/// <param name="What">In plain words: "a picture".</param>
/// <param name="Fits">Whether an asset is one.</param>
/// <param name="None">How the empty choice is called; null: the field cannot be empty.</param>
/// <param name="Meshes">A model stands for its meshes, of which one is taken; off: for the whole model.</param>
/// <param name="Cuts">Pictures cut out of a texture can be taken too, not only whole ones.</param>
internal sealed record AssetWish(string What, Func<AssetRecord, bool> Fits, string? None = "None", bool Meshes = false, bool Cuts = false)
{
    public static AssetWish Of(string type, string? none = "None") => new(AssetKind.Say(type), a => AssetTypes.Fits(a.Type, type), none);

    public static AssetWish For(InspectableMember member) => member.Kind == MemberKind.AssetPath
        ? new(member.AssetExtensions is { Count: > 0 } endings ? $"a file: {string.Join(", ", endings)}" : "a file", a => member.AcceptsAsset(a.Path))
        : new(member.AssetType is { } type ? AssetKind.Say(type) : "a file", a => member.AcceptsAssetType(a.Type), Meshes: true, Cuts: member.TakesCuts);
}

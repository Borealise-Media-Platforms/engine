// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Diagnostics.CodeAnalysis;

namespace Borealise.Engine.Serialization;

/// <summary>Resolves persistent asset identities. Implemented by the asset database; used by loaders and migrations.</summary>
public interface IAssetLookup
{
    /// <param name="relativePath">Path relative to the Assets folder, forward slashes.</param>
    bool TryGetGuid(string relativePath, out Guid guid);

    bool TryGetPath(Guid guid, [NotNullWhen(true)] out string? relativePath);

    /// <summary>Asset type name (see <see cref="AssetTypes"/>), or null for unknown assets.</summary>
    string? GetAssetType(Guid guid);
}

/// <summary>Asset type names produced by importers and requested by <c>[AssetType]</c> members.</summary>
public static class AssetTypes
{
    public const string Texture = "Texture";
    public const string Scene = "Scene";
    public const string Prefab = "Prefab";
    public const string Audio = "Audio";
    public const string Font = "Font";
    public const string Shader = "Shader";
    public const string Script = "Script";
    public const string Json = "Json";
    public const string Animation = "Animation";
    public const string Material = "Material";
    public const string Text = "Text";

    /// <summary>A 3D model (FBX, glTF, GLB); its processed form is the <c>model</c> artifact.</summary>
    public const string Model = "Model";

    /// <summary>A saved UI tree (<c>.brlsui</c>).</summary>
    public const string UILayout = "UILayout";

    /// <summary>A state machine of clips (<c>.brlsanimator</c>), played by <c>SpriteAnimatorController</c> and <c>ModelAnimatorController</c>.</summary>
    public const string AnimatorController = "AnimatorController";

    /// <summary>A terrain world (<c>.brlsterrain</c>: TerrainHeaven project JSON), drawn by <c>WorldTerrain</c>.</summary>
    public const string Terrain = "Terrain";

    /// <summary>A sheet of tiles with their shapes and tags (<c>.brlstiles</c>).</summary>
    public const string TileSet = "TileSet";

    /// <summary>A picture a camera draws into (<c>.brlsview</c>); it goes wherever a <see cref="Texture"/> does.</summary>
    public const string CameraPicture = "CameraPicture";

    /// <summary>Whether an asset of this type may be put where <paramref name="wanted"/> is asked for.</summary>
    public static bool Fits(string? type, string wanted) => type == wanted || (type == CameraPicture && wanted == Texture);

    /// <summary>A particle system (<c>.brlsparticle</c>).</summary>
    public const string ParticleSystem = "ParticleSystem";

    /// <summary>
    /// A sandboxed C# assembly (<c>.cilasm</c>): IL that <c>Borealise.Engine.Scripting.Cil</c> interprets, never loaded by the
    /// runtime. It is code, so no bundle policy allows it unless the game names it and checks the assembly itself.
    /// </summary>
    public const string CilAssembly = "CilAssembly";

    /// <summary>A web page file (<c>.html</c>, <c>.css</c>, <c>.js</c>) loaded by embedded browsers through <c>brls://game/</c>.</summary>
    public const string Web = "Web";
    public const string Unknown = "Unknown";
}

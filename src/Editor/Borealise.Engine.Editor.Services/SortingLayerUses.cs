// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using System.Text.RegularExpressions;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

/// <summary>What of the project is on a layer for drawing.</summary>
public static class SortingLayerUses
{
    /// <summary>The scenes, prefabs and particle systems with something on it (or a light that names it), and how many times. The open scene as it is now.</summary>
    /// <exception cref="IOException">A file cannot be read.</exception>
    public static IReadOnlyList<(string File, int Count)> Find(EditorSession session, int layer)
    {
        ArgumentNullException.ThrowIfNull(session);
        var named = new Regex($"Layer\"\\s*:\\s*{layer.ToString(CultureInfo.InvariantCulture)}\\b", RegexOptions.IgnoreCase); // the numbers are drawn at random, nothing else has them
        var open = session.ScenePath;
        return [.. session.Assets.Assets
            .Where(a => a.Path != open && session.Assets.GetAssetType(a.Guid) is AssetTypes.Scene or AssetTypes.Prefab or AssetTypes.ParticleSystem)
            .Select(a => (File: a.Path, Text: File.ReadAllText(session.Assets.FullPath(a.Guid))))
            .Prepend((File: open ?? "The open scene", Text: session.History.Snapshot))
            .Select(f => (f.File, named.Count(f.Text))).Where(f => f.Item2 > 0)];
    }
}

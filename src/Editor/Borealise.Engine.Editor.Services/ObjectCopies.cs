// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;

namespace Borealise.Engine.Editor.Services;

/// <summary>Copies of GameObjects with everything below them, as a prefab's text: for copy, paste and duplicate.</summary>
public static class ObjectCopies
{
    /// <summary>Puts a copy beside <paramref name="beside"/> (null: at the top of the scene), under a name no sibling has.</summary>
    /// <param name="copied">What <see cref="Scenes.SceneSerializer.SerializePrefab"/> wrote of the original.</param>
    public static GameObject Paste(EditorSession session, Scene scene, string copied, GameObject? beside)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scene);
        var parent = beside is { IsDestroyed: false } ? beside.Transform.Parent : null;
        var taken = scene.GameObjects.Where(o => !o.IsDestroyed && ReferenceEquals(o.Transform.Parent, parent)).Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        var copy = session.Serializer.InstantiatePrefab(PrefabLinks.ForCopying(copied), scene, parent, "<copy>").Root;
        copy.Name = NextName(copy.Name, taken);
        return copy;
    }

    /// <summary>The name with the next free number: "Coin", "Coin 1", "Coin 2"; a copy of "Coin 2" is "Coin 3", not "Coin 2 1".</summary>
    public static string NextName(string name, IReadOnlySet<string> taken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(taken);
        if (!taken.Contains(name))
        {
            return name;
        }

        var space = name.LastIndexOf(' ');
        var numbered = space > 0 && int.TryParse(name.AsSpan(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var stem = numbered > 0 ? name[..space] : name;
        for (var next = numbered + 1; ; next++)
        {
            var candidate = string.Create(CultureInfo.InvariantCulture, $"{stem} {next}");
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}

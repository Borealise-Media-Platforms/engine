// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.UI;

/// <summary>
/// The project's pictures by their names, for <c>[icon=coin]</c> in texts (<see cref="RichText"/>): the file's name without folder and ending. Of several with
/// one name the one in a folder called Icons is meant, else the first.
/// </summary>
public sealed class UIPictures(AssetDatabase assets)
{
    private Dictionary<string, AssetRef>? _byName;
    private int _count = -1;

    public AssetRef? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_byName is null || _count != assets.Assets.Count)
        {
            _count = assets.Assets.Count;
            _byName = new Dictionary<string, AssetRef>(StringComparer.OrdinalIgnoreCase);
            foreach (var picture in assets.Assets.Where(a => AssetTypes.Fits(a.Type, AssetTypes.Texture)).OrderBy(a => IsIcon(a.Path) ? 0 : 1).ThenBy(a => a.Path, StringComparer.Ordinal))
            {
                _byName.TryAdd(Path.GetFileNameWithoutExtension(picture.Path), new AssetRef(picture.Guid));
            }
        }

        return _byName.TryGetValue(name, out var found) ? found : null;
    }

    private static bool IsIcon(string path) => path.Split('/').SkipLast(1).Contains("Icons", StringComparer.OrdinalIgnoreCase);
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text;
using Borealise.Engine.Assets;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.UI;

/// <summary>Finds a game's looks: the asset called <see cref="UIThemeSet.FileName"/>.</summary>
public static class UIThemeFiles
{
    private static readonly GameLog Log = GameLog.For<UIThemeSet>();

    /// <summary>The looks of a game; none, after an error in the log, when the file is broken.</summary>
    public static UIThemeSet Load(AssetDatabase assets)
    {
        var themes = new UIThemeSet();
        if (Find(assets) is { } file)
        {
            try
            {
                themes.Load(Encoding.UTF8.GetString(assets.ReadAllBytes(file.Guid)), file.Path);
            }
            catch (Exception ex) when (ex is SerializationException or IOException)
            {
                Log.Error("The themes of the UI could not be loaded.", ex);
            }
        }

        return themes;
    }

    public static AssetRecord? Find(AssetDatabase assets)
    {
        ArgumentNullException.ThrowIfNull(assets);
        return assets.Assets.Where(a => Path.GetFileName(a.Path).Equals(UIThemeSet.FileName, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Path, StringComparer.Ordinal).FirstOrDefault();
    }
}

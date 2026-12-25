// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Text;
using Borealise.Engine.Assets;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Runtime;

/// <summary>Gives <see cref="Language"/> the game's translations: every asset called <c>Texts.csv</c>.</summary>
public static partial class GameLanguages
{
    public static void Load(AssetDatabase assets, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(assets);
        var tables = assets.Assets.Where(a => Path.GetFileName(a.Path).Equals(Language.FileName, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Path, StringComparer.Ordinal)
            .Select(a => (a.Path, Encoding.UTF8.GetString(assets.ReadAllBytes(a.Guid)))).ToList();
        foreach (var wrong in Language.Load(tables))
        {
            LogWrong(logger, wrong);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Translations: {Problem}")]
    private static partial void LogWrong(ILogger logger, string problem);
}

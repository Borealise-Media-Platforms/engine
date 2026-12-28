// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text.RegularExpressions;

namespace Borealise.Engine.Runtime;

/// <summary>How a phone may be held.</summary>
public enum AndroidOrientation
{
    /// <summary>On its side, either way round.</summary>
    Landscape,

    /// <summary>Upright, either way round where the phone allows it.</summary>
    Portrait,

    /// <summary>Every way: the screens have to fit them all.</summary>
    Any,
}

/// <summary>The game on Android (<c>"android"</c>, docs/build-system/android-export.md).</summary>
public sealed partial class AndroidSettings
{
    /// <summary>
    /// The app's name for Android, such as <c>com.mystudio.mygame</c>: an update has the same one, two different games never. Null makes one of
    /// the project's name (<c>com.brlsengine.&lt;name&gt;</c>).
    /// </summary>
    public string? ApplicationId { get; set; }

    /// <summary>How the game is held; null: games on the side, apps every way.</summary>
    public AndroidOrientation? Orientation { get; set; }

    /// <summary>Builds make an app bundle (.aab) beside the APK: the only thing Google Play takes.</summary>
    public bool GooglePlay { get; set; }

    /// <summary>Two or more parts with dots between, each a letter and then letters, digits or '_': what Android accepts.</summary>
    public static bool IsValidApplicationId(string id) => id.Length <= 200 && ApplicationIdPattern().IsMatch(id);

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+\z")]
    private static partial Regex ApplicationIdPattern();
}

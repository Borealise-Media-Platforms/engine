// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Input;

namespace Borealise.Engine.Editor.Shell.InputMaps;

/// <summary>The engine's key for one pressed in the shell, by where it is on the keyboard, as the game's window tells it.</summary>
internal static class ShellKeyNames
{
    public static Key Of(KeyEventArgs e)
    {
        var place = e.PhysicalKey.ToString();
        var name = place switch
        {
            "ArrowLeft" or "ArrowRight" or "ArrowUp" or "ArrowDown" => place["Arrow".Length..],
            "Quote" => nameof(Key.Apostrophe),
            "BracketLeft" => nameof(Key.LeftBracket),
            "BracketRight" => nameof(Key.RightBracket),
            "Backslash" => nameof(Key.BackSlash),
            "Backquote" => nameof(Key.GraveAccent),
            _ when place.StartsWith("Digit", StringComparison.Ordinal) => "Number" + place["Digit".Length..],
            _ => place,
        };
        return Enum.TryParse<Key>(name, out var key) && Enum.IsDefined(key) ? key : Key.Unknown;
    }
}

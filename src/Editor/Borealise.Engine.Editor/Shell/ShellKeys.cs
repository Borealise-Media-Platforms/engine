// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia.Input;
using EngineKey = Borealise.Engine.Key;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The shell's keys as the engine's. By physical position, as GLFW reports them, so shortcuts (Ctrl+Z, WASD) sit where
/// they do in the classic window whatever the keyboard layout; typed text comes separately.
/// </summary>
internal static class ShellKeys
{
    private static readonly Dictionary<PhysicalKey, EngineKey> Map = Build();

    public static EngineKey ToEngine(PhysicalKey key) => Map.GetValueOrDefault(key, EngineKey.Unknown);

    private static Dictionary<PhysicalKey, EngineKey> Build()
    {
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ArrowLeft"] = "Left", ["ArrowRight"] = "Right", ["ArrowUp"] = "Up", ["ArrowDown"] = "Down",
            ["Quote"] = "Apostrophe", ["BracketLeft"] = "LeftBracket", ["BracketRight"] = "RightBracket",
            ["Backslash"] = "BackSlash", ["Backquote"] = "GraveAccent", ["NumPadEnter"] = "Enter",
        };
        var map = new Dictionary<PhysicalKey, EngineKey>();
        foreach (var key in Enum.GetValues<PhysicalKey>())
        {
            var name = key.ToString();
            name = renamed.GetValueOrDefault(name, name.StartsWith("Digit", StringComparison.Ordinal) ? "Number" + name[5..] : name);
            if (Enum.TryParse<EngineKey>(name, out var engine) && engine != EngineKey.Unknown)
            {
                map[key] = engine;
            }
        }

        return map;
    }
}

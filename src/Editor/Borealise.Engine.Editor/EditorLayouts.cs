// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using SysVector2 = System.Numerics.Vector2;

namespace Borealise.Engine.Editor;

/// <summary>The built-in window arrangements of the Layout menu (Unity's Default, 2 by 3, Tall and Wide).</summary>
internal enum EditorLayout
{
    Default,
    TwoByThree,
    Tall,
    Wide,
}

/// <summary>
/// Window layouts: the built-in arrangements, docked from scratch, and layouts the user saved, stored as ImGui ini
/// files in the project's <c>Library/Editor/Layouts</c> folder (per user, like the current layout).
/// </summary>
internal static class EditorLayouts
{
    public static readonly (EditorLayout Kind, string Name)[] BuiltIn =
    [
        (EditorLayout.Default, "Default"),
        (EditorLayout.TwoByThree, "2 by 3"),
        (EditorLayout.Tall, "Tall"),
        (EditorLayout.Wide, "Wide"),
    ];

    private static readonly string[] BottomTabs = ["Project", "Console", "Profiler", "Mixer", "Script Debugger"];
    private static readonly string[] CenterTabs = ["Game", "Script Editor", "UI Editor", "Scene"];

    /// <param name="shown">Whether a window is drawn by ImGui; the shell shows some itself, and no room is made for those.</param>
    public static void Build(EditorLayout layout, uint dockId, SysVector2 size, Func<string, bool>? shown = null)
    {
        shown ??= _ => true;
        string[] Keep(params string[] windows) => [.. windows.Where(shown)];
        var (tree, inspector, tabs, center) = (Keep("Hierarchy"), Keep("Inspector"), Keep(BottomTabs), Keep(CenterTabs));
        DockBuilder.RemoveNode(dockId);
        _ = DockBuilder.AddNode(dockId, DockBuilder.DockSpaceFlag);
        DockBuilder.SetNodeSize(dockId, size);
        uint rest;
        switch (layout)
        {
            case EditorLayout.TwoByThree:
                // Scene over Game on the left; Hierarchy, Project and Inspector as columns on the right.
                string[][] columns = [.. new[] { inspector, tabs, tree }.Where(c => c.Length > 0)];
                rest = dockId;
                if (columns.Length > 0)
                {
                    DockBuilder.SplitNode(dockId, DockBuilder.Direction.Right, 0.55f, out var right, out rest);
                    for (var i = 0; i < columns.Length; i++)
                    {
                        right = i == columns.Length - 1 ? Fill(right, columns[i]) : Side(right, DockBuilder.Direction.Right, 1f / (columns.Length - i), columns[i]);
                    }
                }

                DockBuilder.SplitNode(rest, DockBuilder.Direction.Down, 0.5f, out var game, out var scene);
                Dock(game, Keep("Game", "Script Editor", "UI Editor"));
                Dock(scene, Keep("Scene"));
                break;
            case EditorLayout.Tall:
                // Tall side columns: Hierarchy over Project on the left, Inspector on the right, the views between.
                rest = dockId;
                if (tree.Length + tabs.Length > 0)
                {
                    DockBuilder.SplitNode(dockId, DockBuilder.Direction.Left, 0.22f, out var left, out rest);
                    Fill(Side(left, DockBuilder.Direction.Up, 0.5f, tabs.Length > 0 ? tree : []), tabs.Length > 0 ? tabs : tree);
                }

                Fill(Side(rest, DockBuilder.Direction.Right, 0.3f, inspector), center);
                break;
            case EditorLayout.Wide:
                // A full-width bottom strip under Hierarchy, the views and the Inspector.
                rest = Side(dockId, DockBuilder.Direction.Down, 0.3f, tabs);
                rest = Side(rest, DockBuilder.Direction.Left, 0.18f, tree);
                Fill(Side(rest, DockBuilder.Direction.Right, 0.25f, inspector), center);
                break;
            default:
                rest = Side(dockId, DockBuilder.Direction.Left, 0.18f, tree);
                rest = Side(rest, DockBuilder.Direction.Right, 0.28f, inspector);
                Fill(Side(rest, DockBuilder.Direction.Down, 0.30f, tabs), center);
                break;
        }

        DockBuilder.Finish(dockId);
    }

    /// <summary>Names of the saved layouts in a folder, sorted.</summary>
    public static IReadOnlyList<string> Saved(string folder) =>
        Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.ini").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.OrdinalIgnoreCase)] : [];

    /// <summary>The file of a saved layout; null for a name that is empty or not a plain file name.</summary>
    public static string? FileOf(string folder, string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length == 0 || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || trimmed.All(c => c == '.') ? null : Path.Combine(folder, trimmed + ".ini");
    }

    /// <summary>Splits off a side of <paramref name="node"/> for <paramref name="windows"/>; none: no split. Returns the rest.</summary>
    private static uint Side(uint node, DockBuilder.Direction direction, float ratio, string[] windows)
    {
        if (windows.Length == 0)
        {
            return node;
        }

        DockBuilder.SplitNode(node, direction, ratio, out var side, out var rest);
        Dock(side, windows);
        return rest;
    }

    private static uint Fill(uint node, string[] windows)
    {
        Dock(node, windows);
        return node;
    }

    private static void Dock(uint node, params string[] windows)
    {
        foreach (var window in windows)
        {
            DockBuilder.DockWindow(EditorWindows.Id(window), node);
        }
    }
}

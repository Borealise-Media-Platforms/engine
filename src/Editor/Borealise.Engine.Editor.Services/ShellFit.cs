// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// What the user set by hand of the panels around the scene. A wish and not an order: a small window shows less of it (<see cref="ShellFit"/>)
/// and a large one all of it again. Null: as the window has room.
/// </summary>
/// <param name="LeftFolded">Only the left panel's tabs show, because the user folded it.</param>
public readonly record struct PanelWishes(double? Left = null, double? Right = null, double? Bottom = null, bool LeftFolded = false, bool BottomFolded = false);

/// <summary>The sizes the panels get, and which of them show only their tabs.</summary>
public readonly record struct PanelSizes(double Left, double Right, double Bottom, bool LeftFolded, bool BottomFolded);

/// <summary>
/// Shares the editor's window between the scene and the panels around it: the scene comes first. The bottom gives way, then the sides, and
/// when that is not enough the bottom folds to its tabs and then the left does.
/// </summary>
public static class ShellFit
{
    /// <summary>What the scene keeps before a panel folds.</summary>
    public const double SceneWidth = 480, SceneHeight = 240;

    /// <summary>The bottom dock's tabs alone.</summary>
    public const double BottomTabs = 32;

    public const double LeastBottom = 140, UsualBottom = 240, LeastLeft = 170, LeastRight = 245;

    /// <summary>The menus, the toolbar, the status line, the tabs and the bar over the scene, and the lines between them.</summary>
    private const double Above = 169;

    /// <summary>The left tabs, the grips and the frame around the scene.</summary>
    private const double Beside = 42;

    /// <param name="folds">The left's and the bottom's folds to keep: while a game plays, or right after the user folded or opened one. Null: as there is room.</param>
    public static PanelSizes Of(double width, double height, PanelWishes wishes, (bool Left, bool Bottom)? folds = null)
    {
        var left = wishes.Left ?? Math.Clamp(width * 0.19, LeastLeft, 280);
        var right = wishes.Right ?? Math.Clamp(width * 0.27, LeastRight, 340);
        var (leastLeft, leastRight) = (Math.Min(left, LeastLeft), Math.Min(right, LeastRight));
        var foldLeft = folds?.Left ?? (wishes.LeftFolded || width - Beside - leastLeft - leastRight < SceneWidth);
        var (sides, least) = foldLeft ? (right, leastRight) : (left + right, leastLeft + leastRight);
        var over = sides - (width - Beside - SceneWidth);
        if (over > 0 && sides > least)
        {
            var part = Math.Min(1, over / (sides - least)); // each gives the same part of what it can
            left -= foldLeft ? 0 : (left - leastLeft) * part;
            right -= (right - leastRight) * part;
        }

        var bottom = wishes.Bottom ?? Math.Clamp(height * 0.25, LeastBottom, UsualBottom);
        var leastBottom = Math.Min(bottom, LeastBottom);
        var foldBottom = folds?.Bottom ?? (wishes.BottomFolded || height - Above - leastBottom < SceneHeight);
        bottom = Math.Clamp(height - Above - SceneHeight, leastBottom, bottom);
        return new PanelSizes(Math.Round(left), Math.Round(right), Math.Round(bottom), foldLeft, foldBottom);
    }

    /// <summary>The most a side can be dragged to beside the other one, which stays.</summary>
    public static double MostOfSide(double width, double other) => Math.Max(LeastLeft, width - Beside - other - SceneWidth);

    /// <summary>The scene's size with these panels.</summary>
    public static (double Width, double Height) Scene(double width, double height, PanelSizes panels) =>
        (width - Beside - (panels.LeftFolded ? 0 : panels.Left) - panels.Right, height - Above - (panels.BottomFolded ? BottomTabs : panels.Bottom));
}

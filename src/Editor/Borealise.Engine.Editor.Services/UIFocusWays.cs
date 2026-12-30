// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Services;

/// <summary>From one element to another with an arrow or a gamepad; <paramref name="IsChosen"/> when a person said so (<see cref="UIElement.FocusUp"/> and the others).</summary>
public sealed record UIFocusWay(UIElement From, UIElement To, Key Direction, bool IsChosen);

/// <summary>How a gamepad walks a layout, for the UI Editor.</summary>
public static class UIFocusWays
{
    private static readonly Key[] Directions = [Key.Up, Key.Down, Key.Left, Key.Right];

    /// <summary>What a gamepad can stop at, in the order of the tree.</summary>
    public static IReadOnlyList<UIElement> Stops(UIElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return [.. root.Descendants().Where(e => e.Focusable && e.IsEnabledInHierarchy && e.IsInteractiveInHierarchy && IsShown(e))];
    }

    /// <summary>Every way between them as the layout stands now.</summary>
    public static IReadOnlyList<UIFocusWay> All(UIElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return root.Context is not { } context ? [] : [.. from stop in Stops(root)
                                                          from direction in Directions
                                                          where stop is not UI.Widgets.Slider || direction is Key.Up or Key.Down // it changes its value sideways
                                                          let to = context.NextFocus(stop, direction)
                                                          where to is not null
                                                          select new UIFocusWay(stop, to, direction, Chosen(stop, direction).Length > 0 && Chosen(stop, direction) == to.Name)];
    }

    /// <summary>The names the ways can be tied to: of what has one, and only one has it.</summary>
    public static IReadOnlyList<string> Names(UIElement root) => [.. Stops(root).Where(e => e.Name.Length > 0).GroupBy(e => e.Name).Where(g => g.Count() == 1).Select(g => g.Key)];

    /// <summary>Gives the element another name; the ways tied to the old one follow it.</summary>
    public static void Rename(UIElement root, UIElement element, string name)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(element);
        var old = element.Name;
        element.Name = name;
        if (old.Length == 0 || root.Find(old) is not null)
        {
            return;
        }

        foreach (var other in root.Descendants())
        {
            (other.FocusUp, other.FocusDown) = (other.FocusUp == old ? name : other.FocusUp, other.FocusDown == old ? name : other.FocusDown);
            (other.FocusLeft, other.FocusRight) = (other.FocusLeft == old ? name : other.FocusLeft, other.FocusRight == old ? name : other.FocusRight);
        }
    }

    private static string Chosen(UIElement element, Key direction) =>
        direction switch { Key.Up => element.FocusUp, Key.Down => element.FocusDown, Key.Left => element.FocusLeft, _ => element.FocusRight };

    private static bool IsShown(UIElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (!e.Visible)
            {
                return false;
            }
        }

        return true;
    }
}

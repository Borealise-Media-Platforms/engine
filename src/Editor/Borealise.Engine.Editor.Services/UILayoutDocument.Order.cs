// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Services;

public enum UIOrder
{
    Front,
    Forward,
    Backward,
    Back,
}

/// <summary>What is drawn over what.</summary>
public sealed partial class UILayoutDocument
{
    /// <summary>
    /// Draws the selected element over or under the others beside it. Where they may be anywhere it changes places with them; in a row, a column or a grid its
    /// place is where it stands, so its <see cref="UIElement.ZIndex"/> changes.
    /// </summary>
    /// <returns>False when it is there already.</returns>
    public bool Arrange(UIOrder order)
    {
        if (Selected is not { Parent: { } parent } element || element == Root)
        {
            return false;
        }

        var drawn = parent.Children.OrderBy(c => c.ZIndex).ToList(); // back to front; equal ones as they stand
        var at = drawn.IndexOf(element);
        var to = order switch
        {
            UIOrder.Front => drawn.Count - 1,
            UIOrder.Forward => Math.Min(at + 1, drawn.Count - 1),
            UIOrder.Backward => Math.Max(at - 1, 0),
            _ => 0,
        };
        if (to == at)
        {
            return false;
        }

        var (other, over) = (drawn[to], to > at);
        var children = parent.Children.ToList();
        if (parent.Layout == LayoutMode.Absolute)
        {
            element.ZIndex = other.ZIndex;
            var place = children.IndexOf(other);
            element.SetSiblingIndex(children.IndexOf(element) < place ? over ? place : place - 1 : over ? place + 1 : place);
        }
        else
        {
            var stands = children.IndexOf(element) > children.IndexOf(other); // of two equal ones the later is on top
            element.ZIndex = other.ZIndex + (over ? stands ? 0 : 1 : stands ? -1 : 0);
        }

        return true;
    }
}

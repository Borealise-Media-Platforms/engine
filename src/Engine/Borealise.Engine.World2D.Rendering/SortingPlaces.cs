// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.World2D.Rendering;

public static class SortingPlaces
{
    /// <summary>The place in the view's batch, among sprites of the same <see cref="Sorting2D.Order"/>, for what is drawn next.</summary>
    public static SpritePlace PlaceIn(this in Sorting2D sorting, ScenePassContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new SpritePlace(sorting.Y, sorting.Group is { } group ? context.FirstOf(group) : context.Batch.NextTie(), sorting.Inner);
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>How large a picture is in the world, by its pixels per unit, and where it is held.</summary>
public readonly record struct PictureShape(Vector2 Size, Vector2 Pivot);

/// <summary>Host service for <see cref="SpriteRenderer.ShowWholeOf"/>: the size and pivot of a texture or of a picture cut out of one.</summary>
public interface IPictureShapes
{
    /// <summary>Null when there is no such picture.</summary>
    PictureShape? ShapeOf(AssetRef picture);
}

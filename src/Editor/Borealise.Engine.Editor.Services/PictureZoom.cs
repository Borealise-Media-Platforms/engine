// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// How a picture is looked at in a view: all of it (<see cref="Fit"/>), or nearer, around a point of it that stays in the middle when the view
/// changes its size. It never goes further away than all of it, and its middle never leaves the picture.
/// </summary>
public sealed class PictureZoom
{
    /// <summary>The nearest: so many pixels of the view for one of the picture.</summary>
    public const float Nearest = 32f;

    private float? _scale;
    private Vector2 _middle;

    /// <summary>All of the picture shows.</summary>
    public bool IsFit => _scale is null;

    public void Fit() => _scale = null;

    /// <summary>Where the picture is in the view, and its scale.</summary>
    public (Rect Rect, float Scale) Place(Vector2 view, Vector2 picture)
    {
        var fit = FitScale(view, picture);
        if (_scale is not { } scale || scale <= fit)
        {
            return (new Rect((view.X - (picture.X * fit)) / 2f, (view.Y - (picture.Y * fit)) / 2f, picture.X * fit, picture.Y * fit), fit);
        }

        var middle = Inside(_middle, picture);
        return (new Rect((view.X / 2f) - (middle.X * scale), (view.Y / 2f) - (middle.Y * scale), picture.X * scale, picture.Y * scale), scale);
    }

    /// <summary>Goes nearer or further away; what is under <paramref name="at"/> stays there.</summary>
    public void By(float factor, Vector2 at, Vector2 view, Vector2 picture) => To(Place(view, picture).Scale * factor, at, view, picture);

    /// <summary>Goes to a scale; what is under <paramref name="at"/> stays there.</summary>
    public void To(float scale, Vector2 at, Vector2 view, Vector2 picture)
    {
        var (rect, was) = Place(view, picture);
        scale = MathF.Min(scale, Nearest);
        if (was <= 0f || scale <= FitScale(view, picture) * 1.001f)
        {
            _scale = null;
            return;
        }

        var point = new Vector2((at.X - rect.X) / was, (at.Y - rect.Y) / was);
        (_scale, _middle) = (scale, Inside(point - ((at - (view / 2f)) / scale), picture));
    }

    /// <summary>Moves the picture by so much of the view; nothing while all of it shows.</summary>
    public void Pan(Vector2 by, Vector2 picture)
    {
        if (_scale is { } scale)
        {
            _middle = Inside(_middle - (by / scale), picture);
        }
    }

    /// <summary>Shows a part of the picture with some room around it.</summary>
    public void Show(Rect part, Vector2 view, Vector2 picture)
    {
        var scale = MathF.Min(MathF.Min(view.X / MathF.Max(1f, part.Width), view.Y / MathF.Max(1f, part.Height)) * 0.8f, 8f);
        (_scale, _middle) = scale <= FitScale(view, picture) ? ((float?)null, _middle) : (scale, Inside(new Vector2(part.X + (part.Width / 2f), part.Y + (part.Height / 2f)), picture));
    }

    private static float FitScale(Vector2 view, Vector2 picture) => picture.X > 0f && picture.Y > 0f ? MathF.Min(view.X / picture.X, view.Y / picture.Y) : 1f;

    private static Vector2 Inside(Vector2 point, Vector2 picture) => new(Math.Clamp(point.X, 0f, picture.X), Math.Clamp(point.Y, 0f, picture.Y));
}

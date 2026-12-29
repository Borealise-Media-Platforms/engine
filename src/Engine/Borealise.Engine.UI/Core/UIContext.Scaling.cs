// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Fitting the interface to the window: designed at <see cref="ReferenceWidth"/> window pixels wide (and, if set,
/// <see cref="ReferenceHeight"/> high), it shrinks with a narrower or lower window (down to <see cref="MinFit"/>) so the
/// same layout stays on screen, and grows with a larger one up to <see cref="MaxFit"/>.
/// </summary>
public sealed partial class UIContext
{
    private float _fit = 1f;
    private float? _referenceWidth;
    private float? _referenceHeight;

    /// <summary>The window width the interface was designed at; null (the default) never fits, only <see cref="Scale"/> applies.</summary>
    public float? ReferenceWidth
    {
        get => _referenceWidth;
        set
        {
            if (value is { } width)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
            }

            _referenceWidth = value;
            MarkLayoutDirty();
        }
    }

    /// <summary>
    /// The window height the interface was designed at; null (the default) fits the width only. With both set the fit is
    /// the smaller of the two: a phone's short side, upright or turned.
    /// </summary>
    public float? ReferenceHeight
    {
        get => _referenceHeight;
        set
        {
            if (value is { } height)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
            }

            _referenceHeight = value;
            MarkLayoutDirty();
        }
    }

    /// <summary>
    /// Fits the design to a window of any shape: its longer side is compared with the window's longer one, so a phone held upright shows
    /// things as large as one on its side. Grows on large screens as well, and shrinks as far as it takes to be all on the screen. (0, 0) ends the fitting.
    /// </summary>
    public void FitDesign(Vector2 size)
    {
        var fits = size.X > 0f && size.Y > 0f;
        ReferenceWidth = fits ? size.X : null;
        ReferenceHeight = fits ? size.Y : null;
        (_turns, MinFit, MaxFit) = (fits, fits ? 0f : ReadableFit, fits ? 8f : 1f);
    }

    private const float ReadableFit = 1f / 2.2f;

    private bool _turns;

    private float FitTo(Vector2 window) => _turns && window.X > window.Y != ReferenceWidth > ReferenceHeight
        ? FitScale(window.X, window.Y, ReferenceHeight, ReferenceWidth, MinFit, MaxFit)
        : FitScale(window.X, window.Y, ReferenceWidth, ReferenceHeight, MinFit, MaxFit);

    /// <summary>The smallest fit: 1 / 2.2 keeps text readable in a small window. <see cref="FitDesign"/> has none.</summary>
    public float MinFit { get; set; } = ReadableFit;

    /// <summary>The largest fit: 1 (the default) never grows past the design size.</summary>
    public float MaxFit { get; set; } = 1f;

    /// <summary>The window width over the reference, clamped to the limits; 1 without a reference.</summary>
    public static float FitScale(float windowWidth, float? referenceWidth, float min, float max) =>
        FitScale(windowWidth, 0f, referenceWidth, null, min, max);

    /// <summary>The smaller of width over <paramref name="referenceWidth"/> and height over <paramref name="referenceHeight"/>, clamped; 1 without either.</summary>
    public static float FitScale(float windowWidth, float windowHeight, float? referenceWidth, float? referenceHeight, float min, float max)
    {
        var fit = float.PositiveInfinity;
        if (referenceWidth is { } width && windowWidth > 0f)
        {
            fit = windowWidth / width;
        }

        if (referenceHeight is { } height && windowHeight > 0f)
        {
            fit = Math.Min(fit, windowHeight / height);
        }

        return float.IsPositiveInfinity(fit) ? 1f : Math.Clamp(fit, min, Math.Max(min, max));
    }
}

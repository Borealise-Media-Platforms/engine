// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>How a design is fitted to a window of another size (<see cref="UIContext.FitDesign"/>).</summary>
public enum UIFit
{
    /// <summary>All of it is on the screen.</summary>
    Whole,

    /// <summary>As wide as the window; what does not fit below needs a list that scrolls.</summary>
    Width,

    /// <summary>As high as the window.</summary>
    Height,

    /// <summary>For pixel art: one, two, three times as large, and never smaller than drawn. Such a screen is designed small, 320 by 180.</summary>
    WholePixels,
}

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
    public void FitDesign(Vector2 size, UIFit fit = UIFit.Whole)
    {
        _by = fit;
        var fits = size.X > 0f && size.Y > 0f;
        ReferenceWidth = fits ? size.X : null;
        ReferenceHeight = fits ? size.Y : null;
        (_turns, MinFit, MaxFit) = (fits, fits ? 0f : ReadableFit, fits ? 8f : 1f);
    }

    /// <summary>What a phone takes from the screen's edges, in logical pixels: the room <see cref="UIElement.KeepsToSafeArea"/> leaves. Set by the host.</summary>
    public Thickness SafeInsets { get; private set; }

    internal void SetSafeInsets(ScreenInsets window)
    {
        var insets = new Thickness(window.Left / Scale, window.Top / Scale, window.Right / Scale, window.Bottom / Scale);
        if (insets != SafeInsets)
        {
            SafeInsets = insets;
            MarkLayoutDirty();
        }
    }

    /// <summary>
    /// Where a camera shows a place in the world, in this context's logical pixels: for an arrow or a mark of your own over an object (a
    /// <see cref="WorldLabel"/> does it by itself). Null behind the camera. Ask in <c>LateUpdate</c>, after the camera moved.
    /// </summary>
    public Vector2? PointFor(Camera camera, Vector3 world)
    {
        ArgumentNullException.ThrowIfNull(camera);
        var point = camera.WorldToScreenPoint(world);
        var pixels = Scale * FramebufferScale;
        return point.Z <= 0f && camera.Projection == CameraProjection.Perspective ? null : new Vector2(point.X / pixels, point.Y / pixels);
    }

    private const float ReadableFit = 1f / 2.2f;

    private bool _turns;
    private UIFit _by;

    private float FitTo(Vector2 window, float pixels)
    {
        var (width, height) = _turns && window.X > window.Y != ReferenceWidth > ReferenceHeight ? (ReferenceHeight, ReferenceWidth) : (ReferenceWidth, ReferenceHeight);
        var fit = FitScale(window.X, window.Y, _turns && _by == UIFit.Height ? null : width, _turns && _by == UIFit.Width ? null : height, MinFit, MaxFit);
        return _turns && _by == UIFit.WholePixels ? MathF.Max(1f, MathF.Floor((fit * pixels) + 0.001f)) / pixels : fit; // the screen's pixels, not the window's
    }

    /// <summary>
    /// The least size of whatever a finger presses here, in window pixels, however small the design is drawn; 0 (the default) for none. About
    /// 44 on a touch screen: there a window pixel is as large on every device. <see cref="TouchTarget"/> is the same in logical pixels.
    /// </summary>
    public float FingerSize
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                MarkLayoutDirty();
            }
        }
    }

    /// <summary>What <see cref="TouchTarget"/> and <see cref="FingerSize"/> ask for, in logical pixels.</summary>
    internal float LeastTouch => MathF.Max(TouchTarget, FingerSize / Scale);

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

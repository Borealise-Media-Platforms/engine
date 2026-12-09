// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// Full-screen color effects on what a camera draws, after 2D lighting: saturation (0 is black and white), brightness,
/// contrast, a tint and a vignette. Put it on the scene's main camera; with its defaults (or disabled) nothing is added
/// to the frame.
/// </summary>
[ComponentId("Borealise.Engine.PostProcess2D")]
public sealed class PostProcess2D : Component
{
    private float _saturation = 1f;
    private float _brightness = 1f;
    private float _contrast = 1f;
    private float _vignette;

    /// <summary>0 grayscale, 1 unchanged, up to 2 more vivid.</summary>
    [SerializeField]
    public float Saturation { get => _saturation; set => _saturation = Math.Clamp(value, 0f, 2f); }

    /// <summary>Multiplier: 0 black, 1 unchanged, up to 4.</summary>
    [SerializeField]
    public float Brightness { get => _brightness; set => _brightness = Math.Clamp(value, 0f, 4f); }

    /// <summary>Around mid gray: 0 flat gray, 1 unchanged, up to 4.</summary>
    [SerializeField]
    public float Contrast { get => _contrast; set => _contrast = Math.Clamp(value, 0f, 4f); }

    /// <summary>Multiplied over the image; white leaves it unchanged.</summary>
    [SerializeField]
    public Color Tint { get; set; } = Color.White;

    /// <summary>How dark the corners get: 0 none, 1 black.</summary>
    [SerializeField]
    public float Vignette { get => _vignette; set => _vignette = Math.Clamp(value, 0f, 1f); }

    /// <summary>Every effect at its neutral value: the frame is drawn without the extra pass.</summary>
    public bool IsNeutral => _saturation == 1f && _brightness == 1f && _contrast == 1f && _vignette == 0f && Tint == Color.White;
}

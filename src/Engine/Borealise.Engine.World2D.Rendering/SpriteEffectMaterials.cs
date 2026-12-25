// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>
/// The materials of what a view draws with a <see cref="SpriteEffect"/>. Sprites that look the same (a row of shining coins with one
/// picture) share one, so they are drawn together.
/// </summary>
internal sealed class SpriteEffectMaterials : IDisposable
{
    private readonly record struct Slot(float Kind, float Amount, float Speed, float Size, Color Color);

    private readonly record struct Look(Slot A, Slot B, Slot C, Rect Frame, int Width, int Height, bool Tile, bool Flipped);

    private readonly Dictionary<GameObject, List<SpriteEffectLayer>> _effects = [];
    private readonly Dictionary<Look, Material> _looks = [];
    private readonly List<Material> _materials = []; // used again from view to view
    private Shader? _shader;

    /// <summary>Finds what has effects in this scene. A scene without any costs nothing.</summary>
    public void Begin(Scene scene)
    {
        _effects.Clear();
        _looks.Clear();
        foreach (var effect in scene.World.Pool<SpriteEffect>().Components)
        {
            if (effect.IsActiveAndEnabled && effect.Effects.FindAll(e => e is { Shows: true }) is { Count: > 0 } shown)
            {
                _effects[effect.GameObject] = shown.Count > SpriteEffect.Most ? shown[..SpriteEffect.Most] : shown;
            }
        }
    }

    public List<SpriteEffectLayer>? Of(GameObject thing) => _effects.Count > 0 && _effects.TryGetValue(thing, out var list) ? list : null;

    /// <summary>How far past the picture's edge these draw, in its pixels.</summary>
    public static float Reach(List<SpriteEffectLayer> effects) => effects.Sum(e => e.Reach);

    /// <param name="frame">The part of the texture that is the picture, in texels.</param>
    /// <param name="tile">Its picture goes on in the next tile.</param>
    public Material Get(IGraphicsDevice device, List<SpriteEffectLayer> effects, Texture2D texture, Rect frame, bool tile, float time)
    {
        Slot At(int i) => i < effects.Count ? new Slot((float)effects[i].Kind, effects[i].Amount, effects[i].Speed, effects[i].DrawnSize, effects[i].DrawnColor) : default;
        var look = new Look(At(0), At(1), At(2), frame, texture.Width, texture.Height, tile, texture.IsFlippedVertically);
        if (_looks.TryGetValue(look, out var material))
        {
            return material;
        }

        _shader ??= device.CreateShader(SpriteEffectShader.Source);
        if (_looks.Count == _materials.Count)
        {
            _materials.Add(new Material(_shader, BlendMode.Alpha, "SpriteEffect"));
        }

        material = _materials[_looks.Count];
        _looks.Add(look, material);
        float x = 1f / look.Width, y = 1f / look.Height;
        float top = frame.Y * y, bottom = (frame.Y + frame.Height) * y;
        (top, bottom) = look.Flipped ? (1f - top, 1f - bottom) : (top, bottom);
        material.SetVector("uFrame", new Vector4(frame.X * x, top, (frame.X + frame.Width) * x, bottom));
        material.SetVector("uTexel", new Vector4(x, y, tile ? 1f : 0f, look.Flipped ? -1f : 1f));
        material.SetFloat("uTime", time);
        Set("0", look.A);
        Set("1", look.B);
        Set("2", look.C);
        return material;

        void Set(string slot, Slot s)
        {
            material.SetVector("uEffect" + slot, new Vector4(s.Kind, s.Amount, s.Speed, MathF.Max(s.Size, 0.25f)));
            material.SetColor("uColor" + slot, s.Color);
        }
    }

    public void Dispose()
    {
        _shader?.Dispose();
        _shader = null;
        _materials.Clear();
        _looks.Clear();
        _effects.Clear();
    }
}

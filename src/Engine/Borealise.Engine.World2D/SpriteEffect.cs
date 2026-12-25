// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Newtonsoft.Json;

namespace Borealise.Engine;

/// <summary>The ready effects of <see cref="SpriteEffect"/>. The numbers are saved nowhere: scenes have the names.</summary>
public enum SpriteEffectKind
{
    None = 0,

    /// <summary>A rim around the picture. Size: how thick.</summary>
    Outline = 1,

    /// <summary>Light around it that breathes. Size: how far.</summary>
    Glow = 2,

    /// <summary>All of it in one colour, by the amount.</summary>
    Tint = 3,

    /// <summary>Colours of the rainbow run over it.</summary>
    Rainbow = 4,

    /// <summary>A band of light passes over it. Size: how wide.</summary>
    Shine = 5,

    /// <summary>Lines and flicker of a projection.</summary>
    Hologram = 6,

    /// <summary>Torn rows and colours that slip.</summary>
    Glitch = 7,

    /// <summary>Falls apart with a burning edge: the amount goes from 0, whole, to 1, gone.</summary>
    Dissolve = 8,

    /// <summary>Moves like water. On a tilemap it goes on from tile to tile.</summary>
    Wave = 9,

    /// <summary>Burns.</summary>
    Fire = 10,

    /// <summary>Coarse pixels. Size: how large.</summary>
    Pixels = 11,

    /// <summary>Pale, half gone, wavering at the bottom.</summary>
    Ghost = 12,

    /// <summary>Frozen, with cracks and sparks.</summary>
    Ice = 13,

    /// <summary>Without colours.</summary>
    Grey = 14,

    /// <summary>A shadow to the right and below. Size: how far.</summary>
    Shadow = 15,

    /// <summary>Bends in the wind, its foot stays: grass, trees, flags. Size: how far.</summary>
    Sway = 16,
}

/// <summary>One effect of a <see cref="SpriteEffect"/>.</summary>
public sealed class SpriteEffectLayer
{
    private float _amount = 1f;
    private float _speed = 1f;
    private float _size;

    public SpriteEffectKind Kind { get; set; } = SpriteEffectKind.Outline;

    /// <summary>All see-through, as it begins: the effect's own colour.</summary>
    public Color Color { get; set; } = new(0f, 0f, 0f, 0f);

    /// <summary>0 is nothing of it, 1 all. The one to change over time (<see cref="SpriteEffects.EffectTo"/>).</summary>
    public float Amount { get => _amount; set => _amount = Clamp(value, 0f, 1f); }

    public float Speed { get => _speed; set => _speed = Clamp(value, 0f, 10f); }

    /// <summary>In pixels of the picture; what of it, says the <see cref="Kind"/>. 0: the effect's own.</summary>
    public float Size { get => _size; set => _size = Clamp(value, 0f, 64f); }

    /// <summary>Whether it changes anything.</summary>
    [JsonIgnore]
    public bool Shows => Kind is > SpriteEffectKind.None and <= SpriteEffectKind.Sway && _amount > 0f;

    /// <summary>The colour that is drawn: the one set, or the effect's own.</summary>
    [JsonIgnore]
    public Color DrawnColor => Color.A > 0f ? Color : Kind switch
    {
        SpriteEffectKind.Glow => new Color(1f, 0.85f, 0.3f),
        SpriteEffectKind.Tint => new Color(1f, 0.25f, 0.25f),
        SpriteEffectKind.Hologram => new Color(0.3f, 0.9f, 1f),
        SpriteEffectKind.Dissolve => new Color(1f, 0.6f, 0.2f),
        SpriteEffectKind.Fire => new Color(1f, 0.35f, 0.1f),
        SpriteEffectKind.Ghost => new Color(0.7f, 0.85f, 1f),
        SpriteEffectKind.Ice => new Color(0.6f, 0.85f, 1f),
        SpriteEffectKind.Shadow => new Color(0f, 0f, 0f),
        _ => Color.White,
    };

    /// <summary>The size that is drawn: the one set, or the effect's own.</summary>
    [JsonIgnore]
    public float DrawnSize => _size > 0f ? _size : Kind switch
    {
        SpriteEffectKind.Outline or SpriteEffectKind.Hologram => 1f,
        SpriteEffectKind.Glow or SpriteEffectKind.Dissolve or SpriteEffectKind.Fire or SpriteEffectKind.Ice => 4f,
        SpriteEffectKind.Wave or SpriteEffectKind.Pixels or SpriteEffectKind.Ghost => 3f,
        _ => 2f,
    };

    /// <summary>How far, in pixels of the picture, it draws past the picture's edge.</summary>
    [JsonIgnore]
    public float Reach => !Shows ? 0f : Kind switch
    {
        SpriteEffectKind.Outline or SpriteEffectKind.Glow or SpriteEffectKind.Shadow => DrawnSize + 1f,
        SpriteEffectKind.Wave or SpriteEffectKind.Fire or SpriteEffectKind.Ghost => (DrawnSize * 0.5f) + 1f,
        SpriteEffectKind.Sway => (DrawnSize * 1.4f) + 1f,
        SpriteEffectKind.Glitch => 8f,
        _ => 0f,
    };

    private static float Clamp(float value, float low, float high) => float.IsNaN(value) ? low : Math.Clamp(value, low, high);
}

/// <summary>
/// Ready effects on the <see cref="SpriteRenderer"/> or <see cref="Tilemap"/> of the same object: the first three that show anything work
/// together. No shader to write; for one of your own there are materials (<c>.brlsmat</c>). A sprite with a material of its own keeps
/// that one.
/// </summary>
[ComponentId("Borealise.Engine.SpriteEffect")]
public sealed class SpriteEffect : Component
{
    /// <summary>How many work at once.</summary>
    public const int Most = 3;

    private List<SpriteEffectLayer> _effects = [new()];

    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<SpriteEffectLayer> Effects { get => _effects; set => _effects = value ?? []; }

    /// <summary>The effect of this kind, or null.</summary>
    public SpriteEffectLayer? Find(SpriteEffectKind kind) => _effects.Find(e => e.Kind == kind);
}

/// <summary>Effects in one line.</summary>
public static class SpriteEffects
{
    /// <summary>Puts the effect on, or changes the one of this kind that is there.</summary>
    public static SpriteEffectLayer Effect(this GameObject thing, SpriteEffectKind kind, float amount = 1f)
    {
        ArgumentNullException.ThrowIfNull(thing);
        if (thing.GetComponent<SpriteEffect>() is not { } effects)
        {
            effects = thing.AddComponent<SpriteEffect>();
            effects.Effects.Clear();
        }

        if (effects.Find(kind) is not { } layer)
        {
            effects.Effects.RemoveAll(e => !e.Shows); // what is over makes room
            effects.Effects.Add(layer = new SpriteEffectLayer { Kind = kind });
        }

        layer.Amount = amount;
        return layer;
    }

    /// <summary>
    /// The same, over time: <c>await enemy.EffectTo(SpriteEffectKind.Dissolve, 1, 0.8f)</c> lets it fall apart. An effect that is not there
    /// begins at 0.
    /// </summary>
    public static Tween EffectTo(this GameObject thing, SpriteEffectKind kind, float amount, float seconds, Ease ease = Ease.Linear)
    {
        ArgumentNullException.ThrowIfNull(thing);
        var from = thing.GetComponent<SpriteEffect>()?.Find(kind)?.Amount ?? 0f;
        thing.Effect(kind, seconds > 0f ? from : amount); // there from now on: its colour can be set
        return thing.Change("effect " + kind, seconds, t => thing.Effect(kind, from + ((amount - from) * t)), ease);
    }

    /// <summary>Takes the effect off; <see cref="SpriteEffectKind.None"/>: all of them.</summary>
    public static void RemoveEffect(this GameObject thing, SpriteEffectKind kind = SpriteEffectKind.None)
    {
        ArgumentNullException.ThrowIfNull(thing);
        thing.GetComponent<SpriteEffect>()?.Effects.RemoveAll(e => kind == SpriteEffectKind.None || e.Kind == kind);
    }
}

using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Leans a little towards the player and shakes when something big happens.</summary>
public sealed class ArenaCamera : Component
{
    public GameObject? Target;
    public float Lean = 0.12f;

    private readonly Random _dice = new();
    private Vector3 _middle;
    private float _shake;

    public void Shake(float strength) => _shake = MathF.Max(_shake, strength);

    public override void LateUpdate()
    {
        if (Target is { IsDestroyed: false })
        {
            _middle = Vector3.Lerp(_middle, Target.Transform.Position * Lean, 1f - MathF.Exp(-4f * Time.DeltaTime));
        }

        _shake = MathF.Max(0f, _shake - Time.DeltaTime * 2.5f);
        Transform.Position = _middle + new Vector3(_dice.NextSingle() - 0.5f, _dice.NextSingle() - 0.5f, 0f) * _shake * 0.6f;
    }
}

/// <summary>Little sparks and shaking. The sparks come from the particle system on the object "Effects"; change their look there.</summary>
public static class Effects
{
    public static void Burst(Vector3 place, int count)
    {
        if (SceneManager.ActiveScene.Find("Effects")?.GetComponent<ParticleSystem>() is { } sparks)
        {
            sparks.Transform.Position = place;
            sparks.Emit(count);
        }
    }

    public static void Shake(float strength) => SceneManager.ActiveScene.MainCamera?.GetComponent<ArenaCamera>()?.Shake(strength);
}

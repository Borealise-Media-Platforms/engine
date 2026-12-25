using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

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

    public static void Shake(float strength) => CameraFollow2D.Shake(strength * 0.6f, 0.4f);
}

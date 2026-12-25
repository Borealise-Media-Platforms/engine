using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Little sparks. They come from the particle system on the object "Effects"; change their look there.</summary>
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
}

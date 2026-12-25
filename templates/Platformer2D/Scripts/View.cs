using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Follows the player smoothly and stays inside the level.</summary>
public sealed class CameraFollow : Component
{
    public GameObject? Target;
    public float Sharpness = 6f;
    public float MinX = 10f;
    public float MaxX = 60f;
    public float MinY = 3f;

    public override void LateUpdate()
    {
        if (Target is null || Target.IsDestroyed)
        {
            return;
        }

        var goal = new Vector3(Math.Clamp(Target.Transform.Position.X, MinX, MaxX), MathF.Max(Target.Transform.Position.Y, MinY), Transform.Position.Z);
        Transform.Position = Vector3.Lerp(Transform.Position, goal, 1f - MathF.Exp(-Sharpness * Time.DeltaTime));
    }
}

/// <summary>A background that moves less than the level, as if it were far away: 1 goes with the camera, 0 with the level.</summary>
public sealed class Parallax : Component
{
    public float Distance = 0.8f;

    private Vector3 _start;

    public override void Start() => _start = Transform.Position;

    public override void LateUpdate()
    {
        if (GameObject.Scene.MainCamera is { } camera)
        {
            Transform.Position = _start + new Vector3(camera.Transform.Position.X * Distance, camera.Transform.Position.Y * Distance, 0f);
        }
    }
}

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

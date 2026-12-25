using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Follows the hero and stays inside the map.</summary>
public sealed class CameraFollow : Component
{
    public GameObject? Target;
    public Vector2 MapSize = new(30f, 18f);

    private bool _there;

    public override void LateUpdate()
    {
        if (Target is null || GetComponent<Camera>() is not { } camera)
        {
            return;
        }

        var half = camera.HalfExtents;
        var goal = new Vector3(Inside(Target.Transform.Position.X, half.X, MapSize.X), Inside(Target.Transform.Position.Y, half.Y, MapSize.Y), Transform.Position.Z);
        Transform.Position = _there ? Vector3.Lerp(Transform.Position, goal, 1f - MathF.Exp(-8f * Time.UnscaledDeltaTime)) : goal;
        _there = true;
    }

    // A map smaller than the screen stands in its middle.
    private static float Inside(float at, float half, float size) => size <= half * 2f ? size * 0.5f : Math.Clamp(at, half, size - half);
}

/// <summary>Who stands lower on the screen is in front.</summary>
public sealed class Depth : Component
{
    public override void LateUpdate() => GetComponent<SpriteRenderer>()!.SortingOrder = 1000 - (int)(Transform.Position.Y * 10f);
}

/// <summary>The light of the whole scene changes once something has happened.</summary>
public sealed class Dawn : Component
{
    public string When = "lantern_lit";
    public float Brightness = 1f;
    public Color Color = Color.White;

    public override void Update()
    {
        if (GetComponent<GlobalLight2D>() is { } light && Story.Is(When))
        {
            var part = 1f - MathF.Exp(-1.2f * Time.UnscaledDeltaTime);
            light.Intensity += (Brightness - light.Intensity) * part;
            light.Color = Color.Lerp(light.Color, Color, part);
        }
    }
}

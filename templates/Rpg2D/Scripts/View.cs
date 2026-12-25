using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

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

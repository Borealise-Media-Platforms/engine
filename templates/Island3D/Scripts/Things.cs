using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>Lights up when the player comes near.</summary>
public sealed class Lantern : Component
{
    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    public bool IsLit { get; private set; }

    public override void Update()
    {
        if (IsLit || !Near.Player(this, 1.6f))
        {
            return;
        }

        IsLit = true;
        var glass = Transform.Children.First(c => c.GetComponent<Light>() is not null);
        glass.GetComponent<MeshRenderer>()!.SetMaterialColor("_EmissiveColor", new Color(3f, 1.8f, 0.6f));
        GameObject.Change("light", 0.5f, t => glass.GetComponent<Light>()!.Intensity = t * 5f);
        if (GameObject.Scene.Find("Effects")?.GetComponent<ParticleSystem>() is { } sparks)
        {
            sparks.Transform.Position = glass.Position;
            sparks.Emit(40);
        }

        Game.Current.PlaySound(Sound);
        Game.Current.AddLight();
    }
}

/// <summary>One more heart.</summary>
public sealed class Heart : Component
{
    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    public override void Update()
    {
        if (Near.Player(this, 1.4f))
        {
            Game.Current.PlaySound(Sound);
            Game.Current.AddHeart();
            GameObject.Destroy();
        }
    }
}

/// <summary>Opens when every lantern is lit; the way home.</summary>
public sealed class Gate : Component
{
    public override void Update()
    {
        if (!Game.Current.AllLit)
        {
            return;
        }

        Transform.Children.First(c => c.GameObject.Name == "Gate Light").GameObject.SetActive(true);
        if (Near.Player(this, 1.5f))
        {
            Game.Current.Win();
        }
    }
}

public static class Near
{
    public static bool Player(Component thing, float distance) =>
        Game.Current.IsPlaying && thing.GameObject.Scene.FindObjectsOfType<Player>().FirstOrDefault() is { } player && Vector3.Distance(player.Transform.Position, thing.Transform.Position) < distance;
}

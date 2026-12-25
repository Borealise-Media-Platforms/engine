using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>
/// Catches the player. Where to go is the engine's Agent 3D beside it, with the task Guard: from point to point, after whom it sees, and
/// back. It finds the stairs and the bridge by itself.
/// </summary>
public sealed class Guard : Component
{
    public float WalkSpeed = 2.4f;
    public float ChaseSpeed = 5f;
    public float Reach = 1.1f;

    [AssetType(AssetTypes.Audio)]
    public AssetRef SeenSound;

    private bool _noticed;

    public override void Update()
    {
        var agent = GetComponent<Agent3D>()!;
        agent.Speed = agent.Noticed ? ChaseSpeed : WalkSpeed;
        if (agent.Noticed && !_noticed)
        {
            Game.Current.PlaySound(SeenSound);
        }

        _noticed = agent.Noticed;
        if (agent.Target?.GetComponent<Player>() is { } player && player.Transform.Position - Transform.Position is var way && way.Magnitude < Reach)
        {
            player.Hurt(new Vector3(way.X, 0f, way.Z).Normalized);
        }
    }
}

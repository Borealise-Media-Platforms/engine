using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>
/// Flies until it meets something. It has no body: a ray looks ahead for as far as it will fly in this step, so not even a
/// very fast one jumps through a wall.
/// </summary>
public sealed class Shot : Component
{
    public float Speed = 18f;
    public int Damage = 1;

    /// <summary>Off: flies through enemies and hurts the player.</summary>
    public bool FromPlayer = true;

    [DontSerialize]
    public Vector2 Direction = Vector2.Up;

    private float _age;

    public override void Start() => Transform.Rotation2D = Vector2.SignedAngle(Vector2.Up, Direction);

    public override void FixedUpdate()
    {
        var step = Speed * Time.DeltaTime;
        _age += Time.DeltaTime;
        if (Physics2D.Raycast((Vector2)Transform.Position, Direction, step + 0.15f)?.Collider is { } hit && Meets(hit))
        {
            Effects.Burst(Transform.Position, 3);
            GameObject.Destroy();
            return;
        }

        Transform.Position += (Vector3)Direction * step;
        if (_age > 4f)
        {
            GameObject.Destroy();
        }
    }

    private bool Meets(Collider2D hit)
    {
        if (hit.GetComponent<Enemy>() is { } enemy)
        {
            if (FromPlayer)
            {
                enemy.Hit(Damage);
            }

            return FromPlayer;
        }

        if (hit.GetComponent<Player>() is { } player)
        {
            if (!FromPlayer)
            {
                player.Hurt();
            }

            return !FromPlayer;
        }

        return true; // a wall
    }
}

/// <summary>A heart to pick up.</summary>
public sealed class HeartPickup : Component, ITriggerHandler2D
{
    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    private bool _taken;

    public override void Update() => Transform.LocalScale = Vector3.One * (1f + 0.12f * MathF.Sin(Time.TimeSinceStart * 6f));

    public void OnTriggerEnter2D(Collider2D other)
    {
        if (_taken || other.GetComponent<Player>() is null)
        {
            return;
        }

        _taken = true;

        Game.Current.AddHeart();
        Game.Current.PlaySound(Sound);
        Effects.Burst(Transform.Position, 12);
        GameObject.Destroy();
    }
}

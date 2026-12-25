using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>
/// What all enemies have in common. A new kind is a class like the ones below that says how it moves, and a prefab with
/// that class on it (copy one in Assets/Prefabs).
/// </summary>
public abstract class Enemy : Component
{
    public int Health = 2;
    public int Points = 10;
    public float Speed = 3f;

    /// <summary>Touching the player this close hurts.</summary>
    public float Reach = 1f;

    [AssetType(AssetTypes.Audio)]
    public AssetRef PopSound;

    private float _flash, _side;
    private bool _gone;

    protected Rigidbody2D Body { get; private set; } = null!;

    protected Player? Target { get; private set; }

    /// <summary>The way to the player, 1 long.</summary>
    protected Vector2 Way { get; private set; }

    protected float Distance { get; private set; }

    public override void Start()
    {
        Body = GetComponent<Rigidbody2D>()!;
        Target = GameObject.Scene.FindObjectsOfType<Player>().FirstOrDefault();
    }

    public override void Update()
    {
        _flash -= Time.DeltaTime;
        GetComponent<SpriteRenderer>()!.Color = _flash > 0f ? new Color(1f, 0.5f, 0.5f) : Color.White;
    }

    public override void FixedUpdate()
    {
        if (Target is null)
        {
            return;
        }

        var way = (Vector2)(Target.Transform.Position - Transform.Position);
        (Way, Distance) = (Around(way.Normalized), way.Magnitude);
        Move();
        if (Distance < Reach)
        {
            Target.Hurt();
        }
    }

    public void Hit(int damage)
    {
        Health -= damage;
        _flash = 0.08f;
        if (Health > 0 || _gone)
        {
            return;
        }

        _gone = true; // it is still here until the end of this step, and another shot may hit it

        Game.Current.AddScore(Points);
        Game.Current.PlaySound(PopSound, 0.8f);
        Effects.Burst(Transform.Position, 12 + Points / 5);
        Effects.Shake(Points > 100 ? 1f : 0.12f);
        GameObject.Destroy();
    }

    /// <summary>The same way, or along the wall when one stands in it.</summary>
    private Vector2 Around(Vector2 way)
    {
        if (Physics2D.Raycast((Vector2)Transform.Position, way, 1.4f) is not { } hit || hit.Collider.AttachedRigidbody is not null)
        {
            _side = 0f; // free, or only somebody else in the way
            return way;
        }

        var along = hit.Normal.Perpendicular;
        _side = _side != 0f ? _side : Vector2.Dot(along, way) < 0f ? -1f : 1f; // once decided it stays: no dithering
        return (along * _side + hit.Normal * 0.2f).Normalized;
    }

    /// <summary>Sixty times a second: set Body.Velocity.</summary>
    protected abstract void Move();

    protected void LookAt(Vector2 direction) => Transform.Rotation2D = Vector2.SignedAngle(Vector2.Up, direction);
}

/// <summary>Comes straight for the player, swaying a little.</summary>
public sealed class Chaser : Enemy
{
    protected override void Move()
    {
        var sway = MathF.Sin(Time.TimeSinceStart * 5f + Transform.Position.X) * 0.4f;
        Body.Velocity = (Way + Way.Perpendicular * sway) * Speed;
        LookAt(Way);
    }
}

/// <summary>Waits, takes aim, and rushes.</summary>
public sealed class Dasher : Enemy
{
    public float WaitSeconds = 0.9f;
    public float RushSeconds = 0.5f;
    public float RushSpeed = 14f;

    private Vector2 _rush;
    private float _clock;

    protected override void Move()
    {
        _clock -= Time.DeltaTime;
        if (_clock <= -RushSeconds)
        {
            _clock = WaitSeconds;
        }

        if (_clock > 0f)
        {
            Body.Velocity = Way * Speed * 0.3f;
            LookAt(Way);
            _rush = Way; // decided at the last moment before it goes: jump aside then
        }
        else
        {
            Body.Velocity = _rush * RushSpeed;
        }
    }
}

/// <summary>Keeps away and shoots.</summary>
public sealed class Shooter : Enemy
{
    public float KeepsAway = 6f;
    public float ShootsEvery = 1.7f;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Shot;

    private float _clock = 1f;

    protected override void Move()
    {
        var side = Distance > KeepsAway + 1f ? Way : Distance < KeepsAway - 1f ? -Way : Way.Perpendicular * 0.6f;
        Body.Velocity = side * Speed;
        LookAt(Way);
        _clock -= Time.DeltaTime;
        if (_clock <= 0f)
        {
            _clock = ShootsEvery;
            Fire(Shot, this, Way);
        }
    }

    internal static void Fire(AssetRef shot, Component from, Vector2 direction) =>
        Prefab.Instantiate(shot, from.Transform.Position + (Vector3)direction * 0.8f).GetComponent<Shot>()!.Direction = direction;
}

/// <summary>The last wave: shoots rings, and is quicker the less is left of it.</summary>
public sealed class Boss : Enemy
{
    public int ShotsInARing = 14;
    public float RingEvery = 1.8f;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Shot;

    private int _full;
    private float _clock = 1.5f, _turn;

    /// <summary>1 is unhurt, 0 is gone.</summary>
    public float Left => _full == 0 ? 1f : (float)Health / _full;

    public override void Start()
    {
        base.Start();
        _full = Health;
    }

    protected override void Move()
    {
        Body.Velocity = Way * Speed * (1.5f - Left * 0.5f);
        Transform.Rotation2D += 60f * Time.DeltaTime;
        _clock -= Time.DeltaTime;
        if (_clock > 0f)
        {
            return;
        }

        _clock = RingEvery * (0.55f + Left * 0.45f);
        _turn += 13f; // the next ring comes through the gaps of this one
        for (var i = 0; i < ShotsInARing; i++)
        {
            Shooter.Fire(Shot, this, Vector2.Rotate(Vector2.Up, _turn + i * 360f / ShotsInARing));
        }
    }
}

using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

// What stands around in a level. Copy one in the editor (Ctrl+D), move the copy, done.

/// <summary>Points for whoever touches it, or a heart.</summary>
public sealed class Pickup : Component, ITriggerHandler2D
{
    public int Points = 10;
    public bool GivesHeart;

    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    private float _start;
    private bool _taken;

    public override void Start() => _start = Transform.Position.Y;

    public override void Update()
    {
        var place = Transform.Position;
        place.Y = _start + 0.08f * MathF.Sin(Time.TimeSinceStart * 4f + place.X); // floats up and down, each at its own moment
        Transform.Position = place;
    }

    public void OnTriggerEnter2D(Collider2D other)
    {
        if (_taken || other.GetComponent<Player>() is null)
        {
            return;
        }

        _taken = true; // the player has two colliders, and both may touch it before it is gone
        Game.Current.AddScore(Points);
        if (GivesHeart)
        {
            Game.Current.AddHeart();
        }

        Game.Current.Play(Sound);
        Effects.Burst(Transform.Position, 8);
        GameObject.Destroy();
    }
}

/// <summary>Walks to and fro. Landing on it squashes it, anything else hurts.</summary>
public sealed class Slime : Component, ITriggerHandler2D
{
    public float Speed = 1.5f;

    /// <summary>How far it walks to each side of where it starts.</summary>
    public float Range = 2f;

    public int Points = 50;

    [AssetType(AssetTypes.Audio)]
    public AssetRef SquashSound;

    private Rigidbody2D _body = null!;
    private float _start;
    private float _direction = -1f;
    private bool _squashed;

    public override void Start()
    {
        _body = GetComponent<Rigidbody2D>()!;
        _start = Transform.Position.X;
    }

    public override void FixedUpdate()
    {
        var away = Transform.Position.X - _start;
        _direction = away > Range ? -1f : away < -Range ? 1f : _direction;
        _body.Velocity = new Vector2(_direction * Speed, 0f);
        GetComponent<SpriteRenderer>()!.FlipX = _direction > 0f;
    }

    public void OnTriggerEnter2D(Collider2D other)
    {
        if (_squashed || other.GetComponent<Player>() is not { } player)
        {
            return;
        }

        if (player.Velocity.Y < 0f && player.Transform.Position.Y > Transform.Position.Y + 0.25f)
        {
            _squashed = true;
            Game.Current.AddScore(Points);
            Game.Current.Play(SquashSound);
            Effects.Burst(Transform.Position, 16);
            player.Bounce();
            GameObject.Destroy();
        }
        else
        {
            player.Hurt(fromLeft: Transform.Position.X < player.Transform.Position.X);
        }
    }
}

/// <summary>Hurts whoever touches it. On a Tilemap every painted tile does.</summary>
public sealed class Spikes : Component, ITriggerHandler2D
{
    public void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponent<Player>() is { } player)
        {
            player.Hurt(fromLeft: player.Velocity.X < 0f);
        }
    }
}

/// <summary>Travels between where it starts and Travel away from there.</summary>
public sealed class MovingPlatform : Component
{
    public Vector2 Travel = new(4f, 0f);
    public float Speed = 2f;

    private Rigidbody2D _body = null!;
    private Vector2 _from, _to;

    public override void Start()
    {
        _body = GetComponent<Rigidbody2D>()!;
        _from = (Vector2)Transform.Position;
        _to = _from + Travel;
    }

    public override void FixedUpdate()
    {
        var way = _to - (Vector2)Transform.Position;
        if (way.Magnitude < Speed * Time.DeltaTime)
        {
            (_from, _to) = (_to, _from);
            way = _to - (Vector2)Transform.Position;
        }

        _body.Velocity = way.Normalized * Speed;
    }
}

/// <summary>Whoever falls after touching it comes back here.</summary>
public sealed class Checkpoint : Component, ITriggerHandler2D
{
    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    private bool _reached;

    public void OnTriggerEnter2D(Collider2D other)
    {
        if (_reached || other.GetComponent<Player>() is not { } player)
        {
            return;
        }

        _reached = true;
        player.ComeBackHere((Vector2)Transform.Position);
        GetComponent<SpriteRenderer>()!.Color = new Color(0.45f, 1f, 0.75f);
        Game.Current.Play(Sound);
        Effects.Burst(Transform.Position, 10);
    }
}

/// <summary>The end of the level.</summary>
public sealed class Flag : Component, ITriggerHandler2D
{
    public void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponent<Player>() is not null)
        {
            Game.Current.ReachFlag();
        }
    }
}

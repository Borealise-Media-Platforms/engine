using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>
/// Somebody's character. The Shared Object on it lets this script run on its owner's computer only: everybody moves their own, and
/// sees the others move.
/// </summary>
public sealed class Racer : Component, ITriggerHandler2D, ICollisionHandler2D
{
    public float Speed = 6.5f;
    public float RamSpeed = 18f;
    public float RamSeconds = 0.18f;
    public float RamEvery = 1f;
    public int CoinsLost = 3;

    [AssetType(AssetTypes.Audio)]
    public AssetRef RamSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef HitSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef CoinSound;

    /// <summary>Changed here, seen everywhere: that is all [Shared] does.</summary>
    [Shared]
    public int Points;

    private Rigidbody2D _body = null!;
    private Vector2 _push;
    private float _ramming, _nextRam, _pushed;
    private int _round;

    public override void Start()
    {
        _body = GetComponent<Rigidbody2D>()!;
        Room.On<Vector2>(this, "hit", (_, direction) => Hit(direction));
    }

    public override void Update()
    {
        if (_round != Game.Round)
        {
            (_round, Points) = (Game.Round, 0);
        }

        (_ramming, _nextRam, _pushed) = (_ramming - Time.DeltaTime, _nextRam - Time.DeltaTime, _pushed - Time.DeltaTime);
        var move = Controls.Move;
        if (move != Vector2.Zero)
        {
            Transform.Rotation2D = Mathf.LerpAngle(Transform.Rotation2D, Vector2.SignedAngle(Vector2.Up, move), 14f * Time.DeltaTime);
        }

        if (Controls.Ram && _nextRam <= 0f && move != Vector2.Zero)
        {
            (_push, _ramming, _nextRam) = (move.Normalized * RamSpeed, RamSeconds, RamEvery);
            Game.Current.PlaySound(RamSound);
        }
    }

    public override void FixedUpdate() => _body.Velocity = _ramming > 0f || _pushed > 0f ? _push : Controls.Move * Speed;

    public async void OnTriggerEnter2D(Collider2D other)
    {
        // Two may touch a coin at the same moment. Remove() says true to one of them only.
        if (Game.Current.State == GameState.Playing && other.GetComponent<Coin>() is not null && await other.GetComponent<SharedObject>()!.Remove())
        {
            Points++;
            Game.Current.PlaySound(CoinSound);
        }
    }

    public void OnCollisionEnter2D(Collision2D collision)
    {
        if (_ramming > 0f && collision.GameObject.GetComponent<Racer>() is { } other)
        {
            // Their coins are theirs to lose: tell their computer.
            Room.Tell("hit", _push.Normalized, other.GetComponent<SharedObject>()!.Owner);
            Game.Current.PlaySound(HitSound);
        }
    }

    private void Hit(Vector2 direction)
    {
        (_push, _pushed) = (direction.Normalized * RamSpeed * 0.7f, 0.25f);
        Game.Current.PlaySound(HitSound);
        if (Game.Current.State != GameState.Playing)
        {
            return;
        }

        var lost = Math.Min(Points, CoinsLost);
        Points -= lost;
        for (var i = 0; i < lost; i++)
        {
            var angle = (i + Random.Shared.NextSingle()) * MathF.Tau / lost;
            var place = (Vector2)Transform.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 2f;
            var (width, height) = (Game.Current.HalfWidth, Game.Current.HalfHeight);
            place = new Vector2(Math.Clamp(place.X, -width, width), Math.Clamp(place.Y, -height, height));
            Room.Spawn(Game.Current.Coin, Game.IsFree(place) ? (Vector3)place : Transform.Position);
        }
    }
}

/// <summary>Marks what can be collected. What it is to everybody says the Shared Object beside it.</summary>
public sealed class Coin : Component;

/// <summary>Everybody's color. It is on an object of its own under the racer, so it runs on every computer and not only the owner's.</summary>
public sealed class Look : Component
{
    private static readonly Color[] Colors = [new(0.25f, 0.95f, 0.8f), new(1f, 0.4f, 0.55f), new(1f, 0.75f, 0.25f), new(0.65f, 0.5f, 1f), new(0.45f, 0.8f, 1f), new(0.6f, 1f, 0.4f), new(1f, 0.5f, 0.95f), new(1f, 0.95f, 0.9f)];

    public static Color Of(RoomPlayer player) => Colors[player.Number % Colors.Length];

    public override void Update()
    {
        var racer = Transform.Parent!.GameObject;
        racer.GetComponent<SpriteRenderer>()!.Color = Of(racer.GetComponent<SharedObject>()!.Owner);
    }
}

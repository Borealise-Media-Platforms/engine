using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>
/// Runs, jumps, gets hurt and comes back at the last checkpoint. Its body is a box for the feet, which stands well on edges, and
/// a circle for the rest, a little wider: that one slides up walls of tiles without catching on where one row meets the next.
/// </summary>
public sealed class Player : Component
{
    // These show in the editor's Properties: select "Player", change them while the game plays and feel the difference.
    public float Speed = 6f;
    public float JumpSpeed = 13f;
    public float FallsBelow = -8f;

    /// <summary>A jump still works this long after running off an edge, and when pressed this long before landing.</summary>
    public float Forgiveness = 0.12f;

    [AssetType(AssetTypes.Animation)]
    public AssetRef Idle;

    [AssetType(AssetTypes.Animation)]
    public AssetRef Run;

    [AssetType(AssetTypes.Animation)]
    public AssetRef Air;

    [AssetType(AssetTypes.Audio)]
    public AssetRef JumpSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef HurtSound;

    private Rigidbody2D _body = null!;
    private SpriteRenderer _sprite = null!;
    private SpriteAnimator _animator = null!;
    private Vector2 _comeBack;
    private float _sinceGround = 1f, _sinceJump = 1f, _safe, _pushed;

    public bool Grounded { get; private set; }

    public Vector2 Velocity => _body.Velocity;

    public override void Start()
    {
        _body = GetComponent<Rigidbody2D>()!;
        _sprite = GetComponent<SpriteRenderer>()!;
        _animator = GetComponent<SpriteAnimator>()!;
        _comeBack = (Vector2)Transform.Position;
    }

    // Once a picture: keys and looks.
    public override void Update()
    {
        if (!Game.Current.IsPlaying)
        {
            return;
        }

        _sinceJump = Controls.Jump ? 0f : _sinceJump + Time.DeltaTime;
        if (MathF.Abs(Controls.Move) > 0.1f)
        {
            _sprite.FlipX = Controls.Move < 0f;
        }

        _animator.Play(!Grounded ? Air : MathF.Abs(Controls.Move) > 0.1f ? Run : Idle);
        _safe -= Time.DeltaTime;
        var hidden = _safe > 0f && Time.TimeSinceStart * 12f % 2f > 1f; // blinks while nothing can hurt it
        _sprite.Color = new Color(1f, 1f, 1f, hidden ? 0.25f : 1f);

        if (Transform.Position.Y < FallsBelow)
        {
            _safe = 0f;
            if (Hurt(fromLeft: false))
            {
                Transform.Position = _comeBack;
                _body.Velocity = Vector2.Zero;
                _pushed = 0f;
            }
        }
    }

    // Sixty times a second, however fast the pictures come: moving with physics.
    public override void FixedUpdate()
    {
        var ground = Below(-0.25f) ?? Below(0.25f);
        Grounded = ground is not null;
        _sinceGround = Grounded ? 0f : _sinceGround + Time.DeltaTime;
        _pushed -= Time.DeltaTime;

        var velocity = _body.Velocity;
        if (_pushed <= 0f)
        {
            // Standing on something that moves: move with it.
            velocity.X = Controls.Move * Speed + (ground?.AttachedRigidbody?.Velocity.X ?? 0f);
        }

        if (_sinceJump < Forgiveness && _sinceGround < Forgiveness)
        {
            velocity.Y = JumpSpeed;
            (_sinceJump, _sinceGround) = (1f, 1f);
            Game.Current.Play(JumpSound);
        }
        else if (velocity.Y > 0f && !Controls.JumpHeld && _pushed <= 0f)
        {
            velocity.Y *= 0.86f; // let go early for a small jump
        }

        _body.Velocity = velocity;
    }

    /// <summary>Up again after landing on an enemy.</summary>
    public void Bounce()
    {
        _body.Velocity = new Vector2(_body.Velocity.X, JumpSpeed * 0.75f);
        _pushed = 0.1f;
    }

    /// <summary>Loses a heart and is pushed away. False when nothing could hurt it, or the game is over.</summary>
    public bool Hurt(bool fromLeft)
    {
        if (_safe > 0f || !Game.Current.IsPlaying)
        {
            return false;
        }

        Game.Current.Play(HurtSound);
        Effects.Burst(Transform.Position, 14);
        (_safe, _pushed) = (1.5f, 0.25f);
        _body.Velocity = new Vector2(fromLeft ? 6f : -6f, 7f);
        return Game.Current.LoseHeart();
    }

    public void ComeBackHere(Vector2 place) => _comeBack = place;

    /// <summary>What is right under the feet, which are 0.5 below the middle.</summary>
    private Collider2D? Below(float side)
    {
        var from = (Vector2)Transform.Position + new Vector2(side, -0.45f);
        return Physics2D.Raycast(from, Vector2.Down, 0.12f) is { } hit && hit.Collider.GameObject != GameObject ? hit.Collider : null;
    }
}

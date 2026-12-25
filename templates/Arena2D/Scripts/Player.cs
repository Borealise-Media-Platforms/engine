using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>Moves, aims, shoots and dashes.</summary>
public sealed class Player : Component
{
    // These show in the editor's Properties: select "Player", change them while the game plays and feel the difference.
    public float Speed = 6.5f;
    public float ShotsPerSecond = 7f;
    public float DashSpeed = 20f;
    public float DashSeconds = 0.16f;
    public float DashEvery = 0.9f;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Shot;

    [AssetType(AssetTypes.Audio)]
    public AssetRef ShotSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef HurtSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef DashSound;

    private Rigidbody2D _body = null!;
    private Vector2 _dash;
    private float _nextShot, _dashing, _nextDash, _safe;

    public override void Start() => _body = GetComponent<Rigidbody2D>()!;

    public override void Update()
    {
        if (!Game.Current.IsPlaying)
        {
            return;
        }

        (_nextShot, _nextDash, _safe) = (_nextShot - Time.DeltaTime, _nextDash - Time.DeltaTime, _safe - Time.DeltaTime);
        if (Aim() is { } direction)
        {
            Transform.Rotation2D = Vector2.SignedAngle(Vector2.Up, direction);
            if (_nextShot <= 0f)
            {
                _nextShot = 1f / ShotsPerSecond;
                Prefab.Instantiate(Shot, Transform.Position + (Vector3)direction * 0.7f).GetComponent<Shot>()!.Direction = direction;
                Game.Current.PlaySound(ShotSound, 0.5f);
            }
        }
        else if (Controls.Move != Vector2.Zero)
        {
            Transform.Rotation2D = Mathf.LerpAngle(Transform.Rotation2D, Vector2.SignedAngle(Vector2.Up, Controls.Move), 12f * Time.DeltaTime);
        }

        if (Controls.Dash && _nextDash <= 0f && Controls.Move != Vector2.Zero)
        {
            (_dash, _dashing, _nextDash) = (Controls.Move.Normalized, DashSeconds, DashEvery);
            _safe = MathF.Max(_safe, DashSeconds + 0.1f); // nothing hurts in a dash
            Game.Current.PlaySound(DashSound);
            Effects.Burst(Transform.Position, 10);
        }

        GetComponent<SpriteRenderer>()!.Color = new Color(1f, 1f, 1f, _safe > 0f && Time.TimeSinceStart * 14f % 2f > 1f ? 0.35f : 1f);
    }

    public override void FixedUpdate()
    {
        _dashing -= Time.DeltaTime;
        _body.Velocity = _dashing > 0f ? _dash * DashSpeed : Controls.Move * Speed;
    }

    public void Hurt()
    {
        if (_safe > 0f || !Game.Current.IsPlaying)
        {
            return;
        }

        _safe = 1.2f;
        Game.Current.PlaySound(HurtSound);
        Effects.Burst(Transform.Position, 24);
        Effects.Shake(0.5f);
        Game.Current.LoseHeart();
    }

    /// <summary>Where to shoot, or null while nobody wants to.</summary>
    private Vector2? Aim()
    {
        if (Controls.AimStick.Magnitude > 0.3f)
        {
            return Controls.AimStick.Normalized;
        }

        var here = (Vector2)Transform.Position;
        if (Controls.ShootAtMouse && GameObject.Scene.MainCamera is { } camera)
        {
            return ((Vector2)camera.ScreenToWorld(Input.MousePosition) - here).Normalized;
        }

        if (!Controls.ShootAtNearest)
        {
            return null;
        }

        var nearest = GameObject.Scene.FindObjectsOfType<Enemy>().MinBy(e => Vector2.Distance((Vector2)e.Transform.Position, here));
        return nearest is null ? null : ((Vector2)nearest.Transform.Position - here).Normalized;
    }
}

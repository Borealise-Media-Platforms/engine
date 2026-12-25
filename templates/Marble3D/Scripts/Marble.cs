using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>The marble: rolls where it is pushed, hops, and comes back at the last checkpoint after a fall.</summary>
public sealed class Marble : Component, ICollisionHandler
{
    // These show in the editor's Properties: select "Marble", change them while the game plays and feel the difference.
    public float Push = 14f;
    public float TopSpeed = 9f;
    public float JumpSpeed = 6.5f;
    public float FallsBelow = -8f;

    [AssetType(AssetTypes.Audio)]
    public AssetRef JumpSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef KnockSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef FallSound;

    private Rigidbody _body = null!;
    private Vector3 _comeBack, _speedBefore;
    private float _sinceJump = 1f, _sinceGround = 1f;

    public bool Grounded { get; private set; }

    public Vector3 Velocity => _body.Velocity;

    public override void Start()
    {
        _body = GetComponent<Rigidbody>()!;
        _comeBack = Transform.Position;
    }

    public override void Update()
    {
        _sinceJump = Controls.Jump && Game.Current.IsPlaying ? 0f : _sinceJump + Time.DeltaTime;
        if (Transform.Position.Y < FallsBelow)
        {
            Game.Current.AddFall();
            Game.Current.PlaySound(FallSound);
            Transform.Position = _comeBack;
            (_body.Velocity, _body.AngularVelocity) = (Vector3.Zero, Vector3.Zero);
        }
    }

    public override void FixedUpdate()
    {
        // The ray starts inside the marble and so does not see it.
        Grounded = Physics.Raycast(Transform.Position, Vector3.Down, 0.62f) is not null;
        _sinceGround = Grounded ? 0f : _sinceGround + Time.DeltaTime;
        _speedBefore = _body.Velocity;
        if (!Game.Current.IsPlaying)
        {
            _body.Velocity *= 0.94f; // in the goal: comes to rest
            return;
        }

        var forward = GameObject.Scene.MainCamera!.Transform.Forward.WithY(0).Normalized;
        var right = Vector3.Cross(forward, Vector3.Up);
        var wish = (right * Controls.Roll.X + forward * Controls.Roll.Y) * TopSpeed;
        var flat = _body.Velocity.WithY(0);

        // Pushes harder the further it is from the speed asked for: quick to start, quick to turn, no faster than TopSpeed.
        var push = Vector3.ClampMagnitude((wish - flat) * 4f, Push);
        _body.AddForce(push * _body.Mass * (Grounded ? 1f : 0.45f));

        if (_sinceJump < 0.12f && _sinceGround < 0.12f)
        {
            (_sinceJump, _sinceGround) = (1f, 1f);
            _body.Velocity = flat + Vector3.Up * JumpSpeed;
            Game.Current.PlaySound(JumpSound);
        }
    }

    public void OnCollisionEnter(Collision collision)
    {
        var hard = MathF.Abs(Vector3.Dot(_speedBefore, collision.Normal));
        if (hard > 3f)
        {
            Game.Current.PlaySound(KnockSound, Math.Clamp(hard / 12f, 0.1f, 1f));
        }
    }

    public void OnCollisionExit(Collision collision)
    {
    }

    public void ComeBackHere(Vector3 place) => _comeBack = place;

    /// <summary>Thrown by a jump pad.</summary>
    public void Launch(Vector3 velocity)
    {
        _body.Velocity = velocity;
        _sinceGround = 1f;
    }
}

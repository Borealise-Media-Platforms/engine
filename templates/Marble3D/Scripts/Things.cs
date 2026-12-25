using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

// What stands on the course. Copy one in the editor (Ctrl+D), move the copy, done.

/// <summary>To collect. Turns and floats until then.</summary>
public sealed class Crystal : Component, ITriggerHandler
{
    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    private Vector3 _start;

    public override void Start() => _start = Transform.Position;

    public override void Update()
    {
        Transform.Position = _start + Vector3.Up * (0.12f * MathF.Sin(Time.TimeSinceStart * 2.5f + _start.X));
        Transform.Rotate(new Vector3(0f, 90f * Time.DeltaTime, 0f), relativeToWorld: true);
    }

    public void OnTriggerEnter(Collider other)
    {
        if (other.GetComponent<Marble>() is null)
        {
            return;
        }

        Game.Current.AddCrystal();
        Game.Current.PlaySound(Sound);
        Effects.Burst(Transform.Position, 24);
        GameObject.Destroy();
    }

    public void OnTriggerExit(Collider other)
    {
    }
}

/// <summary>Travels between where it starts and Travel away from there. Needs a Rigidbody that is Kinematic: then it carries what lies on it.</summary>
public sealed class Mover : Component
{
    public Vector3 Travel = new(4f, 0f, 0f);

    /// <summary>There and back.</summary>
    public float Seconds = 6f;

    private Vector3 _start;
    private float _clock;

    public override void Start() => _start = Transform.Position;

    public override void FixedUpdate()
    {
        _clock += Time.DeltaTime;
        var way = 0.5f - 0.5f * MathF.Cos(_clock / Seconds * Mathf.Tau); // slow at both ends
        Transform.Position = _start + Travel * way;
    }
}

/// <summary>Turns around itself and pushes away what it meets. Kinematic, as a Mover.</summary>
public sealed class Turner : Component
{
    public float DegreesPerSecond = 80f;

    public override void FixedUpdate() => Transform.Rotate(new Vector3(0f, DegreesPerSecond * Time.DeltaTime, 0f), relativeToWorld: true);
}

/// <summary>Throws the marble.</summary>
public sealed class JumpPad : Component, ITriggerHandler
{
    public Vector3 Throw = new(0f, 11f, -5f);

    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    public void OnTriggerEnter(Collider other)
    {
        if (other.GetComponent<Marble>() is { } marble)
        {
            marble.Launch(Throw);
            Game.Current.PlaySound(Sound);
            Effects.Burst(Transform.Position, 16);
        }
    }

    public void OnTriggerExit(Collider other)
    {
    }
}

/// <summary>After a fall the marble comes back here.</summary>
public sealed class Checkpoint : Component, ITriggerHandler
{
    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    private bool _reached;

    public void OnTriggerEnter(Collider other)
    {
        if (_reached || other.GetComponent<Marble>() is not { } marble)
        {
            return;
        }

        _reached = true;
        marble.ComeBackHere(Transform.Position + Vector3.Up);
        Game.Current.PlaySound(Sound);
        Effects.Burst(Transform.Position + Vector3.Up, 20);
        foreach (var part in Transform.Children)
        {
            part.GetComponent<MeshRenderer>()?.SetMaterialColor("_EmissiveColor", new Color(0.1f, 1.4f, 0.7f));
        }
    }

    public void OnTriggerExit(Collider other)
    {
    }
}

/// <summary>The end of the course.</summary>
public sealed class Goal : Component, ITriggerHandler
{
    public void OnTriggerEnter(Collider other)
    {
        if (Game.Current.IsPlaying && other.GetComponent<Marble>() is not null)
        {
            Effects.Burst(Transform.Position + Vector3.Up, 80);
            Game.Current.ReachGoal();
        }
    }

    public void OnTriggerExit(Collider other)
    {
    }
}

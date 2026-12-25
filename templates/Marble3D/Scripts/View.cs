using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Follows the marble from behind and above; Q and E or the right stick turn it. Circles around the course behind the title.</summary>
public sealed class OrbitCamera : Component
{
    public GameObject? Target;
    public float Distance = 9f;
    public float Height = 5f;
    public float TurnSpeed = 130f;

    private Vector3 _looksAt;
    private bool _title = true;

    /// <summary>Degrees around the marble; 0 looks along -Z.</summary>
    public float Angle { get; set; }

    public override void Start() => _looksAt = Target?.Transform.Position ?? Vector3.Zero;

    public override void LateUpdate()
    {
        if (Target is null || Target.IsDestroyed)
        {
            return;
        }

        var playing = Game.Current.State is GameState.Playing or GameState.Paused;
        if (playing && _title)
        {
            (Angle, _title) = (0f, false); // from the title's circle to behind the marble
        }

        Angle += playing ? -Controls.Turn * TurnSpeed * Time.DeltaTime : 8f * Time.UnscaledDeltaTime;

        _looksAt = Vector3.Lerp(_looksAt, Target.Transform.Position, 1f - MathF.Exp(-9f * Time.UnscaledDeltaTime));
        var away = Quaternion.Euler(0f, Angle, 0f) * new Vector3(0f, Height, Distance);
        Transform.Position = _looksAt + (playing ? away : away * 1.7f);
        Transform.LookAt(_looksAt + Vector3.Up * 0.6f);
    }
}

/// <summary>Little sparks. They come from the particle system on the object "Effects"; change their look there.</summary>
public static class Effects
{
    public static void Burst(Vector3 place, int count)
    {
        if (SceneManager.ActiveScene.Find("Effects")?.GetComponent<ParticleSystem>() is { } sparks)
        {
            sparks.Transform.Position = place;
            sparks.Emit(count);
        }
    }
}

using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>Walks, talks to whoever is near, swings the sword and gets hurt.</summary>
public sealed class Hero : Component
{
    // These show in the editor's Properties: select "Hero", change them while the game plays and feel the difference.
    public float Speed = 4.5f;

    /// <summary>What must have happened before there is a sword.</summary>
    public string SwordWhen = "sword";

    /// <summary>The child object with the picture of the swing.</summary>
    public GameObject? Sword;

    [AssetType(AssetTypes.Audio)]
    public AssetRef SwingSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef HurtSound;

    private Rigidbody2D _body = null!;
    private Walker _walker = null!;
    private Vector2 _pushed;
    private float _safe, _swings;

    /// <summary>Who would be talked to now: the nearest in reach.</summary>
    public Talker? Near { get; private set; }

    public override void Start()
    {
        _body = GetComponent<Rigidbody2D>()!;
        _walker = GetComponent<Walker>()!;
        Sword?.SetActive(false);
        if (Journey.Place is { } place)
        {
            Transform.Position = place;
        }
        else if (Journey.Entrance.Length > 0 && GameObject.Scene.Find(Journey.Entrance) is { } entrance)
        {
            Transform.Position = entrance.Transform.Position;
        }

        (Journey.Place, Journey.Entrance) = (null, "");
    }

    public override void Update()
    {
        if (!Game.Current.IsPlaying)
        {
            return;
        }

        _safe -= Time.DeltaTime;
        _swings -= Time.DeltaTime;
        GetComponent<SpriteRenderer>()!.Color = new Color(1f, 1f, 1f, _safe > 0f && Time.TimeSinceStart * 12f % 2f > 1f ? 0.3f : 1f);
        if (_swings <= 0f)
        {
            Sword?.SetActive(false);
        }

        var here = (Vector2)Transform.Position;
        Near = GameObject.Scene.FindObjectsOfType<Talker>().Where(t => t.IsActiveAndEnabled && t.Distance(here) < t.Reach).MinBy(t => t.Distance(here));
        if (!Controls.Act || !Game.Current.TakesKeys)
        {
            return;
        }

        if (Near is { } somebody)
        {
            _walker.Face((Vector2)somebody.Transform.Position - here);
            somebody.Talk(here);
        }
        else if (Story.Is(SwordWhen) && _swings <= 0f)
        {
            Swing();
        }
    }

    public override void FixedUpdate()
    {
        _pushed *= 0.85f;
        _body.Velocity = (Controls.Move * Speed) + _pushed;
    }

    /// <summary>Loses a heart and is pushed away from where it came from.</summary>
    public void Hurt(Vector2 from)
    {
        if (_safe > 0f || !Game.Current.IsPlaying)
        {
            return;
        }

        (_safe, _pushed) = (1.2f, ((Vector2)Transform.Position - from).Normalized * 12f);
        Journey.Hearts--;
        Game.Current.Play(HurtSound);
        if (Journey.Hearts <= 0)
        {
            Game.Current.Lose();
        }
    }

    private void Swing()
    {
        _swings = 0.28f;
        Game.Current.Play(SwingSound);
        var way = _walker.Facing;
        var middle = (Vector2)Transform.Position + (way * 0.75f);
        if (Sword is not null)
        {
            Sword.SetActive(true);
            Sword.Transform.Position = middle;
            Sword.Transform.Rotation2D = MathF.Atan2(way.Y, way.X) * 180f / MathF.PI;
        }

        foreach (var shadow in GameObject.Scene.FindObjectsOfType<Shadow>().ToArray())
        {
            if (Vector2.Distance((Vector2)shadow.Transform.Position, middle) < 0.8f + (shadow.Transform.LocalScale.X * 0.4f))
            {
                shadow.Hit((Vector2)Transform.Position);
            }
        }
    }
}

/// <summary>
/// Shows the right picture of a person: the sheet has three for each way (standing, two steps), down, up and to the side.
/// People who stand still can look another way when somebody talks to them.
/// </summary>
public sealed class Walker : Component
{
    public int Pixels = 16;

    private SpriteRenderer _sprite = null!;
    private float _steps;

    public Vector2 Facing { get; private set; } = Vector2.Down;

    public override void Start() => _sprite = GetComponent<SpriteRenderer>()!;

    public void Face(Vector2 way)
    {
        if (way.Magnitude > 0.1f)
        {
            Facing = MathF.Abs(way.X) > MathF.Abs(way.Y) ? new Vector2(MathF.Sign(way.X), 0f) : new Vector2(0f, MathF.Sign(way.Y));
        }
    }

    public override void Update()
    {
        var speed = GetComponent<Rigidbody2D>()?.Velocity ?? Vector2.Zero;
        if (speed.Magnitude > 0.3f && Time.TimeScale > 0f)
        {
            Face(speed);
            _steps += Time.DeltaTime * 8f;
        }
        else
        {
            _steps = 0f;
        }

        var step = _steps <= 0f ? 0 : 1 + ((int)_steps % 2);
        var way = Facing.X != 0f ? 2 : Facing.Y > 0f ? 1 : 0;
        _sprite.SourceRect = new Rect(((way * 3) + step) * Pixels, 0f, Pixels, Pixels);
        _sprite.FlipX = Facing.X < 0f;
    }
}

using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>
/// Something with a conversation: a person, a sign, a chest, a gate, a mushroom. What it says and does is in its text file,
/// README.md tells how such a file is written; double-click it in the editor to see it as a graph.
/// </summary>
public sealed class Talker : Component
{
    [AssetType(AssetTypes.Text)]
    public AssetRef Conversation;

    /// <summary>The part of the file to begin with. Empty: at the top.</summary>
    public string Part = "";

    /// <summary>What {tag} is in the file.</summary>
    public string Tag = "";

    /// <summary>How near the hero has to come.</summary>
    public float Reach = 1.5f;

    public float Distance(Vector2 from) => Vector2.Distance((Vector2)Transform.Position, from);

    public void Talk(Vector2 from)
    {
        GetComponent<Walker>()?.Face(from - (Vector2)Transform.Position);
        var text = GameObject.Scene.TextAssets!.ReadText(Conversation, AssetTypes.Text);
        Game.Current.Talk(new Borealise.Engine.Conversation(text, GameObject.Name, Part, Tag));
    }
}

/// <summary>Leads to another scene, to the object there that is named in Entrance.</summary>
public sealed class Exit : Component, ITriggerHandler2D
{
    [AssetType(AssetTypes.Scene)]
    public AssetRef To;

    public string Entrance = "";

    public void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponent<Hero>() is not null)
        {
            Journey.Entrance = Entrance;
            SceneManager.LoadScene(To);
        }
    }
}

/// <summary>Comes after the hero once it sees them, and hurts at a touch.</summary>
public sealed class Shadow : Component, ICollisionHandler2D
{
    public float Speed = 2.2f;
    public float Sees = 5f;
    public int Health = 2;

    /// <summary>Remembered when it is gone, for one that guards something. Such a one does not come back.</summary>
    public string Remember = "";

    /// <summary>Sometimes left behind.</summary>
    [AssetType(AssetTypes.Prefab)]
    public AssetRef Heart;

    [AssetType(AssetTypes.Audio)]
    public AssetRef HitSound;

    private Rigidbody2D _body = null!;
    private Vector2 _home, _pushed, _stroll;
    private float _think, _white;

    public override void Start()
    {
        if (Remember.Length > 0 && Story.Is(Remember))
        {
            GameObject.Destroy();
            return;
        }

        _body = GetComponent<Rigidbody2D>()!;
        _home = (Vector2)Transform.Position;
    }

    public override void Update()
    {
        _white -= Time.DeltaTime;
        GetComponent<SpriteRenderer>()!.Color = _white > 0f ? new Color(1f, 0.45f, 0.45f) : Color.White;
    }

    public override void FixedUpdate()
    {
        var here = (Vector2)Transform.Position;
        var hero = GameObject.Scene.FindActive<Hero>();
        var way = hero is null ? Vector2.Zero : (Vector2)hero.Transform.Position - here;
        _think -= Time.DeltaTime;
        if (way.Magnitude < Sees)
        {
            _stroll = way.Normalized;
        }
        else if (_think <= 0f)
        {
            _think = 1f + Random.Shared.NextSingle();
            var home = _home - here;
            _stroll = home.Magnitude > 2f ? home.Normalized * 0.5f : new Vector2(Random.Shared.NextSingle() - 0.5f, Random.Shared.NextSingle() - 0.5f);
        }

        _pushed *= 0.88f;
        _body.Velocity = (_stroll * Speed) + _pushed;
    }

    public void Hit(Vector2 from)
    {
        Health--;
        _white = 0.15f;
        _pushed = ((Vector2)Transform.Position - from).Normalized * 9f / Transform.LocalScale.X;
        Game.Current.Play(HitSound);
        if (Health > 0)
        {
            return;
        }

        if (Remember.Length > 0)
        {
            Story.Set(Remember, 1);
        }

        if (!Heart.IsNone && (Remember.Length > 0 || Random.Shared.Next(3) == 0))
        {
            Prefab.Instantiate(Heart, Transform.Position);
        }

        GameObject.Destroy();
    }

    public void OnCollisionEnter2D(Collision2D collision) => Touch(collision.GameObject);

    private void Touch(GameObject other)
    {
        if (other.GetComponent<Hero>() is { } hero)
        {
            hero.Hurt((Vector2)Transform.Position);
            _pushed = ((Vector2)Transform.Position - (Vector2)hero.Transform.Position).Normalized * 6f; // back off, then come again
        }
    }
}

/// <summary>Makes whoever walks over it well again, one heart.</summary>
public sealed class HeartPickup : Component, ITriggerHandler2D
{
    [AssetType(AssetTypes.Audio)]
    public AssetRef Sound;

    public void OnTriggerEnter2D(Collider2D other)
    {
        if (other.GetComponent<Hero>() is not null)
        {
            Journey.Hearts = Math.Min(Journey.MostHearts, Journey.Hearts + 1);
            Game.Current.Play(Sound);
            GameObject.Destroy();
        }
    }
}

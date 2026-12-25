using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

/// <summary>Sends the enemies, wave after wave. Beating the last one wins the game.</summary>
public sealed class Waves : Component
{
    /// <summary>
    /// One text is one wave, one letter one enemy: c chaser, d dasher, s shooter, B boss. They come from left to right.
    /// Write your own, make it longer, add letters in PrefabOf.
    /// </summary>
    public static readonly string[] Plan =
    [
        "ccccc",
        "cccdccccd",
        "cscdcscdcccc",
        "dcdscdcsccddcsc",
        "Bccscdccs",
    ];

    public float SecondsBetweenEnemies = 0.4f;
    public float SecondsBetweenWaves = 2.5f;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Chaser;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Dasher;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Shooter;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Boss;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Mark;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Heart;

    [AssetType(AssetTypes.Audio)]
    public AssetRef WaveSound;

    private readonly Random _dice = new();
    private int _sent;
    private float _clock = 1.5f;

    /// <summary>1 is the first one; 0 before it.</summary>
    public int Wave { get; private set; }

    public override void Update()
    {
        _clock -= Time.DeltaTime;
        if (_clock > 0f || !Game.Current.IsPlaying)
        {
            return;
        }

        if (Wave > 0 && _sent < Plan[Wave - 1].Length)
        {
            Send(PrefabOf(Plan[Wave - 1][_sent++]));
            _clock = SecondsBetweenEnemies;
            return;
        }

        if (GameObject.Scene.FindObjectsOfType<Enemy>().Any() || GameObject.Scene.FindObjectsOfType<SpawnMark>().Any())
        {
            return; // somebody is left
        }

        if (Wave == Plan.Length)
        {
            Game.Current.Win();
            return;
        }

        if (Wave > 0)
        {
            Prefab.Instantiate(Heart, Vector3.Zero);
        }

        (Wave, _sent, _clock) = (Wave + 1, 0, SecondsBetweenWaves);
        Game.Current.PlaySound(WaveSound);
    }

    private AssetRef PrefabOf(char letter) => letter switch
    {
        'd' => Dasher,
        's' => Shooter,
        'B' => Boss,
        _ => Chaser,
    };

    /// <summary>A mark on the floor first, so that nobody is surprised.</summary>
    private void Send(AssetRef enemy)
    {
        var player = GameObject.Scene.FindObjectsOfType<Player>().First().Transform.Position;
        Vector3 place;
        do
        {
            place = new Vector3(_dice.Next(-11, 12), _dice.Next(-6, 7), 0f);
        }
        while (Vector3.Distance(place, player) < 6f || Physics2D.Raycast((Vector2)place + new Vector2(0f, 1.2f), Vector2.Down, 2.4f) is not null);

        Prefab.Instantiate(Mark, place).GetComponent<SpawnMark>()!.Enemy = enemy;
    }
}

/// <summary>Grows for a moment, then the enemy stands there.</summary>
public sealed class SpawnMark : Component
{
    public float Seconds = 0.8f;

    [DontSerialize]
    public AssetRef Enemy;

    private float _age;

    public override void Update()
    {
        _age += Time.DeltaTime;
        Transform.LocalScale = Vector3.One * Mathf.Lerp(0.2f, 1.6f, _age / Seconds);
        Transform.Rotation2D += 200f * Time.DeltaTime;
        if (_age >= Seconds)
        {
            Prefab.Instantiate(Enemy, Transform.Position);
            GameObject.Destroy();
        }
    }
}

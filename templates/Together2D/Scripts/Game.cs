using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

public enum GameState
{
    Playing,
    Over,
}

/// <summary>
/// The rounds and the coins. One computer decides for everybody, the host's (Room.IsHost); the others read what it said. When the
/// host leaves, somebody else is the host and goes on from there. Alone you are the host, so the game works without a room too.
/// </summary>
public sealed class Game : Component
{
    public int RoundSeconds = 60;
    public int PauseSeconds = 6;
    public int Coins = 14;
    public float HalfWidth = 11f;
    public float HalfHeight = 6f;

    [AssetType(AssetTypes.Prefab)]
    public AssetRef Coin;

    [AssetType(AssetTypes.Audio)]
    public AssetRef RoundSound;

    private float _second;
    private int _heard;

    public static Game Current { get; private set; } = null!;

    /// <summary>The number of the round. Everybody starts each with no points.</summary>
    public static int Round => Room.Get("round", 0);

    /// <summary>Seconds to go; below zero is the pause between two rounds.</summary>
    public static int Left => Room.Get("left", 0);

    public GameState State => Left > 0 ? GameState.Playing : GameState.Over;

    public override void Awake() => Current = this;

    public override void Update()
    {
        if (Room.IsHost && !GetComponent<RoomPlayers>()!.IsJoining)
        {
            Decide();
        }

        if (_heard != Round)
        {
            _heard = Round;
            PlaySound(RoundSound);
        }
    }

    public void PlaySound(AssetRef sound) => GetComponent<AudioSource>()?.PlayOneShot(sound, 1f);

    /// <summary>Whether no wall is there: looks across the place from the left and from below.</summary>
    public static bool IsFree(Vector2 place) =>
        Physics2D.Raycast(place - new Vector2(1.1f, 0f), Vector2.Right, 1.7f) is null && Physics2D.Raycast(place - new Vector2(0f, 1.1f), Vector2.Up, 1.7f) is null;

    /// <summary>Only on the host's computer.</summary>
    private void Decide()
    {
        if (Round == 0)
        {
            StartRound();
        }

        _second += Time.DeltaTime;
        if (_second >= 1f)
        {
            _second -= 1f;
            if (Left > -PauseSeconds)
            {
                Room.Set("left", Left - 1);
            }
            else
            {
                StartRound();
            }
        }

        if (State == GameState.Playing && GameObject.Scene.FindObjectsOfType<Coin>().Count() < Coins)
        {
            var place = new Vector3((Random.Shared.NextSingle() * 2f - 1f) * HalfWidth, (Random.Shared.NextSingle() * 2f - 1f) * HalfHeight, 0f);
            if (IsFree((Vector2)place))
            {
                Room.Spawn(Coin, place); // everybody sees it
            }
        }
    }

    private void StartRound()
    {
        Room.Set("round", Round + 1);
        Room.Set("left", RoundSeconds);
    }
}

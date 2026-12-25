using Borealise.Engine;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

public enum GameState
{
    Title,
    Playing,
    Paused,
    LevelDone,
    Won,
    Lost,
}

/// <summary>
/// The rules: what the game is doing now, points and hearts. There is one in every level, on the object "Game".
/// Other scripts reach it as Game.Current.
/// </summary>
public sealed class Game : Component
{
    /// <summary>The level after this one. Leave it empty in the last level: reaching the flag wins the game there.</summary>
    [AssetType(AssetTypes.Scene)]
    public AssetRef NextLevel;

    /// <summary>Where a new game starts.</summary>
    [AssetType(AssetTypes.Scene)]
    public AssetRef FirstLevel;

    public int StartHearts = 3;

    [AssetType(AssetTypes.Audio)]
    public AssetRef WinSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef LoseSound;

    private float _wait;

    // "static" values belong to no level: they stay when the next one is loaded.
    public static Game Current { get; private set; } = null!;

    public static bool Running { get; private set; }

    public static int Score { get; private set; }

    public static int Best { get; private set; }

    public static int Hearts { get; private set; }

    public static float Seconds { get; private set; }

    public GameState State { get; private set; }

    public bool IsPlaying => State == GameState.Playing;

    public override void Awake() => (Current, Best) = (this, Save.Get("best", 0));

    public override void Start() => Go(Running ? GameState.Playing : GameState.Title);

    public override void Update()
    {
        switch (State)
        {
            case GameState.Title when Controls.Confirm:
                NewGame();
                break;
            case GameState.Playing when Controls.Pause:
                Go(GameState.Paused);
                break;
            case GameState.Paused when Controls.Pause || Controls.Confirm:
                Go(GameState.Playing);
                break;
            case GameState.Playing:
                Seconds += Time.DeltaTime;
                break;
            case GameState.LevelDone:
                _wait -= Time.UnscaledDeltaTime; // the game's own time stands still now
                if (_wait <= 0f)
                {
                    SceneManager.LoadScene(NextLevel);
                }

                break;
            case GameState.Won or GameState.Lost when Controls.Confirm:
                NewGame();
                break;
        }
    }

    /// <summary>Starts from the first level with nothing collected.</summary>
    public void NewGame()
    {
        (Running, Score, Hearts, Seconds) = (true, 0, StartHearts, 0f);
        SceneManager.LoadScene(FirstLevel);
    }

    public void Resume() => Go(GameState.Playing);

    public void AddScore(int points) => Score += points;

    public void AddHeart() => Hearts++;

    /// <summary>Takes a heart. False when that was the last one: the game is over.</summary>
    public bool LoseHeart()
    {
        Hearts--;
        if (Hearts > 0)
        {
            return true;
        }

        End(GameState.Lost, LoseSound);
        return false;
    }

    /// <summary>The player touched the flag.</summary>
    public void ReachFlag()
    {
        if (!IsPlaying)
        {
            return;
        }

        AddScore(100);
        if (NextLevel.IsNone)
        {
            AddScore(Hearts * 100 + Math.Max(0, 300 - (int)Seconds)); // careful and fast players get more
            End(GameState.Won, WinSound);
            return;
        }

        _wait = 1.2f;
        Play(WinSound);
        Go(GameState.LevelDone);
    }

    /// <summary>Plays a sound once.</summary>
    public void Play(AssetRef sound) => GetComponent<AudioSource>()?.PlayOneShot(sound);

    private void End(GameState state, AssetRef sound)
    {
        Best = Math.Max(Best, Score);
        Save.Set("best", Best); // still there tomorrow, in a browser too
        Running = false;
        Play(sound);
        Go(state);
    }

    private void Go(GameState state)
    {
        State = state;
        Time.TimeScale = state == GameState.Playing ? 1f : 0f; // 0 stops everything that moves by Time.DeltaTime, physics too
    }
}

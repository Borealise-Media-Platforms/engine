using Borealise.Engine;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

public enum GameState
{
    Title,
    Playing,
    Paused,
    Won,
    Lost,
}

/// <summary>The rules: what the game is doing now, points and hearts. Other scripts reach it as Game.Current.</summary>
public sealed class Game : Component
{
    /// <summary>This scene again: a new game loads it fresh.</summary>
    [AssetType(AssetTypes.Scene)]
    public AssetRef Arena;

    public int StartHearts = 5;

    /// <summary>Beat the next enemy within this many seconds and it counts for more.</summary>
    public float ComboSeconds = 2f;

    [AssetType(AssetTypes.Audio)]
    public AssetRef WinSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef LoseSound;

    private static bool s_playAtOnce; // "static" stays when the scene is loaded again
    private float _comboLeft;

    public static Game Current { get; private set; } = null!;

    public static int Best { get; private set; }

    public GameState State { get; private set; }

    public bool IsPlaying => State == GameState.Playing;

    public int Score { get; private set; }

    public int Hearts { get; private set; }

    /// <summary>What a point counts now: 1 to 5.</summary>
    public int Combo { get; private set; } = 1;

    public override void Awake() => (Current, Hearts, Best) = (this, StartHearts, Save.Get("best", 0));

    public override void Start()
    {
        Go(s_playAtOnce ? GameState.Playing : GameState.Title);
        s_playAtOnce = false;
    }

    public override void Update()
    {
        switch (State)
        {
            case GameState.Title when Controls.Confirm:
                Go(GameState.Playing);
                break;
            case GameState.Playing when Controls.Pause:
                Go(GameState.Paused);
                break;
            case GameState.Paused when Controls.Pause || Controls.Confirm:
                Go(GameState.Playing);
                break;
            case GameState.Playing:
                _comboLeft -= Time.DeltaTime;
                Combo = _comboLeft > 0f ? Combo : 1;
                break;
            case GameState.Won or GameState.Lost when Controls.Confirm:
                NewGame();
                break;
        }
    }

    public void Play() => Go(GameState.Playing);

    public void NewGame()
    {
        s_playAtOnce = true;
        SceneManager.LoadScene(Arena);
    }

    /// <summary>An enemy is gone.</summary>
    public void AddScore(int points)
    {
        Score += points * Combo;
        (Combo, _comboLeft) = (Math.Min(5, Combo + 1), ComboSeconds);
    }

    public void AddHeart() => Hearts = Math.Min(StartHearts, Hearts + 1);

    public void LoseHeart()
    {
        Combo = 1;
        if (--Hearts <= 0)
        {
            End(GameState.Lost, LoseSound);
        }
    }

    public void Win()
    {
        Score += Hearts * 200;
        End(GameState.Won, WinSound);
    }

    /// <summary>Plays a sound once.</summary>
    public void PlaySound(AssetRef sound, float volume = 1f) => GetComponent<AudioSource>()?.PlayOneShot(sound, volume);

    private void End(GameState state, AssetRef sound)
    {
        Best = Math.Max(Best, Score);
        Save.Set("best", Best); // still there tomorrow, in a browser too
        PlaySound(sound);
        Go(state);
    }

    private void Go(GameState state)
    {
        State = state;
        Time.TimeScale = state == GameState.Playing ? 1f : 0f; // 0 stops everything that moves by Time.DeltaTime, physics too
    }
}

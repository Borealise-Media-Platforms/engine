using Borealise.Engine;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

public enum GameState
{
    Title,
    Playing,
    Paused,
    Won,
}

/// <summary>The rules: time, crystals and falls. Other scripts reach it as Game.Current.</summary>
public sealed class Game : Component
{
    /// <summary>This scene again: a new game loads it fresh.</summary>
    [AssetType(AssetTypes.Scene)]
    public AssetRef Course;

    /// <summary>Finishing within this many seconds is worth points, one hundred for each second to spare.</summary>
    public float ParSeconds = 90f;

    [AssetType(AssetTypes.Audio)]
    public AssetRef WinSound;

    private static bool s_playAtOnce; // "static" stays when the scene is loaded again

    public static Game Current { get; private set; } = null!;

    public static int Best { get; private set; }

    public GameState State { get; private set; }

    public bool IsPlaying => State == GameState.Playing;

    public float Seconds { get; private set; }

    public int Crystals { get; private set; }

    public int AllCrystals { get; private set; }

    public int Falls { get; private set; }

    public int Score { get; private set; }

    /// <summary>One star for the goal, one for every crystal, one for being fast.</summary>
    public int Stars => 1 + (Crystals == AllCrystals ? 1 : 0) + (Seconds <= ParSeconds ? 1 : 0);

    public override void Awake() => Current = this;

    public override void Start()
    {
        AllCrystals = GameObject.Scene.FindObjectsOfType<Crystal>().Count();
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
            case GameState.Playing when Controls.Restart:
            case GameState.Won when Controls.Confirm:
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
        }
    }

    public void Play() => Go(GameState.Playing);

    public void NewGame()
    {
        s_playAtOnce = true;
        SceneManager.LoadScene(Course);
    }

    public void AddCrystal() => Crystals++;

    public void AddFall() => Falls++;

    /// <summary>The marble is in the goal.</summary>
    public void ReachGoal()
    {
        Score = 1000 + (Crystals * 250) + ((int)MathF.Max(0f, ParSeconds - Seconds) * 100) - (Falls * 100);
        Best = Math.Max(Best, Score);
        PlaySound(WinSound);
        Go(GameState.Won);
    }

    /// <summary>Plays a sound once.</summary>
    public void PlaySound(AssetRef sound, float volume = 1f) => GetComponent<AudioSource>()?.PlayOneShot(sound, volume);

    private void Go(GameState state)
    {
        State = state;
        Time.TimeScale = state is GameState.Title or GameState.Paused ? 0f : 1f; // 0 stops everything that moves by Time.DeltaTime, physics too
    }
}

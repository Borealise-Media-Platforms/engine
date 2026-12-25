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

/// <summary>The rules: lanterns, hearts, winning and losing. Other scripts reach it as Game.Current.</summary>
public sealed class Game : Component
{
    /// <summary>This scene again: a new game loads it fresh.</summary>
    [AssetType(AssetTypes.Scene)]
    public AssetRef Island;

    public int StartHearts = 3;

    [AssetType(AssetTypes.Audio)]
    public AssetRef WinSound;

    private static bool s_playAtOnce; // "static" stays when the scene is loaded again

    public static Game Current { get; private set; } = null!;

    public GameState State { get; private set; }

    public bool IsPlaying => State == GameState.Playing;

    public int Hearts { get; private set; }

    public int Lit { get; private set; }

    public int Lanterns { get; private set; }

    public float Seconds { get; private set; }

    public bool AllLit => Lit == Lanterns;

    public override void Awake() => Current = this;

    public override void Start()
    {
        Hearts = StartHearts;
        Lanterns = GameObject.Scene.FindObjectsOfType<Lantern>().Count();
        Go(s_playAtOnce ? GameState.Playing : GameState.Title);
        s_playAtOnce = false;
    }

    public override void Update()
    {
        var (confirm, pause) = (Input.GetKeyDown(Key.Enter) || Input.GetGamepadButtonDown(GamepadButton.A), Input.GetKeyDown(Key.Escape) || Input.GetGamepadButtonDown(GamepadButton.Start));
        switch (State)
        {
            case GameState.Title when confirm:
            case GameState.Paused when confirm || pause:
                Go(GameState.Playing);
                break;
            case GameState.Playing when pause:
                Go(GameState.Paused);
                break;
            case GameState.Won or GameState.Lost when confirm:
                NewGame();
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
        SceneManager.LoadScene(Island);
    }

    public void AddLight() => Lit++;

    public void AddHeart() => Hearts++;

    public void LoseHeart()
    {
        Hearts--;
        if (Hearts <= 0)
        {
            Go(GameState.Lost);
        }
    }

    public void Win()
    {
        PlaySound(WinSound);
        Go(GameState.Won);
    }

    public void PlaySound(AssetRef sound, float volume = 1f) => GetComponent<AudioSource>()?.PlayOneShot(sound, volume);

    private void Go(GameState state)
    {
        State = state;
        Time.TimeScale = state == GameState.Playing ? 1f : 0f; // 0 stops everything, and the camera lets the mouse go
    }
}

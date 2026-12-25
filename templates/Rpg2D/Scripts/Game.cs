using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace {{Identifier}};

public enum GameState
{
    Title,
    Playing,
    Talking,
    Paused,
    Won,
    Lost,
}

/// <summary>What the game is doing now. There is one in every scene, on the object "Game"; other scripts reach it as Game.Current.</summary>
public sealed class Game : Component
{
    /// <summary>Where a new game begins.</summary>
    [AssetType(AssetTypes.Scene)]
    public AssetRef FirstScene;

    /// <summary>The game is won when this is true and nobody is talking anymore.</summary>
    public string WonWhen = "lantern_lit";

    [AssetType(AssetTypes.Audio)]
    public AssetRef TalkSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef WinSound;

    [AssetType(AssetTypes.Audio)]
    public AssetRef LoseSound;

    private static bool s_running; // "static" stays when the next scene is loaded
    private float _enjoy = 4f;
    private long _since;

    public static Game Current { get; private set; } = null!;

    public GameState State { get; private set; }

    public Dialog? Talk { get; private set; }

    public bool IsPlaying => State == GameState.Playing;

    /// <summary>False in the frame the game went on: the press that ended a conversation must not begin the next one.</summary>
    public bool TakesKeys => IsPlaying && Time.FrameCount > _since;

    public override void Awake() => Current = this;

    public override void Start()
    {
        Go(s_running ? GameState.Playing : GameState.Title);
        if (s_running)
        {
            Keep();
        }
    }

    public override void Update()
    {
        if (State == GameState.Playing && Story.Is(WonWhen))
        {
            _enjoy -= Time.DeltaTime; // a moment to look at it
            if (_enjoy <= 0f)
            {
                s_running = false;
                Save.Slot("game").Clear();
                Play(WinSound);
                Go(GameState.Won);
            }
        }
        else if (State is GameState.Playing or GameState.Paused && Controls.Pause)
        {
            Go(State == GameState.Playing ? GameState.Paused : GameState.Playing);
        }
    }

    public void NewGame()
    {
        Story.Begin();
        s_running = true;
        SceneManager.LoadScene(FirstScene);
    }

    /// <summary>Goes on where the player left off.</summary>
    public void Continue()
    {
        s_running = true;
        SceneManager.LoadScene($"Scenes/{Story.TakeUp()}.brls");
    }

    public void Resume() => Go(GameState.Playing);

    public void Begin(Dialog talk)
    {
        Talk = talk;
        if (talk.Over)
        {
            EndTalk(); // it only did something and said nothing
            return;
        }

        Play(TalkSound);
        Go(GameState.Talking);
    }

    public void EndTalk()
    {
        Talk = null;
        Go(GameState.Playing);
        Keep();
    }

    /// <summary>The hero was hit for the last time.</summary>
    public void Lose()
    {
        s_running = false;
        Play(LoseSound);
        Go(GameState.Lost);
    }

    /// <summary>Plays a sound once.</summary>
    public void Play(AssetRef sound) => GetComponent<AudioSource>()?.PlayOneShot(sound);

    private void Keep()
    {
        if (GameObject.Scene.FindActive<Hero>() is { } hero)
        {
            Story.Keep(GameObject.Scene.Name, (Vector2)hero.Transform.Position);
        }
    }

    private void Go(GameState state)
    {
        (State, _since) = (state, Time.FrameCount);
        Time.TimeScale = state == GameState.Playing ? 1f : 0f; // 0 stops everything that moves by Time.DeltaTime, physics too
    }
}

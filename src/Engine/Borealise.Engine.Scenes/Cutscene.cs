// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;

namespace Borealise.Engine;

/// <summary>What a step of a <see cref="Cutscene"/> does.</summary>
public enum CutsceneAction
{
    /// <summary>The thing goes to <see cref="CutsceneStep.Place"/>.</summary>
    Move,

    /// <summary>The thing becomes <see cref="CutsceneStep.Number"/> times the size it had when the scene began.</summary>
    Scale,

    /// <summary>The thing turns by so many degrees, against the clock.</summary>
    Turn,

    /// <summary>The thing becomes see-through: 0 is not there, 1 is all there.</summary>
    Fade,

    /// <summary>The camera goes to the thing, or to the place without one. With a number it shows that many units up and down from its middle.</summary>
    Camera,

    /// <summary>Text at the bottom of the screen while the step lasts.</summary>
    Say,

    /// <summary>The sound, from the thing's audio source.</summary>
    Sound,

    /// <summary>The thing plays the animation.</summary>
    Animate,
    Show,
    Hide,

    /// <summary>The text is a name in the <see cref="Story"/>, the number what it becomes.</summary>
    Remember,

    /// <summary>Tells the game: <see cref="Cutscene.Happened"/> with the text.</summary>
    Tell,
}

/// <summary>Something that can be seen through more or less: what <see cref="CutsceneAction.Fade"/> changes.</summary>
public interface IFades
{
    float Alpha { get; set; }
}

/// <summary>Plays an asset by its reference: a sound, an animation.</summary>
public interface IPlaysAsset
{
    /// <summary>The kind of asset (<see cref="AssetTypes"/>).</summary>
    string Plays { get; }

    void PlayAsset(AssetRef asset);
}

/// <summary>Moves the camera by itself: stands still during a <see cref="Cutscene"/> that does.</summary>
public interface IMovesCamera;

/// <summary>One thing that happens in a <see cref="Cutscene"/>.</summary>
public sealed class CutsceneStep
{
    public CutsceneAction Action { get; set; }

    /// <summary>Seconds from the beginning.</summary>
    public float At { get; set; }

    /// <summary>How long it takes; 0 is at once.</summary>
    public float Seconds { get; set; } = 1f;

    /// <summary>Who or what. None: the object with the cutscene.</summary>
    public GameObject? Target { get; set; }

    public Vector3 Place { get; set; }

    public float Number { get; set; } = 1f;

    public string Text { get; set; } = "";

    public AssetRef Asset { get; set; }

    public Ease Ease { get; set; } = Ease.InOut;

    [JsonIgnore]
    public float End => At + MathF.Max(0f, Seconds);

    /// <summary>Whether it happens over time, and not once.</summary>
    [JsonIgnore]
    public bool Lasts => Action is CutsceneAction.Move or CutsceneAction.Scale or CutsceneAction.Turn or CutsceneAction.Fade or CutsceneAction.Camera or CutsceneAction.Say;
}

/// <summary>
/// A scene that plays by itself: people walk, the camera looks around, something is said and heard. Each <see cref="CutsceneStep"/> has its
/// moment; the Timeline window of the editor shows them as bars and lets you look at any moment without playing the game.
/// <code>await GetComponent&lt;Cutscene&gt;().Play();   // the code goes on after it</code>
/// </summary>
[ComponentId("Borealise.Engine.Cutscene")]
public sealed class Cutscene : Component
{
    private static readonly List<Cutscene> Playing = [];
    private readonly List<Pose> _poses = [];
    private readonly List<Component> _held = [];
    private TaskCompletionSource? _done;
    private float _before;

    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<CutsceneStep> Steps { get; set; } = [];

    [SerializeField]
    public bool PlayOnStart { get; set; } = true;

    /// <summary>A name in the <see cref="Story"/>: once it is there the scene does not play on start again, and playing it to the end sets it.</summary>
    [SerializeField]
    public string OnlyOnce { get; set; } = "";

    /// <summary>Escape or a gamepad's Start goes to the end at once.</summary>
    [SerializeField]
    public bool CanSkip { get; set; } = true;

    /// <summary>Their scripts stand still meanwhile: the player, enemies.</summary>
    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<GameObject?> Hold { get; set; } = [];

    /// <summary>What <see cref="CutsceneAction.Tell"/> says, when it does.</summary>
    public event Action<string>? Happened;

    public bool IsPlaying { get; private set; }

    /// <summary>Where it is, in seconds.</summary>
    public float Time { get; private set; }

    /// <summary>How long it takes altogether.</summary>
    public float Length => Steps.Count == 0 ? 0f : Steps.Max(s => s.End);

    /// <summary>What is said now, translated; empty for nothing. The UI writes it at the bottom of the screen.</summary>
    public string Caption { get; private set; } = "";

    /// <summary>What the scene's cutscenes say now.</summary>
    public static string CaptionIn(Scene scene) => Playing.Find(c => c.Caption.Length > 0 && c.GameObject.Scene == scene)?.Caption ?? "";

    public override void Start()
    {
        if (PlayOnStart && (OnlyOnce.Length == 0 || Story.Get(OnlyOnce) == 0))
        {
            _ = Play();
        }
    }

    public override void Update()
    {
        if (!IsPlaying)
        {
            return;
        }

        if (CanSkip && Time > 0.3f && (Input.GetKeyDown(Key.Escape) || Input.GetGamepadButtonDown(GamepadButton.Start)))
        {
            Skip();
            return;
        }

        Advance(Time + Borealise.Engine.Time.DeltaTime);
    }

    public override void OnDisable() => Finish(ended: false);

    /// <summary>Plays it from the beginning. The task ends with it, also when it is skipped.</summary>
    public Task Play()
    {
        Finish(ended: false);
        Begin();
        (IsPlaying, _before) = (true, -1f);
        Playing.Add(this);
        _done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach (var thing in Hold)
        {
            HoldScripts(thing);
        }

        if (Steps.Exists(s => s.Action == CutsceneAction.Camera) && GameObject.Scene.MainCamera is { } camera)
        {
            HoldAll(camera.GameObject.Components.Where(c => c is IMovesCamera));
        }

        var done = _done.Task;
        Advance(0f);
        return done;
    }

    /// <summary>Goes to the end at once: everything stands where it would, sounds are left out.</summary>
    public void Skip()
    {
        if (IsPlaying)
        {
            Advance(MathF.Max(Length, Time), skipping: true);
        }
    }

    /// <summary>For the editor: remembers how everything stands, so that <see cref="Look"/> can show any moment and <see cref="PutBack"/> undo it.</summary>
    public void Begin()
    {
        _poses.Clear();
        Time = 0f;
        foreach (var steps in Steps.Where(s => TargetOf(s) is not null).GroupBy(s => TargetOf(s)!))
        {
            _poses.Add(new Pose(steps.Key, [.. steps.Select(s => s.Action)]));
        }
    }

    /// <summary>Everything as it is at that moment. Sounds, animations and what is remembered belong to playing and are left out.</summary>
    public void Look(float time)
    {
        Time = Math.Max(0f, time);
        foreach (var pose in _poses.Where(p => !p.Thing.IsDestroyed))
        {
            pose.Restore(shownToo: false);
        }

        Caption = "";
        foreach (var step in Steps.Where(s => s.At <= Time).OrderBy(s => s.At))
        {
            Apply(step, step.Seconds <= 0f ? 1f : Tween.At(step.Ease, (Time - step.At) / step.Seconds));
        }
    }

    /// <summary>Everything as it was at <see cref="Begin"/>.</summary>
    public void PutBack()
    {
        foreach (var pose in _poses.Where(p => !p.Thing.IsDestroyed))
        {
            pose.Restore(shownToo: true);
        }

        (Time, Caption) = (0f, "");
    }

    /// <summary>What a step is about; for the camera, the camera itself.</summary>
    public GameObject? TargetOf(CutsceneStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return step.Action == CutsceneAction.Camera ? GameObject.Scene.MainCamera?.GameObject : step.Target is { IsDestroyed: false } target ? target : GameObject;
    }

    private void Advance(float time, bool skipping = false)
    {
        Look(time);
        foreach (var step in Steps.Where(s => !s.Lasts && s.At > _before && s.At <= time).OrderBy(s => s.At).ToArray())
        {
            Do(step, skipping);
            if (!IsPlaying)
            {
                return; // the game stopped it
            }
        }

        _before = time;
        if (time >= Length)
        {
            Finish(ended: true);
        }
    }

    private void Apply(CutsceneStep step, float part)
    {
        if (TargetOf(step) is not { } target)
        {
            return;
        }

        var at = target.Transform;
        switch (step.Action)
        {
            case CutsceneAction.Move:
                at.Position += (step.Place - at.Position) * part;
                break;
            case CutsceneAction.Scale:
                var full = (_poses.Find(p => p.Thing == target)?.Scale ?? at.LocalScale) * step.Number;
                at.LocalScale += (full - at.LocalScale) * part;
                break;
            case CutsceneAction.Turn:
                at.Rotation2D += step.Number * part;
                break;
            case CutsceneAction.Fade:
                foreach (var look in target.Components.OfType<IFades>())
                {
                    look.Alpha += (step.Number - look.Alpha) * part;
                }

                break;
            case CutsceneAction.Camera:
                var to = step.Target is { IsDestroyed: false } seen ? seen.Transform.Position : step.Place;
                at.Position += (new Vector3(to.X, to.Y, at.Position.Z) - at.Position) * part;
                if (step.Number > 0f && target.GetComponent<Camera>() is { } camera)
                {
                    camera.OrthographicSize += (step.Number - camera.OrthographicSize) * part;
                }

                break;
            case CutsceneAction.Say when Time < step.End:
                Caption = Language.Text(step.Text);
                break;
        }
    }

    private void Do(CutsceneStep step, bool skipping)
    {
        var target = TargetOf(step)!;
        switch (step.Action)
        {
            case CutsceneAction.Sound when !skipping:
            case CutsceneAction.Animate:
                var kind = step.Action == CutsceneAction.Sound ? AssetTypes.Audio : AssetTypes.Animation;
                if (target.Components.OfType<IPlaysAsset>().FirstOrDefault(p => p.Plays == kind) is { } player)
                {
                    player.PlayAsset(step.Asset);
                }
                else
                {
                    Log.Warn($"{target.Name} has nothing that plays it: add {(step.Action == CutsceneAction.Sound ? "an AudioSource" : "a SpriteAnimator")}.");
                }

                break;
            case CutsceneAction.Show:
                target.SetActive(true);
                break;
            case CutsceneAction.Hide:
                if (target == GameObject)
                {
                    Finish(ended: true); // it cannot go on without its object
                }

                target.SetActive(false);
                break;
            case CutsceneAction.Remember when step.Text.Length > 0:
                Story.Set(step.Text, (int)step.Number);
                break;
            case CutsceneAction.Tell:
                Happened?.Invoke(step.Text);
                break;
        }
    }

    private void Finish(bool ended)
    {
        if (!IsPlaying)
        {
            return;
        }

        (IsPlaying, Caption) = (false, "");
        Playing.Remove(this);
        foreach (var component in _held.Where(c => !c.IsDestroyed))
        {
            component.Enabled = true;
        }

        _held.Clear();
        if (ended && OnlyOnce.Length > 0)
        {
            Story.Set(OnlyOnce);
        }

        _done?.TrySetResult();
    }

    /// <summary>The game's own components: what the engine brought goes on, so that they are still seen and animated.</summary>
    private void HoldScripts(GameObject? thing)
    {
        if (thing is { IsDestroyed: false })
        {
            HoldAll(thing.Components.Where(c => c != this && c.GetType().Assembly.GetName().Name?.StartsWith("Borealise.Engine", StringComparison.Ordinal) != true));
        }
    }

    private void HoldAll(IEnumerable<Component> components)
    {
        foreach (var component in components.Where(c => c.Enabled).ToArray())
        {
            component.Enabled = false;
            _held.Add(component);
        }
    }

    /// <summary>How something stood before the scene. Only what the scene changes about it is put back: the rest goes its own way.</summary>
    private sealed class Pose(GameObject thing, HashSet<CutsceneAction> actions)
    {
        private readonly bool _active = thing.ActiveSelf;
        private readonly Vector3 _place = thing.Transform.LocalPosition;
        private readonly Quaternion _turn = thing.Transform.LocalRotation;
        private readonly float? _view = thing.GetComponent<Camera>()?.OrthographicSize;
        private readonly (IFades Look, float Alpha)[] _looks = [.. thing.Components.OfType<IFades>().Select(f => (f, f.Alpha))];

        public GameObject Thing { get; } = thing;

        public Vector3 Scale { get; } = thing.Transform.LocalScale;

        public void Restore(bool shownToo)
        {
            if (actions.Contains(CutsceneAction.Move) || actions.Contains(CutsceneAction.Camera))
            {
                Thing.Transform.LocalPosition = _place;
            }

            if (actions.Contains(CutsceneAction.Turn))
            {
                Thing.Transform.LocalRotation = _turn;
            }

            if (actions.Contains(CutsceneAction.Scale))
            {
                Thing.Transform.LocalScale = Scale;
            }

            foreach (var (look, alpha) in actions.Contains(CutsceneAction.Fade) ? _looks : [])
            {
                look.Alpha = alpha;
            }

            if (actions.Contains(CutsceneAction.Camera) && _view is { } view && Thing.GetComponent<Camera>() is { } camera)
            {
                camera.OrthographicSize = view;
            }

            if (shownToo && (actions.Contains(CutsceneAction.Show) || actions.Contains(CutsceneAction.Hide)))
            {
                Thing.SetActive(_active);
            }
        }
    }
}

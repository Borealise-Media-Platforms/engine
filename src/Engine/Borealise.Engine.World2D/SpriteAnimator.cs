// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// Plays <c>.brlsanim</c> clips on the <see cref="SpriteRenderer"/> of its GameObject by switching its texture and
/// source rectangle. Game code switches clips with <see cref="Play(AssetRef, bool)"/>; calling it every frame with the
/// clip that is already playing does nothing, so state logic can simply say what should be shown.
/// </summary>
[ComponentId("Borealise.Engine.SpriteAnimator")]
public sealed partial class SpriteAnimator : Component, IPlaysAsset
{
    private readonly Dictionary<Guid, SpriteAnimationClip?> _clips = [];
    private int _revision;
    private SpriteAnimationClip? _current;
    private AssetRef _currentRef;
    private Vector2? _ownPivot; // the renderer's, while a clip moves it

    /// <summary>Clip played on start (and by <see cref="Play()"/>).</summary>
    [SerializeField]
    [AssetType(AssetTypes.Animation)]
    public AssetRef Clip { get; set; }

    /// <summary>Playback speed multiplier; negative plays backwards.</summary>
    [SerializeField]
    public float Speed { get; set; } = 1f;

    [SerializeField]
    public bool PlayOnStart { get; set; } = true;

    public bool IsPlaying { get; private set; }

    /// <summary>The clip being shown, or <see cref="AssetRef.None"/>.</summary>
    public AssetRef CurrentClip => _currentRef;

    /// <summary>Index into the current clip's frames.</summary>
    public int Frame { get; private set; }

    /// <summary>Seconds since the current clip started (scaled by <see cref="Speed"/>).</summary>
    public float PlaybackTime { get; private set; }

    /// <summary>
    /// A frame with a name in the clip's <c>"events"</c> shows: a step, the moment a sword hits. Components on the same object hear it through
    /// <see cref="IAnimationEvents"/> too.
    /// </summary>
    public event Action<string>? FrameEvent;

    /// <summary><see cref="FrameEvent"/> with the value the frame has.</summary>
    public event Action<AnimationEvent>? FrameEventWithValue;

    /// <summary>Raised when a non-looping clip reaches its last frame.</summary>
    public event Action<SpriteAnimator>? Finished;

    /// <summary>Seconds of one round of the current clip at speed 1; 0 without one.</summary>
    public float Duration => _current?.Duration ?? 0f;

    /// <summary>Whether the current clip starts again at its end.</summary>
    public bool IsLooping => _current is { Loop: true } && !_once;

    public override void Start()
    {
        if (PlayOnStart && !Clip.IsNone)
        {
            Play(Clip);
        }
    }

    /// <summary>Restarts <see cref="Clip"/>.</summary>
    public void Play() => Play(Clip, restart: true);

    /// <summary>Shows <paramref name="clip"/>; keeps its progress if it is already playing, unless <paramref name="restart"/>.</summary>
    public void Play(AssetRef clip, bool restart = false) => Play(clip, restart, once: false);

    /// <param name="once">Stops at the end of a clip that loops, too.</param>
    internal void Play(AssetRef clip, bool restart, bool once)
    {
        if (!restart && IsPlaying && clip == _currentRef)
        {
            return;
        }

        if (Load(clip) is not { } loaded)
        {
            return;
        }

        _current = loaded;
        _currentRef = clip;
        _once = once;
        PlaybackTime = 0f;
        Frame = 0;
        IsPlaying = true;
        Apply();
        _told = -1;
    }

    string IPlaysAsset.Plays => AssetTypes.Animation;

    void IPlaysAsset.PlayAsset(AssetRef asset) => Play(asset, restart: true);

    /// <summary>Freezes on the current frame; <see cref="Resume"/> continues.</summary>
    public void Pause() => IsPlaying = false;

    public void Resume() => IsPlaying = _current is not null;

    /// <summary>Stops and shows the first frame.</summary>
    public void Stop()
    {
        IsPlaying = false;
        PlaybackTime = 0f;
        Frame = 0;
        if (_current is not null)
        {
            Apply();
        }
    }

    public override void Update()
    {
        if (!IsPlaying || _current is not { } clip)
        {
            return;
        }

        if (GameObject.Scene.TextAssets is { } reader && reader.Revision != _revision && Load(_currentRef) is { } edited)
        {
            _current = clip = edited; // changed in the editor while the game runs: on from the same time
        }

        PlaybackTime += Time.DeltaTime * Speed;
        // Backwards the end comes first.
        var time = PlaybackTime >= 0f ? PlaybackTime : IsLooping ? clip.Duration - (-PlaybackTime % clip.Duration) : clip.Duration + PlaybackTime;
        Frame = clip.FrameOfStep(clip.StepAt(time, IsLooping));
        Apply();
        Tell(clip);
        if (_current != clip)
        {
            return; // what heard an event plays another one now
        }

        if (!IsLooping && MathF.Abs(PlaybackTime) >= clip.Duration)
        {
            IsPlaying = false;
            Finished?.Invoke(this);
        }
    }

    private bool _once;
    private long _told = -1; // the last frame since the start whose event was told, counted through the loops

    private void Tell(SpriteAnimationClip clip)
    {
        if (clip.Events.Count == 0 || Speed <= 0f)
        {
            return;
        }

        var now = clip.StepAt(PlaybackTime, IsLooping);
        for (var frame = Math.Max(_told + 1, now - clip.Steps + 1); frame <= now && _current == clip; frame++) // none is skipped when a frame of the game takes long
        {
            _told = frame;
            if (!clip.Events.TryGetValue(clip.FrameOfStep(frame), out var said))
            {
                continue;
            }

            FrameEvent?.Invoke(said.Name);
            FrameEventWithValue?.Invoke(said);
            foreach (var handler in GameObject.Components.OfType<IAnimationEvents>().ToArray())
            {
                handler.OnAnimationEvent(said);
            }
        }
    }

    private void Apply()
    {
        if (GameObject.GetComponent<SpriteRenderer>() is { } renderer)
        {
            renderer.Texture = new AssetRef(_current!.Texture);
            renderer.SourceRect = _current.FrameRect(Frame);
            if (_current.PivotOf(Frame) is { } pivot)
            {
                _ownPivot ??= renderer.Pivot;
                // A mirrored picture is held at the mirrored place: a foot stays where it is when the hero turns round.
                var scale = Transform.LossyScale;
                renderer.Pivot = new Vector2(renderer.FlipX ^ (scale.X < 0f) ? 1f - pivot.X : pivot.X, renderer.FlipY ^ (scale.Y < 0f) ? 1f - pivot.Y : pivot.Y);
            }
            else if (_ownPivot is { } own)
            {
                (renderer.Pivot, _ownPivot) = (own, null);
            }
        }
    }

    /// <summary>Parsed clip, cached per animator; null (logged once) if missing or invalid.</summary>
    private SpriteAnimationClip? Load(AssetRef clip)
    {
        if (clip.IsNone)
        {
            return null;
        }

        if (GameObject.Scene.TextAssets is { } assets && assets.Revision != _revision)
        {
            _revision = assets.Revision;
            _clips.Clear();
        }

        if (_clips.TryGetValue(clip.Guid, out var cached))
        {
            return cached;
        }

        SpriteAnimationClip? parsed = null;
        try
        {
            var reader = GameObject.Scene.TextAssets ?? throw new InvalidOperationException("The scene has no text asset reader; the host must set Scene.TextAssets.");
            parsed = SpriteAnimationClip.Parse(reader.ReadText(clip, AssetTypes.Animation), clip.ToString());
        }
        catch (Exception ex) when (ex is InvalidOperationException or SerializationException)
        {
            LogClipFailed(GameObject.Scene.Logger, ex, clip.ToString(), GameObject.Name);
        }

        _clips[clip.Guid] = parsed;
        return parsed;
    }

    [LoggerMessage(EventId = 2300, Level = LogLevel.Error, Message = "Animation clip {Clip} on '{Owner}' could not be loaded")]
    private static partial void LogClipFailed(ILogger logger, Exception exception, string clip, string owner);
}

/// <summary>
/// Implemented by components that want to hear the named frames of the <see cref="SpriteAnimator"/> on their object. One of the two is
/// enough: the name alone, or the event with its value.
/// </summary>
public interface IAnimationEvents
{
    void OnAnimationEvent(string name)
    {
    }

    void OnAnimationEvent(AnimationEvent said) => OnAnimationEvent(said.Name);
}

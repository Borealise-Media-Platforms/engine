// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.CompilerServices;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.ECS;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>How a change gets from its start to its end.</summary>
public enum Ease
{
    Linear,

    /// <summary>Starts slowly.</summary>
    In,

    /// <summary>Ends slowly: what most things look best with.</summary>
    Out,

    /// <summary>Both: for things that go to and fro.</summary>
    InOut,

    /// <summary>Goes a little too far and comes back.</summary>
    Back,

    /// <summary>Falls and bounces.</summary>
    Bounce,

    /// <summary>Swings around the end like a spring.</summary>
    Elastic,
}

/// <summary>
/// A change over time: <c>door.Transform.MoveTo(open, 0.5f)</c>. It belongs to its object and ends with it. Awaited in a component, the code
/// goes on once it is done, so one thing after another is just one line after another:
/// <code>
/// await Transform.MoveTo(up, 0.4f, Ease.Out);
/// await Transform.ScaleTo(1.3f, 0.1f);
/// </code>
/// When it is stopped, or another one takes over, the code goes on at once. When its object goes, the code ends there as with <see cref="Wait"/>.
/// </summary>
public sealed class Tween
{
    private Action? _goOn;
    private bool _ended;
    private readonly Action<float> _apply;
    private readonly float _seconds;
    private readonly Ease _ease;
    private float _time;
    private int _left = 1;
    private bool _back, _unscaled;
    private Action? _then;

    internal Tween(GameObject owner, string what, float seconds, Ease ease, Action<float> apply) => (Owner, What, _seconds, _ease, _apply) = (owner, what, MathF.Max(seconds, 0f), ease, apply);

    /// <summary>Whether it still goes on.</summary>
    public bool IsRunning { get; private set; } = true;

    internal GameObject Owner { get; }

    /// <summary>What it changes: a new one of the same kind takes over.</summary>
    internal string What { get; }

    /// <summary>Waits before it begins.</summary>
    public Tween After(float seconds)
    {
        _time = -MathF.Max(seconds, 0f);
        return this;
    }

    /// <summary>Again and again; 0 for ever. <paramref name="andBack"/>: every second time the other way.</summary>
    public Tween Loop(int times = 0, bool andBack = true)
    {
        (_left, _back) = (times <= 0 ? int.MaxValue : times, andBack);
        return this;
    }

    /// <summary>Goes on while the game is paused (<c>Time.TimeScale</c> 0): menus.</summary>
    public Tween WhilePaused()
    {
        _unscaled = true;
        return this;
    }

    /// <summary>Runs once it is done.</summary>
    public Tween Then(Action action)
    {
        _then += action;
        return this;
    }

    /// <summary>Stops it where it is. <see cref="Then"/> does not run.</summary>
    public void Stop()
    {
        IsRunning = false;
        TakeBack?.Invoke();
        GoOn();
    }

    /// <summary>Its object is gone, and the code that awaits it ends.</summary>
    internal void End()
    {
        (IsRunning, _ended) = (false, true);
        var ends = _goOn;
        _goOn = null;
        if (ends is not null)
        {
            Owner.Scene.RunGameCode(ends, nameof(Tween), What, Owner.Name);
        }
    }

    /// <summary>What awaits it goes on with the next frame.</summary>
    private void GoOn()
    {
        if (_goOn is { } next)
        {
            _goOn = null;
            Owner.Scene.Post(next);
        }
    }

    /// <summary>For what is added on top of where the object is (a shake): takes it off again. Such tweens run after all others.</summary>
    internal Action? TakeBack { get; init; }

    /// <summary>It goes on only while this says so.</summary>
    internal Func<bool>? While { get; set; }

    public Awaiter GetAwaiter() => new(this);

    /// <summary>For <c>await</c>.</summary>
    public readonly struct Awaiter(Tween tween) : ICriticalNotifyCompletion, IEquatable<Awaiter>
    {
        private readonly Tween _tween = tween;

        public bool IsCompleted => !_tween.IsRunning;

        /// <exception cref="WaitEndedException">Its object is gone.</exception>
        public void GetResult()
        {
            if (_tween._ended)
            {
                throw new WaitEndedException();
            }
        }

        public void OnCompleted(Action continuation) => UnsafeOnCompleted(continuation);

        public void UnsafeOnCompleted(Action continuation)
        {
            _tween._goOn += continuation;
            if (!_tween.IsRunning)
            {
                _tween.GoOn();
            }
        }

        public bool Equals(Awaiter other) => _tween == other._tween;

        public override bool Equals(object? obj) => obj is Awaiter other && Equals(other);

        public override int GetHashCode() => _tween.GetHashCode();

        public static bool operator ==(Awaiter left, Awaiter right) => left.Equals(right);

        public static bool operator !=(Awaiter left, Awaiter right) => !left.Equals(right);
    }

    /// <summary>How far along the way a part of the time is, 0 to 1 (<see cref="Ease.Back"/> and <see cref="Ease.Elastic"/> go past 1).</summary>
    public static float At(Ease ease, float part)
    {
        var t = Math.Clamp(part, 0f, 1f);
        switch (ease)
        {
            case Ease.In: return t * t * t;
            case Ease.Out: return 1f - MathF.Pow(1f - t, 3f);
            case Ease.InOut: return t < 0.5f ? 4f * t * t * t : 1f - (MathF.Pow((-2f * t) + 2f, 3f) / 2f);
            case Ease.Back: return 1f + (2.70158f * MathF.Pow(t - 1f, 3f)) + (1.70158f * MathF.Pow(t - 1f, 2f));
            case Ease.Elastic: return t is 0f or 1f ? t : (MathF.Pow(2f, -10f * t) * MathF.Sin(((t * 10f) - 0.75f) * (2f * MathF.PI / 3f))) + 1f;
            case Ease.Bounce:
                const float Height = 7.5625f, Step = 2.75f;
                return t < 1f / Step ? Height * t * t
                    : t < 2f / Step ? (Height * (t -= 1.5f / Step) * t) + 0.75f
                    : t < 2.5f / Step ? (Height * (t -= 2.25f / Step) * t) + 0.9375f
                    : (Height * (t -= 2.625f / Step) * t) + 0.984375f;
            default: return t;
        }
    }

    internal void Update(FrameTime time)
    {
        if (!IsRunning || !Owner.ActiveInHierarchy || While?.Invoke() == false)
        {
            return;
        }

        _time += _unscaled ? time.UnscaledDeltaTime : time.DeltaTime;
        if (_time < 0f)
        {
            return;
        }

        while (_time >= _seconds)
        {
            if (_left != int.MaxValue)
            {
                _left--;
            }

            if (_left <= 0)
            {
                IsRunning = false;
                Apply(1f);
                _then?.Invoke();
                GoOn();
                return;
            }

            _turned ^= _back;
            _time -= _seconds;
            if (_seconds <= 0f)
            {
                break; // for ever in no time: once a frame
            }
        }

        Apply(_seconds <= 0f ? 1f : _time / _seconds);
    }

    private bool _turned;

    private void Apply(float part)
    {
        var at = At(_ease, _turned ? 1f - part : part);
        _apply(at);
    }
}

/// <summary>The tweens of a scene.</summary>
internal sealed class TweenSystem(Scene scene) : GameSystem
{
    private readonly List<Tween> _tweens = [];
    private readonly List<Tween> _new = [];

    public static TweenSystem For(Scene scene)
    {
        if (scene.Systems.Get<TweenSystem>() is not { } system)
        {
            scene.Systems.Add(system = new TweenSystem(scene));
        }

        return system;
    }

    public void Add(Tween tween)
    {
        foreach (var other in _tweens.Concat(_new))
        {
            if (other.Owner == tween.Owner && other.What == tween.What)
            {
                other.Stop();
            }
        }

        _new.Add(tween);
    }

    public void Stop(GameObject owner)
    {
        foreach (var tween in _tweens.Concat(_new).Where(t => t.Owner == owner))
        {
            tween.Stop();
        }
    }

    /// <summary>The object is gone.</summary>
    public void End(GameObject owner)
    {
        for (var i = 0; i < _tweens.Count + _new.Count; i++)
        {
            var tween = i < _tweens.Count ? _tweens[i] : _new[i - _tweens.Count];
            if (tween.Owner == owner && tween.IsRunning)
            {
                tween.End();
            }
        }
    }

    /// <summary>Hands over what changes the objects that are in <paramref name="target"/> by now.</summary>
    public void MoveTo(Scene target)
    {
        var moved = _tweens.Concat(_new).Where(t => t.IsRunning && !t.Owner.IsDestroyed && t.Owner.Scene == target).ToList();
        if (moved.Count > 0)
        {
            For(target)._new.AddRange(moved);
            _tweens.RemoveAll(moved.Contains);
            _new.RemoveAll(moved.Contains);
        }
    }

    public override void Update(World world, FrameTime time)
    {
        _tweens.AddRange(_new);
        _new.Clear();
        foreach (var shake in _tweens.Where(t => t.TakeBack is not null && !t.Owner.IsDestroyed))
        {
            shake.TakeBack!();
        }

        foreach (var tween in _tweens.OrderBy(t => t.TakeBack is null ? 0 : 1))
        {
            if (tween.Owner.IsDestroyed)
            {
                tween.End();
            }
            else if (tween.Owner.Scene == scene) // else it left during this frame, and the change with it
            {
                scene.RunGameCode(() => tween.Update(time), nameof(Tween), tween.What, tween.Owner.Name);
            }
        }

        _tweens.RemoveAll(t => !t.IsRunning);
    }
}

/// <summary>Changes over time for every object (<see cref="Tween"/>).</summary>
public static class Tweens
{
    /// <summary>Moves it there; <paramref name="to"/> is a place in the world.</summary>
    public static Tween MoveTo(this Transform transform, Vector3 to, float seconds, Ease ease = Ease.Out)
    {
        var from = Of(transform).Position;
        return Change(transform.GameObject, "move", seconds, t => transform.Position = from + ((to - from) * t), ease);
    }

    /// <inheritdoc cref="MoveTo(Transform, Vector3, float, Ease)"/>
    public static Tween MoveTo(this Transform transform, Vector2 to, float seconds, Ease ease = Ease.Out) => MoveTo(transform, new Vector3(to.X, to.Y, Of(transform).Position.Z), seconds, ease);

    /// <summary>Moves it by so much from where it is.</summary>
    public static Tween MoveBy(this Transform transform, Vector3 by, float seconds, Ease ease = Ease.Out) => MoveTo(transform, Of(transform).Position + by, seconds, ease);

    /// <inheritdoc cref="MoveBy(Transform, Vector3, float, Ease)"/>
    public static Tween MoveBy(this Transform transform, Vector2 by, float seconds, Ease ease = Ease.Out) => MoveBy(transform, new Vector3(by.X, by.Y, 0f), seconds, ease);

    /// <summary>Scales it to so many times its size.</summary>
    public static Tween ScaleTo(this Transform transform, Vector3 to, float seconds, Ease ease = Ease.Out)
    {
        var from = Of(transform).LocalScale;
        return Change(transform.GameObject, "scale", seconds, t => transform.LocalScale = from + ((to - from) * t), ease);
    }

    /// <inheritdoc cref="ScaleTo(Transform, Vector3, float, Ease)"/>
    public static Tween ScaleTo(this Transform transform, float to, float seconds, Ease ease = Ease.Out) => ScaleTo(transform, new Vector3(to, to, to), seconds, ease);

    /// <summary>Turns it by so many degrees in 2D, against the clock.</summary>
    public static Tween TurnBy(this Transform transform, float degrees, float seconds, Ease ease = Ease.Out)
    {
        var from = Of(transform).Rotation2D;
        return Change(transform.GameObject, "turn", seconds, t => transform.Rotation2D = from + (degrees * t), ease);
    }

    /// <summary>Shakes it around where it stands, less and less: something was hit. It can move at the same time.</summary>
    public static Tween Shake(this Transform transform, float cells, float seconds)
    {
        var (dice, added) = (new Random(), Vector3.Zero);
        void Add(Vector3 much)
        {
            if (much != added && !transform.IsDestroyed)
            {
                (transform.LocalPosition, added) = (transform.LocalPosition - added + much, much);
            }
        }

        var tween = new Tween(Of(transform).GameObject, "shake", seconds, Ease.Linear, t => Add(new Vector3(dice.NextSingle() - 0.5f, dice.NextSingle() - 0.5f, 0f) * (2f * cells * (1f - t)))) { TakeBack = () => Add(Vector3.Zero) };
        TweenSystem.For(transform.GameObject.Scene).Add(tween);
        return tween;
    }

    /// <summary>Any change of your own: <paramref name="apply"/> gets 0 to 1. One of the same <paramref name="what"/> on the object takes over from the last.</summary>
    public static Tween Change(this GameObject owner, string what, float seconds, Action<float> apply, Ease ease = Ease.Out)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(apply);
        var tween = new Tween(owner, what, seconds, ease, apply);
        TweenSystem.For(owner.Scene).Add(tween);
        return tween;
    }

    /// <summary>Stops everything that changes this object.</summary>
    public static void StopTweens(this GameObject owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        TweenSystem.For(owner.Scene).Stop(owner);
    }

    private static Transform Of(Transform transform) => transform ?? throw new ArgumentNullException(nameof(transform));
}

/// <summary>
/// Moves, turns and scales its object by itself, without code: a coin that floats, a saw that spins, a title that breathes. The movement
/// starts from where the object stands.
/// </summary>
[ComponentId("Borealise.Engine.TweenMotion")]
public sealed class TweenMotion : Component
{
    [SerializeField]
    public Vector3 Move { get; set; }

    /// <summary>Degrees.</summary>
    [SerializeField]
    public float Turn { get; set; }

    /// <summary>1 keeps its size, 1.2 makes it a fifth larger.</summary>
    [SerializeField]
    public float Scale { get; set; } = 1f;

    [SerializeField]
    public float Seconds { get; set; } = 1f;

    /// <summary>Several alike look better when each starts at another moment.</summary>
    [SerializeField]
    public float StartAfter { get; set; }

    [SerializeField]
    public Ease Ease { get; set; } = Ease.InOut;

    /// <summary>For ever, or once.</summary>
    [SerializeField]
    public bool Repeat { get; set; } = true;

    /// <summary>Every second time the other way; without it, it starts over: a wheel.</summary>
    [SerializeField]
    public bool AndBack { get; set; } = true;

    public override void Start()
    {
        if (Move != Vector3.Zero)
        {
            var from = Transform.LocalPosition;
            Transform.Position += Move;
            var to = Transform.LocalPosition; // beside its parent, which may move as well
            Transform.LocalPosition = from;
            Run(GameObject.Change("move", Seconds, t => Transform.LocalPosition = from + ((to - from) * t), Ease));
        }

        if (Turn != 0f)
        {
            Run(Transform.TurnBy(Turn, Seconds, Ease));
        }

        if (Scale != 1f)
        {
            Run(Transform.ScaleTo(Transform.LocalScale * Scale, Seconds, Ease));
        }
    }

    private void Run(Tween tween)
    {
        tween.After(StartAfter);
        tween.While = () => IsActiveAndEnabled;
        if (Repeat)
        {
            tween.Loop(0, AndBack);
        }
    }
}

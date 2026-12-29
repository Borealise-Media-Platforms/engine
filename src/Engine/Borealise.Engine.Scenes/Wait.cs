// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.ECS;
using Borealise.Engine.Scenes;

namespace Borealise.Engine;

/// <summary>
/// Waiting in the middle of a method, for as long as a component lives:
/// <code>
/// public override async void Start()
/// {
///     await Wait.Seconds(this, 2f);
///     await Wait.Until(this, () => _open);
///     GameObject.Destroy();
/// }
/// </code>
/// The first word says whose waiting it is. When that component goes, the method ends where it waits; its <c>finally</c> and <c>using</c> blocks
/// still run. While the component or its object is switched off, the waiting stands still. A new scene ends it too, except on objects that stay.
/// </summary>
public static class Wait
{
    /// <summary>Seconds of the game: they stand still while it is paused and follow <see cref="Time.TimeScale"/>.</summary>
    public static WaitFor Seconds(Component owner, float seconds) => New(owner, WaitKind.Seconds, seconds);

    /// <summary>Seconds of the clock on the wall, also while the game is paused.</summary>
    public static WaitFor RealSeconds(Component owner, float seconds) => New(owner, WaitKind.RealSeconds, seconds);

    /// <summary>Until <paramref name="condition"/> says true; asked once a frame, also while the game is paused.</summary>
    public static WaitFor Until(Component owner, Func<bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return New(owner, WaitKind.Until, 0f, condition);
    }

    /// <summary>Goes on at the start of the next frame.</summary>
    public static WaitFor NextFrame(Component owner) => New(owner, WaitKind.Seconds, 0f);

    /// <summary>Goes on in the next step of the physics, before the bodies move: for forces and speeds.</summary>
    public static WaitFor FixedUpdate(Component owner) => New(owner, WaitKind.Step, 0f);

    /// <summary>Ends everything <paramref name="owner"/> waits for: the methods end where they wait.</summary>
    public static void Stop(Component owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        owner.GameObject.Scene.Waits?.End(owner);
    }

    private static WaitFor New(Component owner, WaitKind kind, float seconds, Func<bool>? condition = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var wait = new WaitFor(owner, kind, seconds, condition);
        if (owner.IsDestroyed)
        {
            wait.Finish(ended: true);
        }
        else
        {
            WaitSystem.For(owner.GameObject.Scene).Add(wait);
        }

        return wait;
    }
}

/// <summary>Thrown where a method waits when its waiting ends early: the component is gone, or <see cref="Wait.Stop"/>. Nobody needs to catch it, and the console does not show it.</summary>
public sealed class WaitEndedException : OperationCanceledException
{
    public WaitEndedException()
        : base("What waited is gone.")
    {
    }

    public WaitEndedException(string message)
        : base(message)
    {
    }

    public WaitEndedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

internal enum WaitKind : byte
{
    Seconds,
    RealSeconds,
    Until,
    Step,
}

/// <summary>What <see cref="Wait"/> gives to <c>await</c>.</summary>
public sealed class WaitFor : ICriticalNotifyCompletion
{
    private readonly WaitKind _kind;
    private readonly Func<bool>? _condition;
    private Action? _then;
    private ExceptionDispatchInfo? _error;
    private float _left;
    private bool _ended;

    internal WaitFor(Component owner, WaitKind kind, float seconds, Func<bool>? condition) => (Owner, _kind, _left, _condition) = (owner, kind, seconds, condition);

    internal Component Owner { get; }

    /// <summary>The step it began in.</summary>
    internal long Step { get; set; }

    /// <summary>It began in a step of the frame that comes next: the time of that frame is over already.</summary>
    internal bool SkipsFrame { get; set; }

    public bool IsCompleted { get; private set; }

    public WaitFor GetAwaiter() => this;

    /// <exception cref="WaitEndedException">It ended early.</exception>
    public void GetResult()
    {
        _error?.Throw();
        if (_ended)
        {
            throw new WaitEndedException();
        }
    }

    public void OnCompleted(Action continuation) => UnsafeOnCompleted(continuation);

    public void UnsafeOnCompleted(Action continuation)
    {
        ArgumentNullException.ThrowIfNull(continuation);
        if (IsCompleted)
        {
            continuation();
        }
        else
        {
            _then += continuation;
        }
    }

    internal bool IsOverIn(FrameTime frame)
    {
        switch (_kind)
        {
            case WaitKind.Seconds or WaitKind.RealSeconds:
                _left -= _kind == WaitKind.Seconds ? frame.DeltaTime : frame.UnscaledDeltaTime;
                return _left <= 1e-5f;
            case WaitKind.Until:
                try
                {
                    return _condition!();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    _error = ExceptionDispatchInfo.Capture(ex); // belongs to the method that waits
                    return true;
                }

            default:
                return false;
        }
    }

    internal bool IsOverAt(long step) => _kind == WaitKind.Step && step > Step;

    internal void Finish(bool ended)
    {
        if (!IsCompleted)
        {
            (IsCompleted, _ended) = (true, ended);
            var then = _then;
            _then = null;
            then?.Invoke();
        }
    }
}

/// <summary>What the components of a scene wait for, and what is to be destroyed later.</summary>
internal sealed class WaitSystem : GameSystem
{
    private readonly Scene _scene;
    private readonly List<WaitFor> _waits = [];
    private readonly List<(object Target, float Left)> _doomed = [];
    private long _step;

    private WaitSystem(Scene scene) => _scene = scene;

    /// <summary>Before the physics.</summary>
    public override int Order => -1000;

    public static WaitSystem For(Scene scene)
    {
        if (scene.Waits is not { } system)
        {
            scene.Waits = system = new WaitSystem(scene);
            scene.Systems.Add(system);
        }

        return system;
    }

    public void Add(WaitFor wait)
    {
        (wait.Step, wait.SkipsFrame) = (_step, _scene.StepsBeforeFrame);
        _waits.Add(wait);
        wait.Owner.Waits = true;
    }

    public void Doom(object target, float seconds) => _doomed.Add((target, seconds));

    /// <summary>The component is gone, or wants no more of it.</summary>
    public void End(Component owner)
    {
        for (var i = _waits.Count - 1; i >= 0; i--)
        {
            if (i < _waits.Count && _waits[i] is { IsCompleted: false } wait && wait.Owner == owner)
            {
                Finish(wait, ended: true);
            }
        }
    }

    /// <summary>The scene is over: nothing here may keep its code in memory.</summary>
    public void Clear()
    {
        _waits.Clear();
        _doomed.Clear();
    }

    /// <summary>Hands over what belongs to the objects that are in <paramref name="target"/> by now.</summary>
    public void MoveTo(Scene target)
    {
        var moved = _waits.Where(w => !w.IsCompleted && !w.Owner.IsDestroyed && w.Owner.GameObject.Scene == target).ToList();
        var doomed = _doomed.Where(d => SceneOf(d.Target) == target).ToList();
        if (moved.Count + doomed.Count == 0)
        {
            return;
        }

        var there = For(target);
        moved.ForEach(there.Add);
        there._doomed.AddRange(doomed);
        _waits.RemoveAll(moved.Contains);
        _doomed.RemoveAll(doomed.Contains);
    }

    public override void BeginUpdate(World world, FrameTime time)
    {
        for (var i = _doomed.Count - 1; i >= 0; i--)
        {
            var (target, left) = _doomed[i];
            left -= time.DeltaTime;
            _doomed[i] = (target, left);
            if (left > 1e-5f && SceneOf(target) is not null)
            {
                continue;
            }

            _doomed.RemoveAt(i);
            if (target is GameObject gameObject)
            {
                _scene.Destroy(gameObject);
            }
            else
            {
                _scene.Destroy((Component)target);
            }
        }

        Go(wait =>
        {
            if (wait.SkipsFrame)
            {
                wait.SkipsFrame = false;
                return false;
            }

            return wait.IsOverIn(time);
        });
    }

    public override void BeginFixedUpdate(World world) => _step++;

    public override void FixedUpdate(World world, float fixedDeltaTime) => Go(wait => wait.IsOverAt(_step));

    private void Go(Predicate<WaitFor> isOver)
    {
        // What a method waits for next is added behind and has its turn in the next frame.
        var count = _waits.Count;
        for (var i = 0; i < count && i < _waits.Count; i++)
        {
            var wait = _waits[i];
            if (!wait.IsCompleted && wait.Owner.IsActiveAndEnabled && isOver(wait))
            {
                Finish(wait, ended: false);
            }
        }

        _waits.RemoveAll(static w => w.IsCompleted);
    }

    private void Finish(WaitFor wait, bool ended) =>
        _scene.RunGameCode(() => wait.Finish(ended), wait.Owner.GetType().Name, nameof(Wait), wait.Owner.GameObject.Name);

    private static Scene? SceneOf(object target) => target switch
    {
        GameObject { IsDestroyed: false } gameObject => gameObject.Scene,
        Component { IsDestroyed: false } component => component.GameObject.Scene,
        _ => null,
    };
}

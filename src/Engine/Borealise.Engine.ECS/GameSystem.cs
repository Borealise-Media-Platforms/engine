// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Core.Timing;

namespace Borealise.Engine.ECS;

/// <summary>
/// Data-oriented logic that runs over component queries each frame. Systems run after component
/// behaviours in the same phase, ordered by <see cref="Order"/> (ties keep registration order).
/// </summary>
public abstract class GameSystem
{
    /// <summary>Lower runs first.</summary>
    public virtual int Order => 0;

    public bool Enabled { get; set; } = true;

    /// <summary>Name of this system's profiler sample.</summary>
    public virtual string ProfileName => _profileName ??= GetType().Name;

    private string? _profileName;

    /// <summary>Before anything else of a fixed step, the components too.</summary>
    public virtual void BeginFixedUpdate(World world)
    {
    }

    /// <summary>Before anything else of a frame, the components too.</summary>
    public virtual void BeginUpdate(World world, FrameTime time)
    {
    }

    public virtual void FixedUpdate(World world, float fixedDeltaTime)
    {
    }

    public virtual void Update(World world, FrameTime time)
    {
    }

    public virtual void LateUpdate(World world, FrameTime time)
    {
    }
}

/// <summary>Ordered set of systems for one world.</summary>
public sealed class SystemScheduler
{
    private readonly List<GameSystem> _systems = [];

    public IReadOnlyList<GameSystem> Systems => _systems;

    public void Add(GameSystem system)
    {
        ArgumentNullException.ThrowIfNull(system);
        if (_systems.Contains(system))
        {
            throw new InvalidOperationException($"{system.GetType().Name} is already registered.");
        }

        // Insert after every system with Order <= the new one: stable by registration.
        var index = _systems.FindLastIndex(s => s.Order <= system.Order) + 1;
        _systems.Insert(index, system);
    }

    public bool Remove(GameSystem system) => _systems.Remove(system);

    public int Count => _systems.Count;

    /// <summary>Registered systems in execution order.</summary>
    public IReadOnlyList<GameSystem> All => _systems;

    public T? Get<T>()
        where T : GameSystem
    {
        foreach (var system in _systems) // a loop, not LINQ: every question to the physics comes here
        {
            if (system is T found)
            {
                return found;
            }
        }

        return null;
    }

    public void BeginFixedUpdate(World world)
    {
        for (var i = 0; i < _systems.Count; i++)
        {
            if (_systems[i].Enabled)
            {
                _systems[i].BeginFixedUpdate(world);
            }
        }
    }

    public void BeginUpdate(World world, FrameTime time)
    {
        for (var i = 0; i < _systems.Count; i++)
        {
            if (_systems[i].Enabled)
            {
                _systems[i].BeginUpdate(world, time);
            }
        }
    }

    public void FixedUpdate(World world, float fixedDeltaTime)
    {
        foreach (var system in _systems.ToArray())
        {
            if (system.Enabled)
            {
                using var sample = Borealise.Engine.Core.Diagnostics.Profiler.Sample(system.ProfileName);
                system.FixedUpdate(world, fixedDeltaTime);
            }
        }
    }

    public void Update(World world, FrameTime time)
    {
        foreach (var system in _systems.ToArray())
        {
            if (system.Enabled)
            {
                using var sample = Borealise.Engine.Core.Diagnostics.Profiler.Sample(system.ProfileName);
                system.Update(world, time);
            }
        }
    }

    public void LateUpdate(World world, FrameTime time)
    {
        foreach (var system in _systems.ToArray())
        {
            if (system.Enabled)
            {
                system.LateUpdate(world, time);
            }
        }
    }
}

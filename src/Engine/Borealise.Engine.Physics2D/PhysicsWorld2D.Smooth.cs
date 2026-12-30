// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.ECS;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// Shows bodies between the last two steps (<see cref="Rigidbody2D.SmoothMotion"/>). Their transforms are where they are shown from the start of
/// a frame, so that cameras follow what is seen, and go back to where the bodies are before the next step.
/// </summary>
public sealed partial class PhysicsWorld2D
{
    private readonly List<Binding> _smooth = [];

    public override void BeginUpdate(World world, FrameTime time)
    {
        _smooth.Clear();
        foreach (var binding in _bindings.Values)
        {
            // Not what rests, nor what the game has put somewhere since the last step.
            if (!binding.Owner.IsDestroyed && binding.Rigidbody is { Smooth: true, IsDestroyed: false } && binding.Previous != (binding.Position, binding.Rotation) && IsAt(binding, binding.Shown ?? (binding.Position, binding.Rotation)))
            {
                _smooth.Add(binding);
            }
        }

        SortSmooth();
        foreach (var binding in _smooth)
        {
            Put(binding, Vector2.Lerp(binding.Position, binding.Previous.Position, time.BehindStep), Mathf.LerpAngle(binding.Rotation, binding.Previous.Rotation, time.BehindStep));
            binding.Shown = Place(binding);
        }
    }

    public override void BeginFixedUpdate(World world)
    {
        AgeQueries();
        _smooth.Clear();
        foreach (var binding in _bindings.Values)
        {
            if (binding.Owner.IsDestroyed)
            {
                continue;
            }

            if (IsShown(binding))
            {
                _smooth.Add(binding);
            }
            else
            {
                binding.Moved = !IsAt(binding, (binding.Position, binding.Rotation));
            }
        }

        SortSmooth();
        foreach (var binding in _smooth)
        {
            Put(binding, binding.Position, binding.Rotation);
        }

        foreach (var binding in _bindings.Values)
        {
            binding.Shown = null;
        }

        foreach (var binding in _smooth)
        {
            // What the transform reports, so that a parent's rounding is not mistaken for a move.
            (binding.Position, binding.Rotation) = Place(binding);
        }
    }

    internal static (Vector2 Position, float Rotation) PlaceOf(Rigidbody2D body)
    {
        var transform = body.Transform;
        return body.GameObject.Scene.Systems.Get<PhysicsWorld2D>() is { } world && world._bindings.TryGetValue(body.GameObject, out var binding) && IsShown(binding)
            ? (binding.Position, binding.Rotation)
            : ((Vector2)transform.Position, transform.Rotation2D);
    }

    /// <summary>A step is over: what the game had moved itself before it is shown right where it is, or each frame would lose a part of the way.</summary>
    private static void Arrived(Binding binding)
    {
        if (binding.Moved)
        {
            (binding.Previous, binding.Moved) = ((binding.Position, binding.Rotation), false);
        }
    }

    /// <summary>Its transform is where this put it, not where the body is.</summary>
    private static bool IsShown(Binding binding) => binding.Shown is { } shown && !binding.Owner.IsDestroyed && IsAt(binding, shown);

    private static bool IsAt(Binding binding, (Vector2 Position, float Rotation) place) => Place(binding) == place;

    private static (Vector2 Position, float Rotation) Place(Binding binding) => ((Vector2)binding.Owner.Transform.Position, binding.Owner.Transform.Rotation2D);

    private static void Put(Binding binding, Vector2 position, float rotation)
    {
        var transform = binding.Owner.Transform;
        transform.Position = new Vector3(position, transform.Position.Z);
        transform.Rotation2D = rotation;
    }

    private static void Restore(Binding binding)
    {
        if (IsShown(binding))
        {
            Put(binding, binding.Position, binding.Rotation);
        }

        binding.Shown = null;
    }

    /// <summary>What hangs on another body is put after it.</summary>
    private void SortSmooth()
    {
        if (_smooth.Exists(b => b.Parent is not null))
        {
            _smooth.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
        }

        static int Depth(Binding binding)
        {
            var depth = 0;
            for (var around = binding.Owner.Transform.Parent; around is not null; around = around.Parent)
            {
                depth++;
            }

            return depth;
        }
    }
}

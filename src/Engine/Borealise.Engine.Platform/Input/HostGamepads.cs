// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Platform;

/// <summary>
/// Gamepads of a host that is told of them by events on a thread of its own (Android). Each keeps its place while it is connected; a button
/// pressed and let go between two frames is still seen down for one.
/// </summary>
public sealed class HostGamepads
{
    private sealed class Pad(int device)
    {
        public int Device { get; } = device;

        public GamepadReading Sticks { get; set; }

        public uint Hat { get; set; }

        public uint Held { get; set; }

        public uint Tapped { get; set; }

        public (bool Left, bool Right) Triggers { get; set; }

        /// <summary>Its triggers were seen part of the way: their buttons say nothing more then.</summary>
        public bool HasTriggerAxes { get; set; }
    }

    private const uint Dpad = (1u << (int)GamepadButton.DpadUp) | (1u << (int)GamepadButton.DpadDown) | (1u << (int)GamepadButton.DpadLeft) | (1u << (int)GamepadButton.DpadRight);

    private readonly Lock _lock = new();
    private readonly Pad?[] _pads = new Pad?[InputState.MaxGamepads];

    public void Button(int device, GamepadButton button, bool down)
    {
        lock (_lock)
        {
            if (Find(device) is { } pad)
            {
                var bit = GamepadReading.Bit(button);
                pad.Held = down ? pad.Held | bit : pad.Held & ~bit;
                pad.Tapped |= down ? bit : 0u;
            }
        }
    }

    /// <summary>A trigger that is only a button.</summary>
    public void Trigger(int device, bool left, bool down)
    {
        lock (_lock)
        {
            if (Find(device) is { } pad)
            {
                pad.Triggers = left ? (down, pad.Triggers.Right) : (pad.Triggers.Left, down);
            }
        }
    }

    /// <summary>Sticks with +Y up, triggers 0 to 1, and the D-pad of one that reports it as a stick.</summary>
    public void Axes(int device, Vector2 left, Vector2 right, float leftTrigger, float rightTrigger, Vector2 hat)
    {
        lock (_lock)
        {
            if (Find(device) is { } pad)
            {
                pad.Sticks = new GamepadReading(left, right, leftTrigger, rightTrigger, 0u);
                pad.HasTriggerAxes |= leftTrigger > 0f || rightTrigger > 0f;
                var was = pad.Hat;
                pad.Hat = (hat.X < -0.5f ? GamepadReading.Bit(GamepadButton.DpadLeft) : hat.X > 0.5f ? GamepadReading.Bit(GamepadButton.DpadRight) : 0u)
                    | (hat.Y < -0.5f ? GamepadReading.Bit(GamepadButton.DpadDown) : hat.Y > 0.5f ? GamepadReading.Bit(GamepadButton.DpadUp) : 0u);
                pad.Tapped |= pad.Hat & ~was & Dpad;
            }
        }
    }

    /// <summary>Lets go of everything they hold: their events go elsewhere for now.</summary>
    public void Release()
    {
        lock (_lock)
        {
            for (var i = 0; i < _pads.Length; i++)
            {
                _pads[i] = _pads[i] is { } pad ? new Pad(pad.Device) { HasTriggerAxes = pad.HasTriggerAxes } : null;
            }
        }
    }

    /// <summary>Forgets those the system does not know any more.</summary>
    public void Keep(Func<int, bool> isThere)
    {
        ArgumentNullException.ThrowIfNull(isThere);
        lock (_lock)
        {
            for (var i = 0; i < _pads.Length; i++)
            {
                _pads[i] = _pads[i] is { } pad && isThere(pad.Device) ? pad : null;
            }
        }
    }

    /// <summary>The system's number of the gamepad at a place; null where none is.</summary>
    public int? DeviceAt(int place)
    {
        lock (_lock)
        {
            return _pads[place]?.Device;
        }
    }

    /// <summary>The readings for one frame, by place.</summary>
    public IReadOnlyList<GamepadReading?> Read()
    {
        lock (_lock)
        {
            var readings = new GamepadReading?[_pads.Length];
            for (var i = 0; i < _pads.Length; i++)
            {
                if (_pads[i] is { } pad)
                {
                    readings[i] = pad.Sticks with
                    {
                        Buttons = pad.Held | pad.Hat | pad.Tapped,
                        LeftTrigger = pad.Triggers.Left && !pad.HasTriggerAxes ? 1f : pad.Sticks.LeftTrigger,
                        RightTrigger = pad.Triggers.Right && !pad.HasTriggerAxes ? 1f : pad.Sticks.RightTrigger,
                    };
                    pad.Tapped = 0u;
                }
            }

            return readings;
        }
    }

    private Pad? Find(int device)
    {
        var free = -1;
        for (var i = 0; i < _pads.Length; i++)
        {
            if (_pads[i]?.Device == device)
            {
                return _pads[i];
            }

            free = free < 0 && _pads[i] is null ? i : free;
        }

        return free < 0 ? null : _pads[free] = new Pad(device);
    }
}

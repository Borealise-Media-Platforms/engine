// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine;

/// <summary>
/// For a host: tells the gamepads what to do with their motors (<see cref="GamepadState.Motors"/>), and only when that changed.
/// </summary>
/// <param name="tell">The place of the gamepad and what it is to do; all 0 stops it.</param>
public sealed class GamepadRumbler(Action<int, GamepadMotors> tell)
{
    private readonly (GamepadMotors Motors, TimeSpan At)[] _told = new (GamepadMotors, TimeSpan)[InputState.MaxGamepads];

    /// <summary>Once a frame, after the game's.</summary>
    public void Frame(InputState input)
    {
        ArgumentNullException.ThrowIfNull(input);
        for (var place = 0; place < _told.Length; place++)
        {
            var pad = input.Gamepads[place];
            var motors = pad.Connected ? pad.Motors : default;
            var (told, at) = _told[place];
            var now = input.Now();
            if (motors.DiffersFrom(told, (float)(now - at).TotalSeconds))
            {
                _told[place] = (motors, now);
                tell(place, motors);
            }
        }
    }

    /// <summary>Stops those that shake: the game ends.</summary>
    public void Stop()
    {
        for (var place = 0; place < _told.Length; place++)
        {
            if (_told[place].Motors != default)
            {
                _told[place] = default;
                tell(place, default);
            }
        }
    }
}

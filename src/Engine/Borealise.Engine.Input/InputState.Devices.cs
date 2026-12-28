// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine;

/// <summary>What the player plays with, for the hints a game shows.</summary>
public enum InputDevice
{
    KeyboardAndMouse,
    Gamepad,

    /// <summary>A finger on the screen, also on the engine's on-screen controls.</summary>
    Touch,
}

/// <summary>The device used last, and the moment a rebinding screen waits for a key.</summary>
public sealed partial class InputState
{
    private bool _keysUsed;
    private bool _padUsed;
    private bool _touchUsed;
    private bool _rebindingEnds;
    private InputDevice? _lastDevice;

    /// <summary>
    /// What the player used last; a device that is only connected changes nothing. Before any input: a finger on a device whose main
    /// pointer is one (<see cref="TouchScreen"/>), otherwise keyboard and mouse.
    /// </summary>
    public InputDevice LastDevice => UsedNow ?? _lastDevice ?? (TouchScreen ? InputDevice.Touch : InputDevice.KeyboardAndMouse);

    /// <summary>The game waits for a key to put in a binding: neither the game nor its UI sees any input meanwhile.</summary>
    public bool Rebinding { get; private set; }

    // A finger is the mouse as well, and may hold an on-screen button that is a gamepad's: it goes first.
    private InputDevice? UsedNow => _touchUsed || _touches.Count > 0 ? InputDevice.Touch : _padUsed ? InputDevice.Gamepad : _keysUsed ? InputDevice.KeyboardAndMouse : null;

    internal void StartRebinding() => (Rebinding, _rebindingEnds) = (true, false);

    /// <summary>From the next frame on input is seen again: the key that was chosen does nothing else.</summary>
    internal void EndRebinding() => _rebindingEnds = true;

    private void BeginDeviceFrame()
    {
        _lastDevice = UsedNow ?? _lastDevice;
        (_keysUsed, _padUsed, _touchUsed) = (false, false, false);
        if (_rebindingEnds)
        {
            (Rebinding, _rebindingEnds) = (false, false);
        }
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.InputActions;

/// <summary>
/// Waits for the control the player wants (<see cref="InputManager.Listen"/>). The game and its UI see no input meanwhile. Escape, or ten
/// seconds without an answer, leaves the binding as it was.
/// </summary>
public sealed class InputListening
{
    private const long GiveUpAfter = 10_000;
    private readonly InputManager _manager;
    private readonly Action<InputBinding?>? _done;
    private readonly bool _anyDevice;
    private readonly long _since = Environment.TickCount64;
    private bool _started;

    internal InputListening(InputManager manager, InputBinding binding, Action<InputBinding?>? done, bool anyDevice) =>
        (_manager, Binding, _done, _anyDevice) = (manager, binding, done, anyDevice);

    /// <summary>What is being changed; the new one once it is chosen.</summary>
    public InputBinding Binding { get; private set; }

    public bool IsWaiting { get; private set; } = true;

    public void Cancel()
    {
        if (IsWaiting)
        {
            _manager.Release(this);
            End(null);
        }
    }

    internal void Update(InputState state)
    {
        if (!_started)
        {
            // What is held now, such as the button that asked, is not the answer.
            _started = true;
            state.StartRebinding();
            _manager.Processors.OfType<GamepadInputProcessor>().FirstOrDefault()?.Forget(state);
            return;
        }

        if (state.RawKeyPressed(Key.Escape) || Environment.TickCount64 - _since > GiveUpAfter)
        {
            state.Suppress(Key.Escape);
            Cancel();
            return;
        }

        foreach (var processor in _manager.Processors)
        {
            if (processor.Enabled && processor.Present && (_anyDevice || InputControls.DeviceOf(processor.Id) == InputControls.DeviceOf(Binding.Processor))
                && processor.Pressed(state) is { } pressed && Fitting(processor.Id, pressed) is { } chosen)
            {
                if (processor is KeyboardInputProcessor && Enum.TryParse<Key>(pressed.Control, out var key))
                {
                    state.Suppress(key); // Enter does not click the button that has the focus
                }

                _manager.Release(this);
                var old = Binding;
                Binding = chosen;
                _manager.Rebind(old, chosen);
                End(chosen);
                return;
            }
        }
    }

    /// <summary>A stick stays all of a stick, and a direction takes the side a stick was pushed to.</summary>
    private InputBinding? Fitting(string processor, PressedControl pressed)
    {
        var (was, now) = (InputControls.IsAnalog(Binding.Control), InputControls.IsAnalog(pressed.Control));
        return was && !now ? null : Binding with { Processor = processor, Control = pressed.Control, Scale = was ? Binding.Scale : Binding.Scale * pressed.Sign };
    }

    private void End(InputBinding? chosen)
    {
        IsWaiting = false;
        _done?.Invoke(chosen);
    }
}

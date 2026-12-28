// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine;

/// <summary>
/// Presses as FixedUpdate sees them. Physics steps do not go with the frames: a frame may have none, or several. Asked in a step,
/// "was it pressed" means since the last step, so a short press is neither lost nor seen twice.
/// </summary>
public sealed partial class InputState
{
    private readonly bool[] _keyPressedForStep = new bool[KeyCount];
    private readonly bool[] _keyReleasedForStep = new bool[KeyCount];
    private readonly bool[] _buttonPressedForStep = new bool[ButtonCount];
    private readonly bool[] _buttonReleasedForStep = new bool[ButtonCount];
    private readonly bool[] _padPressedForStep = new bool[PadButtonCount];
    private readonly bool[] _padReleasedForStep = new bool[PadButtonCount];
    private bool _inStep;
    private bool _stepped; // this frame's edges were seen by a step already

    /// <summary>The scene calls it before a physics step's scripts.</summary>
    public void BeginStep()
    {
        KeepForStep();
        (_inStep, _stepped) = (true, true);
    }

    /// <summary>After them: the next step sees only what is pressed from now on.</summary>
    public void EndStep()
    {
        _inStep = false;
        ForgetForSteps();
    }

    /// <summary>The next step is not to see what was pressed until now, such as in a menu while the game stood still.</summary>
    public void ForgetForSteps()
    {
        _stepped = true;
        Array.Clear(_keyPressedForStep);
        Array.Clear(_keyReleasedForStep);
        Array.Clear(_buttonPressedForStep);
        Array.Clear(_buttonReleasedForStep);
        Array.Clear(_padPressedForStep);
        Array.Clear(_padReleasedForStep);
    }

    private bool[] Edges(bool[] frame, bool[] step) => _inStep ? step : frame;

    /// <summary>Adds this frame's edges, without those the UI had: they were never the game's.</summary>
    private void KeepForStep()
    {
        if (_stepped)
        {
            return;
        }

        for (var i = 0; i < KeyCount; i++)
        {
            if ((_keyPressed[i] || _keyReleased[i]) && Visible((Key)i))
            {
                _keyPressedForStep[i] |= _keyPressed[i];
                _keyReleasedForStep[i] |= _keyReleased[i];
            }
        }

        for (var i = 0; i < ButtonCount && !MouseHidden; i++)
        {
            _buttonPressedForStep[i] |= _buttonPressed[i];
            _buttonReleasedForStep[i] |= _buttonReleased[i];
        }

        for (var i = 0; i < PadButtonCount && !_keyboardCaptured; i++)
        {
            _padPressedForStep[i] |= _padPressed[i];
            _padReleasedForStep[i] |= _padReleased[i];
        }
    }
}

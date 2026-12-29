// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Platform.Tests;

public sealed class GamepadHostTests
{
    private readonly HostGamepads _pads = new();
    private readonly InputState _input = new();
    private readonly List<(int Place, GamepadMotors Motors)> _told = [];

    [Fact]
    public void AGamepadOfEvents_KeepsItsPlace_AndAQuickPressIsSeen()
    {
        _pads.Button(7, GamepadButton.A, down: true);
        _pads.Button(7, GamepadButton.A, down: false);
        _pads.Axes(9, new Vector2(0.5f, 1f), Vector2.Zero, 0.4f, 0f, new Vector2(-1f, 0f));
        Frame();
        Assert.True(_input.Gamepads[0].WasPressed(GamepadButton.A));
        Assert.True(_input.Gamepads[1].IsDown(GamepadButton.DpadLeft));
        Assert.Equal(0.4f, _input.Gamepads[1].LeftTrigger);

        _pads.Trigger(9, left: true, down: true); // its button beside its axis says nothing new
        _pads.Trigger(7, left: true, down: true);
        Frame();
        Assert.True(_input.Gamepads[0].WasReleased(GamepadButton.A));
        Assert.Equal((1f, 0.4f), (_input.Gamepads[0].LeftTrigger, _input.Gamepads[1].LeftTrigger));

        _pads.Keep(device => device == 9);
        Frame();
        Assert.Equal((false, true, 9), (_input.Gamepads[0].Connected, _input.Gamepads[1].Connected, _pads.DeviceAt(1)));

        _pads.Release();
        Frame();
        Assert.True(_input.Gamepads[1].Connected);
        Assert.False(_input.Gamepads[1].IsDown(GamepadButton.DpadLeft));
    }

    [Fact]
    public void ARumble_IsToldOnce_AndStopsAtItsEnd()
    {
        var rumbler = new GamepadRumbler((place, motors) => _told.Add((place, motors)));
        _input.SetGamepads([null, default(GamepadReading)]);
        _input.MainGamepad.Rumble(0.5f, 2f, 0.15f); // the first that is there
        rumbler.Frame(_input);
        rumbler.Frame(_input);
        var (at, start) = Assert.Single(_told);
        Assert.Equal((1, 0.5f, 1f), (at, start.Low, start.High));
        Assert.InRange(start.Seconds, 0.01f, 0.15f);

        Thread.Sleep(200);
        rumbler.Frame(_input);
        rumbler.Frame(_input);
        Assert.Equal([start, default], _told.Select(t => t.Motors));
    }

    [Fact]
    public void Rumbles_AreWeakerOrOff_AsTheOptionsSay_AndEndWithTheFocus()
    {
        _input.SetGamepads([default(GamepadReading)]);
        _input.RumbleStrength = 0.5f;
        _input.Gamepads[0].Rumble(1f, 0.5f, 100f);
        var motors = _input.Gamepads[0].Motors;
        Assert.Equal((0.5f, 0.25f), (motors.Low, motors.High));
        Assert.InRange(motors.Seconds, 0f, InputState.LongestRumble);
        _input.RumbleStrength = 0f;
        Assert.Equal(default, _input.Gamepads[0].Motors);
        _input.RumbleStrength = 1f;
        _input.ReleaseAll();
        Assert.Equal(default, _input.Gamepads[0].Motors);
    }

    [Fact]
    public void TheLinuxKernel_GetsAnEffectAsItWantsIt()
    {
        var effect = LinuxRumble.Effect(-1, new GamepadMotors(1f, 0.5f, 0.25f));
        Assert.Equal((0x50, -1, 250), (BitConverter.ToUInt16(effect, 0), BitConverter.ToInt16(effect, 2), BitConverter.ToUInt16(effect, 10)));
        Assert.Equal((0xFFFF, 0x8000), (BitConverter.ToUInt16(effect, 16), BitConverter.ToUInt16(effect, 18)));
        Assert.True(LinuxRumble.IsNamed("030000005e0400008e02000010010000", [0x0003, 0x045E, 0x028E, 0x0110])); // an Xbox 360 one in GLFW's list
        Assert.False(LinuxRumble.IsNamed("030000005e0400008e02000014010000", [0x0003, 0x045E, 0x028E, 0x0110]));
    }

    private void Frame()
    {
        _input.BeginFrame();
        _input.SetGamepads(_pads.Read());
    }
}

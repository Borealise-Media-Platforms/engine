// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Xunit;

namespace Borealise.Engine.UI.Tests;

public sealed class TouchControlsTests
{
    private static readonly Vector2 Window = new(800, 400);
    private readonly Scene _scene = new();
    private readonly UISystem _system;
    private readonly InputState _input = new() { TouchScreen = true };
    private readonly TouchControls _controls;

    public TouchControlsTests()
    {
        _system = UISystem.Attach(_scene, new UIServices(UIHarness.Font, null, _ => throw new KeyNotFoundException(), null));
        _controls = _scene.CreateGameObject("Game").AddComponent<TouchControls>();
        _controls.Buttons = [GamepadButton.A, GamepadButton.B];
        _scene.Start();
    }

    private void Frame() => _system.Update(_input, Window, 1f, 1f / 60f);

    [Fact]
    public void TwoThumbs_RunAndJump_AndTheGameSeesNoClick()
    {
        var stick = new Vector2(92, 308); // 40 pixels a unit
        _input.SetMousePosition(stick);
        _input.SetMouseButton(MouseButton.Left, true); // the first finger is the mouse too
        _input.SetTouch(0, stick, down: true);
        _input.SetTouch(1, new Vector2(728, 328), down: true);
        Frame();
        Assert.True(_input.WasGamepadButtonPressed(GamepadButton.A));
        Assert.False(_input.IsGamepadButtonDown(GamepadButton.B));
        Assert.False(_input.IsMouseButtonDown(MouseButton.Left));

        _input.BeginFrame();
        _input.SetTouch(0, stick + new Vector2(300, 0), down: true); // the thumb slides off the stick: still full tilt
        _input.SetMousePosition(stick + new Vector2(300, 0));
        _input.SetTouch(1, new Vector2(728, 328), down: false);
        Frame();
        Assert.Equal(1f, _input.GetAxis("Horizontal"), 2);
        Assert.False(_input.IsGamepadButtonDown(GamepadButton.A));

        _controls.Enabled = false;
        _input.BeginFrame();
        Frame();
        Assert.Equal(0f, _input.GetAxis("Horizontal"));
        Assert.Empty(_system.Contexts);
    }

    [Fact]
    public void TheyShowOnATouchScreenOnly_UnlessAlways()
    {
        _input.TouchScreen = false;
        Frame();
        Assert.Empty(_system.Contexts);
        _controls.Show = TouchControlsShow.Always;
        _input.SetMousePosition(new Vector2(92, 250));
        _input.SetMouseButton(MouseButton.Left, true);
        Frame();
        Assert.Single(_system.Contexts);
        Assert.True(_input.GetAxis("Vertical") > 0.5f); // the mouse is a finger, and up is up
    }
}

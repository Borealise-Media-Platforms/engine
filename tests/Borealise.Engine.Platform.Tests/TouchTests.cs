// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform.Web;
using Xunit;

namespace Borealise.Engine.Platform.Tests;

public sealed class TouchTests
{
    [Fact]
    public void FingersAreToldApart_AndAQuickTapIsNotMissed()
    {
        var input = new InputState();
        input.SetTouch(4, new Vector2(10, 10), down: true);
        input.SetTouch(7, new Vector2(90, 10), down: true);
        input.SetTouch(7, new Vector2(90, 10), down: false); // down and up within one frame
        Assert.Equal([(4, TouchPhase.Began), (7, TouchPhase.Began)], input.Touches.Select(t => (t.Id, t.Phase)));
        input.BeginFrame();
        input.SetTouch(4, new Vector2(15, 12), down: true);
        input.SetTouch(4, new Vector2(20, 12), down: true);
        Assert.Equal([(4, TouchPhase.Held), (7, TouchPhase.Ended)], input.Touches.Select(t => (t.Id, t.Phase)));
        Assert.Equal((new Vector2(10, 2), new Vector2(10, 10)), (input.Touches[0].Delta, input.Touches[0].Start));
        input.BeginFrame();
        input.ReleaseAll();
        Assert.Equal((4, TouchPhase.Ended), (Assert.Single(input.Touches).Id, input.Touches[0].Phase));
        input.BeginFrame();
        Assert.Empty(input.Touches);
        input.SetTouch(4, Vector2.Zero, down: false); // news of a finger nobody knows
        Assert.Empty(input.Touches);
    }

    [Fact]
    public void TheWebsFingers_KeepTheirPlaces()
    {
        var input = new InputState();
        var words = new int[WebEvents.HeaderWords + 6];
        words[0] = 2;
        var at = WebEvents.HeaderWords;
        (words[at], words[at + 1], words[at + 2]) = (WebEvents.Finger, (0 * 2) + 1, unchecked((int)(((5000u * 8) << 16) | (300 * 8))));
        (words[at + 3], words[at + 4], words[at + 5]) = (WebEvents.Finger, (1 * 2) + 1, (100 * 8) << 16 | 4);
        WebEvents.Apply(words, input);
        Assert.Equal([new Vector2(5000, 300), new Vector2(100, 0.5f)], input.Touches.Select(t => t.Position));
    }

    [Fact]
    public void AnOnScreenGamepad_AddsToTheRealOne()
    {
        var input = new InputState();
        input.SetScreenGamepad(new GamepadReading(new Vector2(1, 0), Vector2.Zero, 0, 0, GamepadReading.Bit(GamepadButton.A)));
        Assert.True(input.WasGamepadButtonPressed(GamepadButton.A));
        Assert.Equal(1f, input.GetAxis("Horizontal"));
        Assert.False(input.GamepadConnected);
        input.SetGamepad(new GamepadReading(Vector2.Zero, Vector2.Zero, 0, 0, GamepadReading.Bit(GamepadButton.B)));
        Assert.True(input.IsGamepadButtonDown(GamepadButton.A) && input.IsGamepadButtonDown(GamepadButton.B));
        input.BeginFrame();
        input.SetScreenGamepad(default);
        Assert.True(input.WasGamepadButtonReleased(GamepadButton.A) && input.IsGamepadButtonDown(GamepadButton.B));
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-03.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform.Web;

namespace Borealise.Engine.Platform.Tests;

public class WebEventsTests
{
    [Fact]
    public void KeyCodes_NameEveryKeyAsTheDomDoes()
    {
        Assert.Equal("", WebEvents.KeyCodes[(int)Key.Unknown]);
        Assert.Equal("KeyA", WebEvents.KeyCodes[(int)Key.A]);
        Assert.Equal("Digit7", WebEvents.KeyCodes[(int)Key.Number7]);
        Assert.Equal("ArrowLeft", WebEvents.KeyCodes[(int)Key.Left]);
        Assert.Equal("ShiftLeft", WebEvents.KeyCodes[(int)Key.ShiftLeft]);
        Assert.Equal("Backquote", WebEvents.KeyCodes[(int)Key.GraveAccent]);
        Assert.Equal("F12", WebEvents.KeyCodes[(int)Key.F12]);
        Assert.Equal(WebEvents.KeyCodes.Length - 1, WebEvents.KeyCodes.Skip(1).Distinct().Count());
    }

    [Fact]
    public void Apply_FeedsKeysTextMouseAndScroll()
    {
        var input = new InputState();
        input.BeginFrame();
        int[] words =
        [
            6, 640, 400, 320, 200, 0,
            WebEvents.KeyDown, (int)Key.D, 0,
            WebEvents.Text, 0x1F600, 0, // outside the BMP: a surrogate pair
            WebEvents.Text, 0xD800, 0, // a lone surrogate is dropped
            WebEvents.MouseMove, 100 * 64, 50 * 64 + 32,
            WebEvents.ButtonDown, (int)MouseButton.Right, 0,
            WebEvents.Wheel, 0, -2000,
        ];

        WebEvents.Apply(words, input);

        Assert.True(input.IsKeyDown(Key.D));
        Assert.True(input.WasKeyPressed(Key.D));
        Assert.Equal("\U0001F600", input.TextInput);
        Assert.Equal(new Vector2(100f, 50.5f), input.MousePosition);
        Assert.True(input.IsMouseButtonDown(MouseButton.Right));
        Assert.Equal(new Vector2(0f, -2f), input.ScrollDelta);
    }

    [Fact]
    public void Apply_BlurReleasesEverything()
    {
        var input = new InputState();
        WebEvents.Apply([1, 0, 0, 0, 0, 0, WebEvents.KeyDown, (int)Key.W, 0], input);
        WebEvents.Apply([1, 0, 0, 0, 0, 0, WebEvents.Blur, 0, 0], input);

        Assert.False(input.IsKeyDown(Key.W));
    }

    [Fact]
    public void Apply_ButtonDownTellsATouchFromAMouse()
    {
        var input = new InputState();
        WebEvents.Apply([1, 0, 0, 0, 0, 0, WebEvents.ButtonDown, (int)MouseButton.Left, 1], input);
        Assert.True(input.PointerIsTouch);

        WebEvents.Apply([1, 0, 0, 0, 0, 0, WebEvents.ButtonUp, (int)MouseButton.Left, 0], input);
        Assert.True(input.PointerIsTouch); // until the next press

        WebEvents.Apply([1, 0, 0, 0, 0, 0, WebEvents.ButtonDown, (int)MouseButton.Left, 0], input);
        Assert.False(input.PointerIsTouch);
    }
}

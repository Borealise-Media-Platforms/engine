// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Platform.Web;

/// <summary>
/// What the browser reported since the last frame, as brls.js (web/src/platform/events.ts) writes it: a header of ten Int32 words
/// (event count, framebuffer width and height in pixels, canvas width and height in CSS pixels, fullscreen), then
/// three words per event (kind, a, b). Mouse positions are 1/64 CSS pixel; scroll is 1/1000 of a notch; a button
/// press has b = 1 when a finger made it (PointerEvent.pointerType other than mouse).
/// </summary>
internal static class WebEvents
{
    public const int HeaderWords = 10;

    public const int KeyDown = 1, KeyUp = 2, Text = 3, ButtonDown = 4, ButtonUp = 5, MouseMove = 6, Wheel = 7, Blur = 8;

    /// <summary>The gamepads, all of them when anything of one changed: buttons (a: bits, b: connected, plus twice its place), then of the same one left and right stick (a, b) and triggers (a, b), in 1/32767.</summary>
    public const int PadButtons = 9, PadLeft = 10, PadRight = 11, PadTriggers = 12;

    /// <summary>A finger: its number times two, plus one while it is down; then x and y in eighths of a pixel, 16 bits each.</summary>
    public const int Finger = 13;

    /// <summary>The mouse moved while the page holds its cursor (pointer lock): how far, in 1/64 CSS pixel.</summary>
    public const int MouseMoved = 14;

    /// <summary>KeyboardEvent.code for each <see cref="Key"/>, by value; "" for <see cref="Key.Unknown"/>.</summary>
    public static string[] KeyCodes { get; } = [.. Enum.GetValues<Key>().Select(CodeOf)];

    public static string CodeOf(Key key) => key switch
    {
        Key.Unknown => "",
        >= Key.A and <= Key.Z => "Key" + key,
        >= Key.Number0 and <= Key.Number9 => "Digit" + (key - Key.Number0),
        >= Key.F1 and <= Key.F12 => key.ToString(),
        Key.Left or Key.Right or Key.Up or Key.Down => "Arrow" + key,
        Key.Apostrophe => "Quote",
        Key.LeftBracket => "BracketLeft",
        Key.RightBracket => "BracketRight",
        Key.BackSlash => "Backslash",
        Key.GraveAccent => "Backquote",
        _ => key.ToString(), // Space, Enter, ShiftLeft, PageUp, Minus, ... are spelled the same
    };

    /// <summary>Applies the events to <paramref name="input"/>.</summary>
    public static void Apply(ReadOnlySpan<int> words, InputState input)
    {
        var count = words[0];
        GamepadReading?[]? pads = null;
        var place = 0;
        void Pad(Func<GamepadReading, GamepadReading> change)
        {
            if (pads?[place] is { } pad)
            {
                pads[place] = change(pad);
            }
        }

        for (var i = 0; i < count; i++)
        {
            var e = words.Slice(HeaderWords + (i * 3), 3);
            switch (e[0])
            {
                case KeyDown or KeyUp when e[1] > 0 && e[1] < KeyCodes.Length:
                    input.SetKey((Key)e[1], e[0] == KeyDown);
                    break;
                case Text when e[1] is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF):
                    foreach (var c in char.ConvertFromUtf32(e[1]))
                    {
                        input.AddText(c);
                    }

                    break;
                case ButtonDown or ButtonUp when e[1] is >= 0 and <= 2:
                    input.SetMouseButton((MouseButton)e[1], e[0] == ButtonDown);
                    if (e[0] == ButtonDown)
                    {
                        input.PointerIsTouch = e[2] == 1;
                    }

                    break;
                case MouseMove:
                    input.SetMousePosition(new Vector2(e[1] / 64f, e[2] / 64f));
                    break;
                case MouseMoved:
                    input.AddMouseMove(new Vector2(e[1] / 64f, e[2] / 64f));
                    break;
                case Finger:
                    input.SetTouch(e[1] >> 1, new Vector2((e[2] >>> 16) / 8f, (e[2] & 0xFFFF) / 8f), (e[1] & 1) != 0);
                    break;
                case Wheel:
                    input.AddScroll(new Vector2(e[1] / 1000f, e[2] / 1000f));
                    break;
                case Blur:
                    input.ReleaseAll();
                    break;
                case PadButtons:
                    pads ??= new GamepadReading?[InputState.MaxGamepads];
                    place = Math.Clamp(e[2] >> 1, 0, InputState.MaxGamepads - 1);
                    pads[place] = (e[2] & 1) != 0 ? new GamepadReading(default, default, 0f, 0f, (uint)e[1]) : null;
                    break;
                case PadLeft:
                    var left = new Vector2(e[1] / 32767f, e[2] / 32767f);
                    Pad(p => p with { LeftStick = left });
                    break;
                case PadRight:
                    var right = new Vector2(e[1] / 32767f, e[2] / 32767f);
                    Pad(p => p with { RightStick = right });
                    break;
                case PadTriggers:
                    var (lower, upper) = (e[1] / 32767f, e[2] / 32767f);
                    Pad(p => p with { LeftTrigger = lower, RightTrigger = upper });
                    break;
            }
        }

        if (pads is not null)
        {
            input.SetGamepads(pads);
        }
    }
}

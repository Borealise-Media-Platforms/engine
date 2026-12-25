// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Platform.Web;

/// <summary>
/// What the browser reported since the last frame, as brls.js (web/src/platform/events.ts) writes it: a header of six Int32 words
/// (event count, framebuffer width and height in pixels, canvas width and height in CSS pixels, fullscreen), then
/// three words per event (kind, a, b). Mouse positions are 1/64 CSS pixel; scroll is 1/1000 of a notch; a button
/// press has b = 1 when a finger made it (PointerEvent.pointerType other than mouse).
/// </summary>
internal static class WebEvents
{
    public const int HeaderWords = 6;

    public const int KeyDown = 1, KeyUp = 2, Text = 3, ButtonDown = 4, ButtonUp = 5, MouseMove = 6, Wheel = 7, Blur = 8;

    /// <summary>The gamepad, three events when anything of it changed: buttons (a: bits, b: connected), then left and right stick (a, b) and triggers (a, b), in 1/32767.</summary>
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
        var (pad, connected) = (default(GamepadReading), (bool?)null);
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
                    (pad, connected) = (pad with { Buttons = (uint)e[1] }, e[2] != 0);
                    break;
                case PadLeft:
                    pad = pad with { LeftStick = new Vector2(e[1] / 32767f, e[2] / 32767f) };
                    break;
                case PadRight:
                    pad = pad with { RightStick = new Vector2(e[1] / 32767f, e[2] / 32767f) };
                    break;
                case PadTriggers:
                    pad = pad with { LeftTrigger = e[1] / 32767f, RightTrigger = e[2] / 32767f };
                    break;
            }
        }

        if (connected is { } there)
        {
            input.SetGamepad(there ? pad : null);
        }
    }
}

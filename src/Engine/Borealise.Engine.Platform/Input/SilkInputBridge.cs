// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Silk.NET.GLFW;
using Silk.NET.Input;
using ErrorCode = Silk.NET.GLFW.ErrorCode;
using Key = Borealise.Engine.Key;
using MouseButton = Borealise.Engine.MouseButton;
using SilkKey = Silk.NET.Input.Key;
using SilkMouseButton = Silk.NET.Input.MouseButton;

namespace Borealise.Engine.Platform;

/// <summary>Forwards Silk.NET device events into an <see cref="InputState"/>.</summary>
internal sealed class SilkInputBridge : IDisposable
{
    private static readonly Dictionary<SilkKey, Key> KeyMap = BuildKeyMap();

    private readonly IInputContext _context;
    private readonly InputState _state;
    private bool _held;
    private Vector2 _last;

    public SilkInputBridge(IInputContext context, InputState state)
    {
        _context = context;
        _state = state;
        foreach (var keyboard in context.Keyboards)
        {
            keyboard.KeyDown += OnKeyDown;
            keyboard.KeyUp += OnKeyUp;
            keyboard.KeyChar += OnKeyChar;
        }

        foreach (var mouse in context.Mice)
        {
            mouse.MouseDown += OnMouseDown;
            mouse.MouseUp += OnMouseUp;
            mouse.MouseMove += OnMouseMove;
            mouse.Scroll += OnScroll;
        }
    }

    /// <summary>Keys of <see cref="Key"/> that have no Silk.NET counterpart. Expected to be empty.</summary>
    public static IEnumerable<Key> UnmappedKeys =>
        Enum.GetValues<Key>().Where(k => k != Key.Unknown && !KeyMap.ContainsValue(k));

    /// <summary>System clipboard text through the first keyboard; null when there is none, or the clipboard holds no text.</summary>
    public string? Clipboard
    {
        get
        {
            if (_context.Keyboards.Count == 0)
            {
                return null;
            }

            try
            {
                return _context.Keyboards[0].ClipboardText;
            }
            catch (GlfwException ex) when (ex.ErrorCode == ErrorCode.FormatUnavailable)
            {
                return null; // an image or files: GLFW reports it as an error, and Silk.NET throws it
            }
        }

        set
        {
            if (_context.Keyboards.Count > 0)
            {
                _context.Keyboards[0].ClipboardText = value ?? "";
            }
        }
    }

    public void Dispose() => _context.Dispose();

    private static Dictionary<SilkKey, Key> BuildKeyMap()
    {
        var map = new Dictionary<SilkKey, Key>();
        foreach (var key in Enum.GetValues<Key>())
        {
            if (key != Key.Unknown && Enum.TryParse<SilkKey>(key.ToString(), out var silk))
            {
                map[silk] = key;
            }
        }

        return map;
    }

    private void OnKeyDown(IKeyboard keyboard, SilkKey key, int scancode) => _state.SetKey(KeyMap.GetValueOrDefault(key), true);

    private void OnKeyUp(IKeyboard keyboard, SilkKey key, int scancode) => _state.SetKey(KeyMap.GetValueOrDefault(key), false);

    private void OnKeyChar(IKeyboard keyboard, char character) => _state.AddText(character);

    private void OnMouseDown(IMouse mouse, SilkMouseButton button)
    {
        if (Map(button) is { } b)
        {
            _state.SetMouseButton(b, true);
        }
    }

    private void OnMouseUp(IMouse mouse, SilkMouseButton button)
    {
        if (Map(button) is { } b)
        {
            _state.SetMouseButton(b, false);
        }
    }

    /// <summary>Hides the cursor and holds it while the game wants that. GLFW lets it go by itself while another window has the focus.</summary>
    public void HoldMouse()
    {
        if (_held == _state.MouseIsHeld)
        {
            return;
        }

        _held = _state.MouseIsHeld;
        foreach (var mouse in _context.Mice)
        {
            mouse.Cursor.CursorMode = _held ? CursorMode.Disabled : CursorMode.Normal;
        }
    }

    private void OnMouseMove(IMouse mouse, System.Numerics.Vector2 position)
    {
        var at = new Vector2(position.X, position.Y);
        if (_held)
        {
            _state.AddMouseMove(at - _last); // without a cursor the position goes on beyond the window
        }
        else
        {
            _state.SetMousePosition(at);
        }

        _last = at;
    }

    private void OnScroll(IMouse mouse, ScrollWheel wheel) => _state.AddScroll(new Vector2(wheel.X, wheel.Y));

    private static MouseButton? Map(SilkMouseButton button) => button switch
    {
        SilkMouseButton.Left => MouseButton.Left,
        SilkMouseButton.Right => MouseButton.Right,
        SilkMouseButton.Middle => MouseButton.Middle,
        _ => null,
    };
}

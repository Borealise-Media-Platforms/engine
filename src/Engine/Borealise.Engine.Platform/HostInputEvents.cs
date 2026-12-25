// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Collections.Concurrent;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Platform;

/// <summary>
/// Input from a phone's UI thread on its way to the game's frames. The game reads one state a frame, so what would
/// blur into one there is spread over frames in the order it came: a key pressed twice, text around a key press, and a
/// tap's press and release (a quick tap at a low frame rate fits in one frame). A second finger does not move the
/// pointer: the first one down is the mouse until it lifts.
/// </summary>
public sealed class HostInputEvents
{
    private readonly ConcurrentQueue<(Kind Kind, Action<InputState> Apply)> _events = new();
    private int? _finger;

    private enum Kind
    {
        /// <summary>Goes with anything (a move, a key going up).</summary>
        Any,
        Text,

        /// <summary>A key going down or pressed and let go: alone with its kind, one a frame.</summary>
        Key,

        /// <summary>The pointer going down: the last of its frame.</summary>
        Press,

        /// <summary>The pointer let go: the next press waits a frame, or the two taps would be one.</summary>
        Release,
    }

    /// <summary>A finger came down. True when it is the pointer now.</summary>
    public bool FingerDown(int id, Vector2 position)
    {
        _events.Enqueue((Kind.Any, s => s.SetTouch(id, position, down: true)));
        if (_finger is not null)
        {
            return false;
        }

        _finger = id;
        _events.Enqueue((Kind.Press, s =>
        {
            s.SetMousePosition(position);
            s.SetMouseButton(MouseButton.Left, true);
            s.PointerIsTouch = true;
        }));
        return true;
    }

    /// <summary>The finger that is the pointer, or null.</summary>
    public int? Finger => _finger;

    public void FingerMoved(int id, Vector2 position)
    {
        _events.Enqueue((Kind.Any, s => s.SetTouch(id, position, down: true)));
        if (id == _finger)
        {
            _events.Enqueue((Kind.Any, s => s.SetMousePosition(position)));
        }
    }

    public void FingerUp(int id, Vector2 position)
    {
        _events.Enqueue((Kind.Any, s => s.SetTouch(id, position, down: false)));
        if (id != _finger)
        {
            return;
        }

        _finger = null;
        _events.Enqueue((Kind.Release, s =>
        {
            s.SetMousePosition(position);
            s.SetMouseButton(MouseButton.Left, false);
        }));
    }

    public void KeyDown(Key key) => _events.Enqueue((Kind.Key, s => s.SetKey(key, true)));

    public void KeyUp(Key key) => _events.Enqueue((Kind.Any, s => s.SetKey(key, false)));

    /// <summary>A key pressed and let go at once, as an on-screen keyboard reports them.</summary>
    public void Press(Key key) => _events.Enqueue((Kind.Key, s =>
    {
        s.SetKey(key, true);
        s.SetKey(key, false);
    }));

    public void Type(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var typed = string.Concat(text.Where(c => !char.IsControl(c)));
        if (typed.Length > 0)
        {
            _events.Enqueue((Kind.Text, s =>
            {
                foreach (var character in typed)
                {
                    s.AddText(character);
                }
            }));
        }
    }

    /// <summary>Hands the next frame its events; the rest wait for the ones after it. Call once a frame.</summary>
    public void Drain(Action<Action<InputState>> post)
    {
        ArgumentNullException.ThrowIfNull(post);
        var last = Kind.Any; // the key or text this frame has
        var released = false;
        while (_events.TryPeek(out var next))
        {
            if (last == Kind.Key ? next.Kind is Kind.Key or Kind.Text : last == Kind.Text && next.Kind == Kind.Key)
            {
                return;
            }

            if (released && next.Kind == Kind.Press)
            {
                return;
            }

            _events.TryDequeue(out _);
            post(next.Apply);
            if (next.Kind == Kind.Press)
            {
                return;
            }

            released |= next.Kind == Kind.Release;
            last = next.Kind is Kind.Any or Kind.Release ? last : next.Kind;
        }
    }
}

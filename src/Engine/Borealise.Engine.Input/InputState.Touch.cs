// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

public enum TouchPhase
{
    /// <summary>Came down in this frame.</summary>
    Began,

    /// <summary>Is down, moving or not.</summary>
    Held,

    /// <summary>Was lifted in this frame; gone in the next.</summary>
    Ended,
}

/// <summary>A finger on the screen, in window pixels from the top-left corner like the mouse.</summary>
/// <param name="Id">The same as long as the finger is down.</param>
/// <param name="Delta">How far it moved since the last frame.</param>
/// <param name="Start">Where it came down.</param>
public readonly record struct Touch(int Id, Vector2 Position, Vector2 Delta, Vector2 Start, TouchPhase Phase);

/// <summary>Every finger on a touch screen. The first one is the mouse too, as before.</summary>
public sealed partial class InputState
{
    private readonly List<Touch> _touches = [];
    private readonly HashSet<int> _lifted = []; // came down and up within one frame: seen down first, lifted in the next

    /// <summary>The fingers on the screen, in the order they came down.</summary>
    public IReadOnlyList<Touch> Touches => _touches;

    /// <summary>A finger's news from the host, after <see cref="BeginFrame"/>: it came down, moved, or (not <paramref name="down"/>) was lifted.</summary>
    public void SetTouch(int id, Vector2 position, bool down)
    {
        _touchUsed |= down;
        var index = _touches.FindIndex(t => t.Id == id && t.Phase != TouchPhase.Ended && !_lifted.Contains(id));
        if (index < 0)
        {
            if (down && _touches.All(t => t.Id != id))
            {
                _touches.Add(new Touch(id, position, Vector2.Zero, position, TouchPhase.Began));
            }

            return;
        }

        var touch = _touches[index];
        touch = touch with { Position = position, Delta = touch.Delta + (position - touch.Position) };
        if (!down && touch.Phase == TouchPhase.Began)
        {
            _lifted.Add(id);
        }
        else if (!down)
        {
            touch = touch with { Phase = TouchPhase.Ended };
        }

        _touches[index] = touch;
    }

    private void BeginTouchFrame()
    {
        _touches.RemoveAll(t => t.Phase == TouchPhase.Ended);
        for (var i = 0; i < _touches.Count; i++)
        {
            _touches[i] = _touches[i] with { Delta = Vector2.Zero, Phase = _lifted.Remove(_touches[i].Id) ? TouchPhase.Ended : TouchPhase.Held };
        }
    }

    private void ReleaseTouches()
    {
        foreach (var touch in _touches.ToArray())
        {
            SetTouch(touch.Id, touch.Position, down: false);
        }
    }
}

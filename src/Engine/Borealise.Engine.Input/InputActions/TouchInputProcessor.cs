// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.InputActions;

/// <summary>
/// Fingers: "Press" (1 while one is down), "TwoFingers", "DragX"/"DragY" (pixels the first finger moved this frame, down is positive like
/// the mouse) and "SwipeLeft", "SwipeRight", "SwipeUp", "SwipeDown" (1 for the frame a finger has gone far enough). Nothing while the UI
/// has the pointer. The first finger is the mouse too, and on-screen controls are a gamepad.
/// </summary>
[InputProcessor("touch", Priority = 95)]
public sealed class TouchInputProcessor : InputProcessor
{
    /// <summary>How far a finger goes for a swipe, in window pixels.</summary>
    public const float SwipeDistance = 60f;

    private static readonly string[] All = ["Press", "TwoFingers", "DragX", "DragY", "SwipeLeft", "SwipeRight", "SwipeUp", "SwipeDown"];
    private readonly HashSet<int> _swiped = [];
    private string? _swipe;

    public override string DisplayName => "Touch";

    public override IReadOnlyList<string> Controls => All;

    public override bool Accepts(string control) => All.Contains(control, StringComparer.Ordinal);

    public override string NameOf(string control) => control switch
    {
        "Press" => "Tap",
        "TwoFingers" => "Two fingers",
        "DragX" or "DragY" => "Drag",
        "SwipeLeft" => "Swipe left",
        "SwipeRight" => "Swipe right",
        "SwipeUp" => "Swipe up",
        "SwipeDown" => "Swipe down",
        _ => control,
    };

    protected internal override void Process(InputState state, InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Player is null)
        {
            _swipe = FindSwipe(state);
            ReceivedInput |= state.Touches.Count > 0;
        }

        if (state.MouseCaptured)
        {
            return;
        }

        var down = state.Touches.Count(t => t.Phase != TouchPhase.Ended);
        foreach (var binding in frame.BindingsOf(this))
        {
            frame.Feed(this, binding, binding.Control switch
            {
                "Press" => down > 0 ? 1f : 0f,
                "TwoFingers" => down > 1 ? 1f : 0f,
                "DragX" => state.Touches.Count > 0 ? state.Touches[0].Delta.X : 0f,
                "DragY" => state.Touches.Count > 0 ? state.Touches[0].Delta.Y : 0f,
                _ => binding.Control == _swipe ? 1f : 0f,
            });
        }
    }

    /// <summary>Each finger swipes once, when it is far enough from where it came down.</summary>
    private string? FindSwipe(InputState state)
    {
        _swiped.RemoveWhere(id => state.Touches.All(t => t.Id != id || t.Phase == TouchPhase.Began));
        string? found = null;
        foreach (var touch in state.Touches)
        {
            var way = touch.Position - touch.Start;
            if (way.Magnitude >= SwipeDistance && _swiped.Add(touch.Id))
            {
                found ??= MathF.Abs(way.X) >= MathF.Abs(way.Y) ? (way.X < 0f ? "SwipeLeft" : "SwipeRight") : way.Y < 0f ? "SwipeUp" : "SwipeDown";
            }
        }

        return found;
    }
}

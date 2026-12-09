// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine.InputActions;

/// <summary>
/// The mouse: controls "Left", "Right", "Middle" (1 while held), "DeltaX"/"DeltaY" (pixels moved this frame) and
/// "ScrollX"/"ScrollY". Nothing while the UI has the pointer.
/// </summary>
[InputProcessor("mouse", Priority = 90)]
public sealed class MouseInputProcessor : InputProcessor
{
    private static readonly string[] Controls = ["Left", "Right", "Middle", "DeltaX", "DeltaY", "ScrollX", "ScrollY"];

    public override string DisplayName => "Mouse";

    public override bool Accepts(string control) => Controls.Contains(control, StringComparer.Ordinal);

    protected internal override void Process(InputState state, InputFrame frame)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(frame);
        if (state.MouseCaptured)
        {
            return;
        }

        foreach (var binding in frame.BindingsOf(this))
        {
            frame.Feed(this, binding, binding.Control switch
            {
                "Left" => state.IsMouseButtonDown(MouseButton.Left) ? 1f : 0f,
                "Right" => state.IsMouseButtonDown(MouseButton.Right) ? 1f : 0f,
                "Middle" => state.IsMouseButtonDown(MouseButton.Middle) ? 1f : 0f,
                "DeltaX" => state.MouseDelta.X,
                "DeltaY" => state.MouseDelta.Y,
                "ScrollX" => state.ScrollDelta.X,
                "ScrollY" => state.ScrollDelta.Y,
                _ => 0f,
            });
        }
    }
}

using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Every key and gamepad button the game knows. Change them here.</summary>
public static class Controls
{
    /// <summary>W A S D, the arrow keys, a gamepad's left stick or D-pad.</summary>
    public static Vector2 Move => Vector2.ClampMagnitude(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")), 1f);

    public static bool Ram => Input.GetKeyDown(Key.Space) || Input.GetKeyDown(Key.ShiftLeft) || Input.GetGamepadButtonDown(GamepadButton.A) || Input.GetGamepadButtonDown(GamepadButton.B);
}

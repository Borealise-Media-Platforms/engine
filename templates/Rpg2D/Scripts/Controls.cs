using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Every key and gamepad button the game knows. Change them here.</summary>
public static class Controls
{
    /// <summary>W A S D, the arrow keys, a gamepad's left stick or D-pad, the stick on a phone.</summary>
    public static Vector2 Move => Vector2.ClampMagnitude(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")), 1f);

    /// <summary>One button for everything: talk, open, go on in a conversation, and swing the sword where there is nobody to talk to.</summary>
    public static bool Act => Input.GetKeyDown(Key.Space) || Input.GetKeyDown(Key.E) || Input.GetKeyDown(Key.Enter) || Input.GetGamepadButtonDown(GamepadButton.A);

    public static bool Pause => Input.GetKeyDown(Key.Escape) || Input.GetKeyDown(Key.P) || Input.GetGamepadButtonDown(GamepadButton.Start);
}

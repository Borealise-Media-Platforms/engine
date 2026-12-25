using Borealise.Engine;

namespace {{Identifier}};

/// <summary>Every key and gamepad button the game knows. Change them here.</summary>
public static class Controls
{
    /// <summary>-1 is left, 1 is right: A and D, the arrow keys, a gamepad's left stick or D-pad.</summary>
    public static float Move => Input.GetAxis("Horizontal");

    /// <summary>True in the one frame the jump button goes down.</summary>
    public static bool Jump => Input.GetKeyDown(Key.Space) || Input.GetKeyDown(Key.W) || Input.GetKeyDown(Key.Up) || Input.GetGamepadButtonDown(GamepadButton.A);

    /// <summary>True as long as it is held.</summary>
    public static bool JumpHeld => Input.GetKey(Key.Space) || Input.GetKey(Key.W) || Input.GetKey(Key.Up) || Input.GetGamepadButton(GamepadButton.A);

    public static bool Confirm => Input.GetKeyDown(Key.Enter) || Input.GetKeyDown(Key.Space) || Input.GetGamepadButtonDown(GamepadButton.A);

    public static bool Pause => Input.GetKeyDown(Key.Escape) || Input.GetKeyDown(Key.P) || Input.GetGamepadButtonDown(GamepadButton.Start);
}

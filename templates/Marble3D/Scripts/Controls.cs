using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Every key, mouse and gamepad button the game knows. Change them here.</summary>
public static class Controls
{
    /// <summary>X to the right, Y away from the camera: W A S D, the arrow keys, a gamepad's left stick or D-pad.</summary>
    public static Vector2 Roll => Vector2.ClampMagnitude(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")), 1f);

    /// <summary>Turns the camera, -1 to 1: Q and E, or a gamepad's right stick.</summary>
    public static float Turn => Math.Clamp((Input.GetKey(Key.E) ? 1f : 0f) - (Input.GetKey(Key.Q) ? 1f : 0f) + Input.RightStick.X, -1f, 1f);

    public static bool Jump => Input.GetKeyDown(Key.Space) || Input.GetGamepadButtonDown(GamepadButton.A);

    public static bool Restart => Input.GetKeyDown(Key.R) || Input.GetGamepadButtonDown(GamepadButton.Back);

    public static bool Confirm => Input.GetKeyDown(Key.Enter) || Input.GetKeyDown(Key.Space) || Input.GetGamepadButtonDown(GamepadButton.A);

    public static bool Pause => Input.GetKeyDown(Key.Escape) || Input.GetKeyDown(Key.P) || Input.GetGamepadButtonDown(GamepadButton.Start);
}

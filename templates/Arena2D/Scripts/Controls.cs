using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>Every key, mouse and gamepad button the game knows. Change them here.</summary>
public static class Controls
{
    /// <summary>W A S D, the arrow keys, a gamepad's left stick or D-pad.</summary>
    public static Vector2 Move => Vector2.ClampMagnitude(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")), 1f);

    /// <summary>The right stick shoots where it points.</summary>
    public static Vector2 AimStick => Input.RightStick;

    /// <summary>The mouse shoots where it points.</summary>
    public static bool ShootAtMouse => Input.GetMouseButton(MouseButton.Left);

    /// <summary>One hand on the keyboard is enough: shoots at the nearest enemy.</summary>
    public static bool ShootAtNearest => Input.GetKey(Key.Space) || Input.GetGamepadButton(GamepadButton.A) || Input.RightTrigger > 0.3f;

    public static bool Dash => Input.GetKeyDown(Key.ShiftLeft) || Input.GetMouseButtonDown(MouseButton.Right) || Input.GetGamepadButtonDown(GamepadButton.B) || Input.GetGamepadButtonDown(GamepadButton.LeftShoulder);

    public static bool Confirm => Input.GetKeyDown(Key.Enter) || Input.GetKeyDown(Key.Space) || Input.GetGamepadButtonDown(GamepadButton.A);

    public static bool Pause => Input.GetKeyDown(Key.Escape) || Input.GetKeyDown(Key.P) || Input.GetGamepadButtonDown(GamepadButton.Start);
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine;

/// <summary>
/// Per-thread pointer to the scene currently executing callbacks. It backs the static <see cref="Time"/> and
/// <see cref="Input"/> facades so gameplay code reads like <c>Time.DeltaTime</c> while independent scenes
/// (editor, tests) on different threads never see each other's state. Entering a scene also makes its
/// <see cref="SceneSynchronizationContext"/> current, so awaits in game code resume on the game thread.
/// </summary>
internal static class SceneContext
{
    [ThreadStatic]
    private static Scene? _current;

    // The thread's own context before the outermost Enter, restored by the matching Exit.
    [ThreadStatic]
    private static SynchronizationContext? _outer;

    public static Scene Current => _current
        ?? throw new InvalidOperationException("Time and Input are only available inside scene callbacks (Awake, Start, Update, ...).");

    public static Scene? Enter(Scene scene)
    {
        var previous = _current;
        if (previous is null)
        {
            _outer = SynchronizationContext.Current;
        }

        _current = scene;
        SynchronizationContext.SetSynchronizationContext(scene.Synchronization);
        return previous;
    }

    public static void Exit(Scene? previous)
    {
        _current = previous;
        SynchronizationContext.SetSynchronizationContext(previous?.Synchronization ?? _outer);
        if (previous is null)
        {
            _outer = null;
        }
    }
}

/// <summary>Frame timing for gameplay code. Inside FixedUpdate, <see cref="DeltaTime"/> is the fixed step.</summary>
public static class Time
{
    /// <summary>Seconds since the previous frame (or the fixed step inside FixedUpdate), after time scale.</summary>
    public static float DeltaTime => SceneContext.Current.InFixedUpdate ? SceneContext.Current.FixedDeltaTime : SceneContext.Current.FrameTime.DeltaTime;

    public static float UnscaledDeltaTime => SceneContext.Current.FrameTime.UnscaledDeltaTime;

    public static float FixedDeltaTime => SceneContext.Current.FixedDeltaTime;

    /// <summary>Scaled seconds since the game started; it goes on from scene to scene (<see cref="TimeSinceSceneStart"/> does not).</summary>
    public static float TimeSinceStart => (float)SceneContext.Current.FrameTime.TotalTime;

    /// <summary>Scaled seconds since this scene started running.</summary>
    public static float TimeSinceSceneStart => (float)SceneContext.Current.SecondsSinceStart;

    public static long FrameCount => SceneContext.Current.FrameTime.FrameCount;

    /// <summary>
    /// Multiplier for <see cref="DeltaTime"/> and physics, from the next frame: 0 pauses the game (pause menus), 0.5 is
    /// slow motion. <see cref="UnscaledDeltaTime"/> and the game UI are not affected. Resets to 1 with a new scene.
    /// </summary>
    public static float TimeScale
    {
        get => SceneContext.Current.TimeScale;
        set => SceneContext.Current.TimeScale = value;
    }

    internal static FrameTime Frame => SceneContext.Current.FrameTime;
}

/// <summary>Keyboard, mouse and gamepad state for gameplay code. Reads nothing (all keys up) when the scene has no input source.</summary>
public static class Input
{
    private static InputState State => SceneContext.Current.Input ?? EmptyInput;

    private static InputState EmptyInput { get; } = new();

    /// <summary>Axis in [-1, 1]: "Horizontal" (A/D, arrows, the gamepad's left stick and D-pad), "Vertical" (S/W, the same), or custom axes.</summary>
    public static float GetAxis(string name) => State.GetAxis(name);

    /// <summary>
    /// An input action of the project or of code: <c>Input.Action("jump").WasPressed</c>. In a scene without a host's input it is never
    /// pressed.
    /// </summary>
    /// <exception cref="KeyNotFoundException">There is no such action.</exception>
    public static InputActions.InputAction Action(string name) => Actions is { } actions ? actions[name] : InputActions.InputAction.Idle(name);

    /// <summary>The same for one of several players at one computer, 0 for the first (<see cref="InputActions.InputManager.Player"/>).</summary>
    public static InputActions.InputAction Action(string name, int player) => Actions is { } actions ? actions.Player(player)[name] : InputActions.InputAction.Idle(name);

    /// <summary>What to press for an action on the device the player uses now: "Space", "A". For hints on the screen.</summary>
    public static string Hint(string action) => Actions?.Hint(action) ?? "";

    /// <summary>What the player used last: keyboard and mouse, a gamepad or a finger.</summary>
    public static InputDevice LastDevice => State.LastDevice;

    /// <summary>Every gamepad by its place, up to four; <see cref="GetGamepadButton"/> and the sticks here read the first connected one.</summary>
    public static IReadOnlyList<GamepadState> Gamepads => State.Gamepads;

    /// <summary>The game's input actions (sources discovered by the host); null in a scene with no host input.</summary>
    public static InputActions.InputManager? Actions => SceneContext.Current.Actions;

    public static bool GetKey(Key key) => State.IsKeyDown(key);

    public static bool GetKeyDown(Key key) => State.WasKeyPressed(key);

    public static bool GetKeyUp(Key key) => State.WasKeyReleased(key);

    public static bool GetMouseButton(MouseButton button) => State.IsMouseButtonDown(button);

    public static bool GetMouseButtonDown(MouseButton button) => State.WasMouseButtonPressed(button);

    public static bool GetMouseButtonUp(MouseButton button) => State.WasMouseButtonReleased(button);

    /// <summary>Cursor position in window pixels, origin top-left. Convert with <see cref="Camera.ScreenToWorld"/>.</summary>
    public static Vector2 MousePosition => State.MousePosition;

    /// <summary>How far the mouse moved in this frame, in window pixels; also while it is locked.</summary>
    public static Vector2 MouseDelta => State.MouseDelta;

    /// <summary>
    /// Hides the cursor and holds it, for a view the mouse turns. A browser does it at the next click, and Escape ends it there. In the
    /// editor's Game tab the cursor stays free. <c>CameraFollow3D</c> does this by itself.
    /// </summary>
    public static bool MouseLocked
    {
        get => State.MouseLocked;
        set => State.MouseLocked = value;
    }

    /// <summary>Whether something on the screen asks the player now, such as a conversation: characters and cameras of the engine wait for it.</summary>
    public static bool PointerNeeded => State.PointerNeeded;

    /// <summary>Lets the cursor go for this frame although it is locked: call it every frame while there is something to click.</summary>
    public static void NeedPointer() => State.NeedPointer();

    /// <summary>The last press was a finger on a touch screen, not a mouse (<see cref="InputState.PointerIsTouch"/>).</summary>
    public static bool PointerIsTouch => State.PointerIsTouch;

    public static Vector2 ScrollDelta => State.ScrollDelta;

    /// <summary>Every finger on a touch screen; the first one is the left mouse button as well.</summary>
    public static IReadOnlyList<Touch> Touches => State.Touches;

    public static bool GamepadConnected => State.GamepadConnected;

    /// <summary>
    /// Shakes the gamepad: <c>Input.Rumble(0.6f)</c> for a hit. Only when it is what the player plays with, not one that lies on the
    /// table; <c>Input.Gamepads[1].Rumble(...)</c> and <c>Input.Actions.Player(1).Rumble(...)</c> are for a certain one.
    /// </summary>
    public static void Rumble(float strength, float seconds = 0.2f) => Rumble(strength, strength, seconds);

    /// <inheritdoc cref="GamepadState.Rumble"/>
    public static void Rumble(float low, float high, float seconds)
    {
        if (State.LastDevice == InputDevice.Gamepad)
        {
            State.MainGamepad.Rumble(low, high, seconds);
        }
    }

    /// <summary>How strong every rumble is, 0 to 1: for the game's options, where 0 turns it off.</summary>
    public static float RumbleStrength { get => State.RumbleStrength; set => State.RumbleStrength = value; }

    public static bool GetGamepadButton(GamepadButton button) => State.IsGamepadButtonDown(button);

    public static bool GetGamepadButtonDown(GamepadButton button) => State.WasGamepadButtonPressed(button);

    public static bool GetGamepadButtonUp(GamepadButton button) => State.WasGamepadButtonReleased(button);

    /// <summary>The gamepad's left stick: +X right, +Y up, length 0 to 1. The axes "Horizontal" and "Vertical" have it too.</summary>
    public static Vector2 LeftStick => State.LeftStick;

    public static Vector2 RightStick => State.RightStick;

    /// <summary>0 to 1.</summary>
    public static float LeftTrigger => State.LeftTrigger;

    public static float RightTrigger => State.RightTrigger;
}

/// <summary>Scene switching for gameplay code.</summary>
public static class SceneManager
{
    /// <summary>The scene whose callbacks are running on this thread.</summary>
    /// <exception cref="InvalidOperationException">Called outside scene callbacks.</exception>
    public static Scene ActiveScene => SceneContext.Current;

    /// <summary>Replaces the running scene at the end of the current frame. Path is relative to the project's Assets folder.</summary>
    /// <exception cref="InvalidOperationException">The scene is not hosted by a runtime that can load scenes.</exception>
    public static void LoadScene(string path) => Loader.RequestLoad(path);

    /// <summary>Replaces the running scene at the end of the current frame.</summary>
    public static void LoadScene(AssetRef scene) => Loader.RequestLoad(scene);

    /// <summary>
    /// Replaces the running scene at the end of the current frame with a new, empty scene that <paramref name="build"/>
    /// fills in code (cameras, objects, components) instead of a scene file. Its components wake when it starts, after
    /// the runtime attached its services; DontDestroyOnLoad objects move in as with any other scene.
    /// </summary>
    public static void LoadScene(string name, Action<Scene> build)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(build);
        Loader.RequestBuild(name, build);
    }

    /// <summary>
    /// Textures still loading in the background (streamed levels being decoded), 0 when none: with it at 0 for a couple
    /// of drawn frames, what the scene shows is in at the quality it is drawn. Hosts without streaming load textures as
    /// they are first drawn and always report 0.
    /// </summary>
    public static int PendingAssetLoads => SceneContext.Current.Loader?.PendingAssetLoads ?? 0;

    private static ISceneLoader Loader =>
        SceneContext.Current.Loader ?? throw new InvalidOperationException("This scene is not hosted by a runtime that can load scenes.");
}

/// <summary>Implemented by the runtime host to service <see cref="SceneManager"/>.</summary>
public interface ISceneLoader
{
    void RequestLoad(string path);

    void RequestLoad(AssetRef scene);

    /// <summary>Services <see cref="SceneManager.LoadScene(string, Action{Scene})"/>: a scene built in code.</summary>
    /// <exception cref="NotSupportedException">This host only loads scene files.</exception>
    void RequestBuild(string name, Action<Scene> build) =>
        throw new NotSupportedException("This host only loads scenes from files.");

    /// <summary>Services <see cref="SceneManager.PendingAssetLoads"/>; 0 for hosts that load everything as it is drawn.</summary>
    int PendingAssetLoads => 0;
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.InputActions;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Scenes.Tests;

/// <summary>The project's actions, and a player who changes them: rebinding, hints, several gamepads, presses in physics steps.</summary>
public sealed class InputMapTests : IDisposable
{
    private const string Text = """
        { "schemaVersion": 1, "actions": [
          { "name": "jump", "kind": "button", "bindings": [ "keyboard/Space", "gamepad/A" ] },
          { "name": "fire", "bindings": [ "mouse/Left", { "control": "gamepad/RightTrigger", "deadZone": 0.5 } ] },
          { "name": "move", "kind": "vector", "bindings": [
            { "up": "keyboard/W", "left": "keyboard/A", "down": "keyboard/S", "right": "keyboard/D" },
            { "x": "gamepad/LeftX", "y": "gamepad/LeftY", "deadZone": 0.1 } ] },
          { "name": "zoom", "kind": "axis", "bindings": [ { "less": "keyboard/Q", "more": "keyboard/E", "scale": 0.5 } ] } ] }
        """;

    private readonly InputState _state = new();
    private readonly InputManager _input = Manager();

    public void Dispose() => _input.Dispose();

    private static InputManager Manager()
    {
        var manager = new InputManager(InputProcessorRegistry.Discover([typeof(InputManager).Assembly]));
        manager.Declare(InputMap.Parse(Text, "test").Actions);
        return manager;
    }

    private void Frame(params Key[] held) => Frame([], held);

    private void Frame(GamepadReading?[] pads, params Key[] held)
    {
        _state.BeginFrame();
        foreach (var key in Enum.GetValues<Key>())
        {
            _state.SetKey(key, held.Contains(key));
        }

        _state.SetGamepads(pads);
        _input.Update(_state);
    }

    private static GamepadReading Pad(float x = 0f, float trigger = 0f, params GamepadButton[] held) => new(new Vector2(x, 0f), default, 0f, trigger, held.Aggregate(0u, (bits, b) => bits | GamepadReading.Bit(b)));

    [Fact]
    public void AProjectsActions_AreReadWrittenAndPlayed()
    {
        var map = InputMap.Parse(Text, "test");
        Assert.Equal(map.Serialize(), InputMap.Parse(map.Serialize(), "again").Serialize());
        Assert.Contains("\"keyboard/Space\"", map.Serialize(), StringComparison.Ordinal);

        Frame(Key.Space, Key.A, Key.W, Key.Q);
        Assert.True(_input["jump"].WasPressed);
        Assert.True(_input["move"].Vector is { X: < -0.7f, Y: > 0.7f });
        Assert.Equal(-0.5f, _input["zoom"].Value);
        Assert.Same(_input["jump"], _input.Add("jump", InputActionKind.Button, new InputBinding("", "keyboard", "J"))); // code that adds it too gets the project's
        Assert.Contains("jump", Assert.Throws<KeyNotFoundException>(() => _input["jmup"]).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "actions": [ { "name": "a" }, { "name": "a" } ] }""")]
    [InlineData("""{ "actions": [ { "name": "a", "kind": "lever" } ] }""")]
    [InlineData("""{ "actions": [ { "name": "a", "bindings": [ "Space" ] } ] }""")]
    [InlineData("""{ "actions": [ { "name": "a", "bindings": [ { "control": "gamepad/LeftX", "deadZone": 1.5 } ] } ] }""")]
    [InlineData("""{ "schemaVersion": 99, "actions": [] }""")]
    [InlineData("not json")]
    public void ABrokenFile_IsSaid(string text) => Assert.Throws<SerializationException>(() => InputMap.Parse(text, "Input.json"));

    [Fact]
    public void Problems_NameKeysUsedTwice_AndControlsNoDeviceHas()
    {
        var map = InputMap.Parse("""{ "actions": [ { "name": "a", "bindings": [ "keyboard/E" ] }, { "name": "b", "bindings": [ "keyboard/E", "keyboard/Nope" ] }, { "name": "c" } ] }""", "test");
        Assert.Equal(["a: E is also used by b.", "b: Keyboard has no 'Nope'.", "b: E is also used by a.", "c: Nothing drives it yet."], map.Problems().Select(p => $"{p.Action}: {p.Message}"));
    }

    [Fact]
    public void DeadZones_AreTheBindingsOwn()
    {
        Frame([Pad(x: 0.15f, trigger: 0.45f)]);
        Assert.True(_input["move"].Vector.X is > 0f and < 0.1f); // the engine's own dead zone is 0.2
        Assert.False(_input["fire"].IsHeld);
        Assert.Equal(0f, _input["fire"].Value);
        Frame([Pad(trigger: 1f)]);
        Assert.True(_input["fire"].WasPressed);
    }

    [Fact]
    public void Rebinding_TakesTheNextKey_WithoutPlayingIt_AndIsKept()
    {
        InputBinding? chosen = null;
        Frame();
        var waiting = _input.Listen(_input.BindingsOf("jump")[0], b => chosen = b);
        Frame(Key.Enter); // the key that asked is still held
        Assert.True(waiting.IsWaiting);
        Frame();
        _state.BeginFrame();
        _state.SetKey(Key.J, true);
        Assert.False(_state.WasKeyPressed(Key.J));
        Assert.False(_state.ForUI.WasKeyPressed(Key.J));
        _input.Update(_state);
        Assert.Equal(("J", false), (chosen?.Control, _input["jump"].WasPressed));
        Frame(Key.J);
        Assert.False(_input["jump"].WasPressed || _state.IsKeyDown(Key.J));
        Frame();
        Frame(Key.J);
        Assert.True(_input["jump"].WasPressed);
        Frame([Pad(held: GamepadButton.A)]);
        Assert.True(_input["jump"].IsHeld); // its other binding stays

        using var next = Manager();
        next.Apply(_input.ToSave);
        Assert.Equal("J", next.BindingsOf("jump")[0].Control);
        next.ResetToDefaults("jump");
        Assert.Equal("Space", next.BindingsOf("jump")[0].Control);
        Assert.Empty(next.ToSave.Bindings);
    }

    [Fact]
    public void Rebinding_IsCancelledByEscape_AndADirectionTakesAStick()
    {
        var answers = new List<InputBinding?>();
        Frame();
        _input.Listen(_input.BindingsOf("jump")[0], answers.Add);
        Frame();
        Frame(Key.Escape);
        Assert.Null(Assert.Single(answers));
        Assert.False(_state.WasKeyPressed(Key.Escape)); // and opens no menu
        Frame();

        var left = _input.BindingsOf("move").Single(b => b.PartOf(InputActionKind.Vector) == InputPart.Left);
        _input.Listen(left, answers.Add, anyDevice: true);
        Frame();
        Frame([Pad(x: -0.9f)]);
        Assert.Equal(("LeftX", 1f), (answers[1]!.Control, answers[1]!.Scale)); // pushed left: left is left
    }

    [Fact]
    public void ActionsAddedLater_StillGetWhatThePlayerChose()
    {
        _input.Apply(new InputConfiguration { Bindings = [new("dash", "keyboard", "K")] });
        Assert.Single(_input.ToSave.Bindings);
        var dash = _input.Add("dash", InputActionKind.Button, new InputBinding("", "keyboard", "L"));
        Frame(Key.K);
        Assert.True(dash.IsHeld);
    }

    [Fact]
    public void Hints_FollowTheDeviceUsedLast()
    {
        Frame(Key.W);
        Assert.Equal(("Space", "W A S D", InputDevice.KeyboardAndMouse), (_input.Hint("jump"), _input.Hint("move"), _state.LastDevice));
        Frame([Pad()]);
        Assert.Equal("Space", _input.Hint("jump")); // connected, not used
        Frame([Pad(held: GamepadButton.B)]);
        Assert.Equal(("A", "Left stick", "RT"), (_input.Hint("jump"), _input.Hint("move"), _input.Hint("fire")));
        _state.BeginFrame();
        _state.SetTouch(1, Vector2.Zero, true);
        _state.SetMouseButton(MouseButton.Left, true);
        Assert.Equal(InputDevice.Touch, _state.LastDevice);
    }

    [Fact]
    public void Players_HaveTheirOwnGamepads()
    {
        var (first, second) = (_input.Player(0)["jump"], _input.Player(1)["jump"]);
        Frame([Pad(), Pad()]);
        Frame([Pad(), Pad(held: GamepadButton.A)]);
        Assert.Equal((false, true, false), (first.WasPressed, second.WasPressed, _input["jump"].WasPressed));
        Frame([Pad(), null], Key.Space);
        Assert.Equal((true, false), (first.WasPressed, second.IsHeld));
        _input.Player(1).UsesKeyboard = true;
        _input.Player(0).Gamepad = null;
        Frame([Pad(held: GamepadButton.A)], Key.Space);
        Assert.True(second.WasPressed);
        Assert.True(_state.Gamepads[0].WasPressed(GamepadButton.A));
    }

    [Fact]
    public void APress_IsSeenByOnePhysicsStep_HoweverTheyFall()
    {
        var jump = _input["jump"];
        bool Step()
        {
            _input.BeginStep();
            var seen = jump.WasPressed;
            _input.EndStep();
            return seen;
        }

        Frame(Key.Space);
        Frame(); // two frames without a step
        Assert.False(jump.WasPressed);
        Assert.Equal((true, false), (Step(), Step()));
        Frame(Key.Space);
        _input.ForgetForSteps();
        Assert.False(Step());
        Assert.True(jump.WasPressed); // the frame's own is as it was
    }

    [Fact]
    public void Swipes_AndTaps_AreControlsOfTheScreen()
    {
        var up = _input.Add("up", InputActionKind.Button, new InputBinding("", "touch", "SwipeUp"));
        void Finger(float y, bool down)
        {
            _state.BeginFrame();
            _state.SetTouch(1, new Vector2(100f, y), down);
            _input.Update(_state);
        }

        Finger(300f, true);
        Finger(260f, true);
        Assert.False(up.WasPressed);
        Finger(230f, true);
        Assert.True(up.WasPressed);
        Finger(100f, true);
        Assert.False(up.IsHeld); // once a finger
        Assert.Equal("touch", _input.CurrentMethod);
    }

    [Fact]
    public void ChangingTheProjectsActions_WhileItRuns_KeepsTheGamesObjects()
    {
        var jump = _input["jump"];
        _input.Declare([new InputActionDefinition { Name = "jump", Bindings = [new InputBindingSet(InputBindingShape.One, "keyboard/U")] }]);
        Frame(Key.U);
        Assert.True(jump.WasPressed);
        _input.Declare([new InputActionDefinition { Name = "jump", Bindings = [new InputBindingSet(InputBindingShape.One, "keyboard/Oops")] }]);
        Assert.Contains(_input.Problems, p => p.Message.Contains("Oops", StringComparison.Ordinal));
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.InputActions;

namespace Borealise.Engine.Platform.Tests;

/// <summary>Input actions over the engine's keyboard and mouse sources plus this assembly's fakes (<see cref="FakePad"/> and broken ones).</summary>
public sealed class InputActionsTests : IDisposable
{
    private readonly InputState _state = new();
    private readonly InputManager _input;
    private readonly InputAction _jump, _move;

    public InputActionsTests()
    {
        _input = new InputManager(InputProcessorRegistry.Discover([typeof(InputManager).Assembly, typeof(InputActionsTests).Assembly]));
        _jump = _input.Add("jump", InputActionKind.Button, new InputBinding("", "keyboard", "Space"), new InputBinding("", "pad", "A"));
        _move = _input.Add("move", InputActionKind.Vector,
            new InputBinding("", "keyboard", "D"), new InputBinding("", "keyboard", "A", -1f),
            new InputBinding("", "keyboard", "W", 1f, 1), new InputBinding("", "keyboard", "S", -1f, 1));
        FakePad.A = false;
    }

    public void Dispose() => _input.Dispose();

    private void Frame(params Key[] down)
    {
        _state.BeginFrame();
        foreach (var key in Enum.GetValues<Key>().Where(k => k != Key.Unknown))
        {
            _state.SetKey(key, down.Contains(key));
        }

        _input.Update(_state);
    }

    [Fact]
    public void Discovery_FindsSourcesByPriority_AndReportsTheBrokenOnes()
    {
        Assert.Equal(["keyboard", "touch", "mouse", "gamepad", "pad"], _input.Processors.Select(p => p.Id));
        var problems = string.Join("\n", _input.Problems.Select(p => $"{p.Source}: {p.Message}"));
        Assert.Contains("NotAProcessor: Not a concrete InputProcessor", problems, StringComparison.Ordinal);
        Assert.Contains("AbstractSource: Not a concrete InputProcessor", problems, StringComparison.Ordinal);
        Assert.Contains("keyboard: Id taken", problems, StringComparison.Ordinal);
        Assert.Contains("broken: Failed to start: no device", problems, StringComparison.Ordinal);
        Assert.DoesNotContain(_input.Problems, p => p.Critical); // only optional ones broke
    }

    [Fact]
    public void AButton_PressesOnce_HoldsAndReleases()
    {
        Frame(Key.Space);
        Assert.True(_jump.WasPressed && _jump.IsHeld);
        Frame(Key.Space);
        Assert.False(_jump.WasPressed);
        Assert.True(_jump.IsHeld);
        Frame();
        Assert.True(_jump.WasReleased && !_jump.IsHeld);
    }

    [Fact]
    public void Movement_CancelsOpposites_AndIsNoFasterDiagonally()
    {
        Frame(Key.A, Key.D, Key.W);
        Assert.Equal(new Mathematics.Vector2(0f, 1f), _move.Vector);
        Frame(Key.D, Key.W);
        Assert.Equal(1f, _move.Vector.Magnitude, 3);
    }

    [Fact]
    public void AContext_HidesWhatItDoesNotList_AndAHeldKeyIsNoNewPressAfter()
    {
        var chat = new InputContext("chat", 10, new HashSet<string> { "move" });
        _input.Contexts.Push(chat);
        Frame(Key.Space, Key.W);
        Assert.False(_jump.IsHeld);
        Assert.True(_move.IsHeld);

        _input.Contexts.Remove(chat);
        Frame(Key.Space);
        Assert.True(_jump.IsHeld);
        Assert.False(_jump.WasPressed); // held through the context: not pressed now
    }

    [Fact]
    public void KeysTheUITook_DoNotReachActions()
    {
        _state.BeginFrame();
        _state.SetKey(Key.Space, true);
        _state.TakeForUI(Key.Space); // a focused button clicked on Space
        _input.Update(_state);
        Assert.False(_jump.WasPressed);
    }

    [Fact]
    public void TheKeyboard_ReportsTheNextKey_ButNotOneTheUITook()
    {
        var keyboard = (KeyboardInputProcessor)_input.Processor("keyboard")!;
        var heard = new List<Key>();
        keyboard.KeyPressed += heard.Add;
        Frame(Key.Q);
        _state.BeginFrame();
        _state.SetKey(Key.Q, false);
        _state.SetKey(Key.Tab, true);
        _state.TakeForUI(Key.Tab);
        _input.Update(_state);
        Assert.Equal([Key.Q], heard);
    }

    [Fact]
    public void Rebinding_ReplacesDefaults_BadBindingsAreDropped_AndResetRestores()
    {
        _input.Apply(new InputConfiguration
        {
            Bindings = [new("jump", "keyboard", "J"), new("jump", "keyboard", "NoSuchKey"), new("nope", "keyboard", "K")],
            Processors = { ["keyboard"] = false, ["mouse"] = false },
        });
        Assert.Equal(2, _input.Problems.Count(p => p.Source == "configuration"));
        Assert.True(_input.Processor("keyboard")!.Enabled); // required
        Assert.False(_input.Processor("mouse")!.Enabled);
        Frame(Key.Space);
        Assert.False(_jump.IsHeld);
        Frame(Key.J);
        Assert.True(_jump.IsHeld);

        _input.ResetToDefaults();
        Frame(Key.Space);
        Assert.True(_jump.IsHeld);
    }

    [Fact]
    public void TheCurrentMethod_FollowsInput_NotPresence()
    {
        Frame();
        Assert.Null(_input.CurrentMethod);
        Frame(Key.Space);
        Assert.Equal("keyboard", _input.CurrentMethod);
        FakePad.A = true;
        Frame();
        Assert.Equal(("pad", "keyboard"), (_input.CurrentMethod, _input.LastMethod));
        Assert.True(_jump.IsHeld); // both sources drive the one action
    }

    [Fact]
    public void Reset_ReleasesEverything_UntilLetGo()
    {
        Frame(Key.Space);
        _input.Reset();
        Frame(Key.Space);
        Assert.False(_jump.WasPressed);
        Frame();
        Frame(Key.Space);
        Assert.True(_jump.WasPressed);
    }
}

/// <summary>A controller stand-in: control "A" reads <see cref="A"/>.</summary>
[InputProcessor("pad", Priority = 50)]
public sealed class FakePad : InputProcessor
{
    public static bool A { get; set; }

    public override bool Accepts(string control) => control == "A";

    protected override void Process(InputState state, InputFrame frame)
    {
        foreach (var binding in frame.BindingsOf(this))
        {
            frame.Feed(this, binding, A ? 1f : 0f);
        }
    }
}

[InputProcessor("broken")]
public sealed class BrokenSource : InputProcessor
{
    public override bool Accepts(string control) => false;

    public override void Initialize() => throw new InvalidOperationException("no device");

    protected override void Process(InputState state, InputFrame frame)
    {
    }
}

[InputProcessor("keyboard", Priority = -1)]
public sealed class DuplicateKeyboard : InputProcessor
{
    public override bool Accepts(string control) => false;

    protected override void Process(InputState state, InputFrame frame)
    {
    }
}

[InputProcessor("abstract")]
public abstract class AbstractSource : InputProcessor;

[InputProcessor("notone")]
public sealed class NotAProcessor;

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Platform.Tests;

public class HostInputEventsTests
{
    private readonly HostInputEvents _queue = new();
    private readonly InputState _input = new();

    [Fact]
    public void EveryBackspaceIsAPressOfItsOwn()
    {
        for (var i = 0; i < 3; i++)
        {
            _queue.Press(Key.Backspace);
        }

        for (var i = 0; i < 3; i++)
        {
            Frame();
            Assert.True(_input.WasKeyPressed(Key.Backspace));
        }

        Frame();
        Assert.False(_input.WasKeyPressed(Key.Backspace));
    }

    [Fact]
    public void TextAndKeysKeepTheirOrder()
    {
        _queue.Type("ab");
        _queue.Type("c");
        _queue.Press(Key.Backspace);
        _queue.Type("ż");

        Frame();
        Assert.Equal("abc", _input.TextInput);
        Assert.False(_input.WasKeyPressed(Key.Backspace));
        Frame();
        Assert.Equal("", _input.TextInput);
        Assert.True(_input.WasKeyPressed(Key.Backspace));
        Frame();
        Assert.Equal("ż", _input.TextInput);
    }

    [Fact]
    public void AQuickTapIsHeldForAFrame()
    {
        _queue.FingerDown(0, new Vector2(5, 6));
        _queue.FingerUp(0, new Vector2(5, 6));

        Frame();
        Assert.True(_input.WasMouseButtonPressed(MouseButton.Left) && _input.IsMouseButtonDown(MouseButton.Left) && _input.PointerIsTouch);
        Frame();
        Assert.True(_input.WasMouseButtonReleased(MouseButton.Left));
    }

    [Fact]
    public void TwoQuickTapsStayTwo()
    {
        for (var i = 0; i < 2; i++)
        {
            _queue.FingerDown(0, new Vector2(5 + i, 6));
            _queue.FingerUp(0, new Vector2(5 + i, 6));
        }

        Frame();
        Assert.True(_input.WasMouseButtonPressed(MouseButton.Left));
        Frame();
        Assert.True(_input.WasMouseButtonReleased(MouseButton.Left) && !_input.WasMouseButtonPressed(MouseButton.Left));
        Assert.Equal(new Vector2(5, 6), _input.MousePosition);
        Frame();
        Assert.True(_input.WasMouseButtonPressed(MouseButton.Left) && _input.IsMouseButtonDown(MouseButton.Left));
    }

    [Fact]
    public void ASecondFingerNeverMovesThePointer()
    {
        Assert.True(_queue.FingerDown(0, new Vector2(10, 10)));
        Assert.False(_queue.FingerDown(1, new Vector2(500, 10)));
        _queue.FingerMoved(1, new Vector2(510, 10));
        _queue.FingerMoved(0, new Vector2(12, 10));
        Frame();
        Frame();
        Assert.Equal(new Vector2(12, 10), _input.MousePosition);

        _queue.FingerUp(0, new Vector2(12, 10));
        _queue.FingerMoved(1, new Vector2(520, 10)); // it stays down, but it is not the pointer
        Frame();
        Assert.False(_input.IsMouseButtonDown(MouseButton.Left));
        Assert.Equal(new Vector2(12, 10), _input.MousePosition);
        _queue.FingerUp(1, new Vector2(520, 10));
        Assert.True(_queue.FingerDown(2, new Vector2(1, 1)));
    }

    [Fact]
    public void AHeldKeyStaysDownUntilItIsUp()
    {
        _queue.KeyDown(Key.W);
        Frame();
        Frame();
        Assert.True(_input.IsKeyDown(Key.W));
        _queue.KeyUp(Key.W);
        Frame();
        Assert.False(_input.IsKeyDown(Key.W));
    }

    private void Frame()
    {
        _input.BeginFrame();
        _queue.Drain(apply => apply(_input));
    }
}

public class TextCompositionTests
{
    private readonly TextComposition _word;
    private string _field = "";

    public TextCompositionTests() => _word = new TextComposition(t => _field += t, () =>
        _field = _field[..^(_field.Length > 1 && char.IsLowSurrogate(_field[^1]) ? 2 : 1)]);

    [Fact]
    public void AWordTypedLetterByLetterIsNotRepeated()
    {
        foreach (var text in new[] { "z", "zo", "zol", "żół", "żółw" })
        {
            _word.Set(text);
            Assert.Equal(text, _field);
        }

        _word.Commit("żółw");
        _word.Commit(" ");
        Assert.Equal("żółw ", _field);
    }

    [Fact]
    public void ASuggestionReplacesTheWordOnly()
    {
        _word.Commit("hej ");
        _word.Set("brzecz");
        _word.Commit("brzęczy ");
        Assert.Equal("hej brzęczy ", _field);
    }

    [Fact]
    public void DeletingAndFinishingTheWord()
    {
        _word.Set("abc");
        _word.Set("ab");
        _word.Finish();
        _word.Set("x");
        Assert.Equal("abx", _field);
        _word.Set("");
        Assert.Equal("ab", _field);
    }

    [Fact]
    public void DeletingAnEmojiLeavesTheLetterBeforeIt()
    {
        _word.Commit("ab😀");
        _word.Delete(2); // UTF-16 units
        Assert.Equal("ab", _field);
        _word.Commit("😀");
        _word.DeleteCharacters(2);
        Assert.Equal("a", _field);
    }

    [Fact]
    public void AnEmojiIsReplacedWhole()
    {
        _word.Set("😀");
        _word.Set("😁"); // the same first half
        Assert.Equal("😁", _field);
    }
}

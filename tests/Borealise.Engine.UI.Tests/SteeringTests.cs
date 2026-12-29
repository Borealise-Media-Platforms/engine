// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

/// <summary>Walking a menu with arrows, the D-pad and the stick.</summary>
public sealed class SteeringTests
{
    private static UIHarness Of(params UIElement[] elements)
    {
        var ui = new UIHarness();
        ui.Context.TakesGamepad = true;
        foreach (var element in elements)
        {
            ui.Context.Root.AddChild(element);
        }

        ui.Frame();
        return ui;
    }

    private static Button At(string name, float x, float y, float width = 80, float height = 30) => new() { Name = name, Left = x, Top = y, Width = width, Height = height };

    private static GamepadReading Pad(Vector2 stick, params GamepadButton[] buttons) => new(stick, Vector2.Zero, 0f, 0f, buttons.Aggregate(0u, (all, b) => all | GamepadReading.Bit(b)));

    private static void Push(UIHarness ui, GamepadButton button)
    {
        ui.Input.SetGamepad(Pad(Vector2.Zero, button));
        ui.Frame();
        ui.Input.SetGamepad(Pad(Vector2.Zero));
        ui.Frame();
    }

    private static string At(UIHarness ui) => ui.Context.Focused?.Name ?? "";

    [Fact]
    public void AGrid_IsWalkedEveryWay_AndStopsAtItsEdges()
    {
        using var ui = Of([.. Enumerable.Range(0, 9).Select(i => At($"{i}", 20 + (i % 3 * 100), 20 + (i / 3 * 50)))]);
        ui.Press(Key.Down);
        Assert.Equal("0", At(ui)); // the first press shows where it is
        Assert.True(ui.Context.FocusVisible);
        for (var i = 0; i < 9; i++)
        {
            foreach (var (key, button, x, y) in new[] { (Key.Left, GamepadButton.DpadLeft, -1, 0), (Key.Right, GamepadButton.DpadRight, 1, 0), (Key.Up, GamepadButton.DpadUp, 0, -1), (Key.Down, GamepadButton.DpadDown, 0, 1) })
            {
                var (toX, toY) = (Math.Clamp((i % 3) + x, 0, 2), Math.Clamp((i / 3) + y, 0, 2));
                ui.Context.SetFocus(ui.Context.Root.Find($"{i}"));
                ui.Press(key);
                Assert.Equal($"{toX + (toY * 3)}", At(ui));
                ui.Context.SetFocus(ui.Context.Root.Find($"{i}"));
                Push(ui, button);
                Assert.Equal($"{toX + (toY * 3)}", At(ui));
            }
        }
    }

    [Fact]
    public void UnevenColumns_GoStraight_BeforeNearer()
    {
        using var ui = Of(At("a", 20, 20), At("near", 110, 55), At("far", 400, 20), At("below", 20, 200), At("wide", 20, 300, 400));
        ui.Context.SetFocus(ui.Context.Root.Find("a"));
        ui.Press(Key.Right);
        Assert.Equal("far", At(ui));
        ui.Context.SetFocus(ui.Context.Root.Find("a"));
        ui.Press(Key.Down);
        Assert.Equal("below", At(ui));
        ui.Press(Key.Down);
        Assert.Equal("wide", At(ui));
    }

    [Fact]
    public void AChosenNeighbour_GoesFirst_AndALostOneIsLeftOut()
    {
        var (a, c) = (At("a", 20, 20), At("c", 20, 200));
        using var ui = Of(a, At("b", 20, 100), c);
        (a.FocusDown, a.FocusUp, c.FocusUp) = ("c", "c", "gone");
        ui.Context.SetFocus(a);
        ui.Press(Key.Down);
        Assert.Equal("c", At(ui));
        ui.Press(Key.Up);
        Assert.Equal("b", At(ui));
        ui.Context.SetFocus(a);
        ui.Press(Key.Up);
        Assert.Equal("c", At(ui));
    }

    [Fact]
    public void AList_ScrollsAlong_AndItsHiddenRowsAreNotGoneToFromOutside()
    {
        var list = new ScrollView { Left = 20, Top = 20, Width = 200, Height = 100 };
        for (var i = 0; i < 10; i++)
        {
            list.Content.AddChild(new Button { Name = $"{i}", Height = 40 });
        }

        using var ui = Of(list, At("footer", 20, 200));
        ui.Context.SetFocus(ui.Context.Root.Find("footer"));
        ui.Press(Key.Up);
        Assert.Equal("2", At(ui)); // half of it is seen
        for (var i = 0; i < 7; i++)
        {
            ui.Press(Key.Down);
        }

        Assert.Equal("9", At(ui));
        Assert.Equal(list.MaxOffset, list.ScrollOffset);
        ui.Press(Key.Down);
        Assert.Equal("footer", At(ui));
    }

    [Fact]
    public void ASlider_KeepsLeftAndRight_AField_ItsOwn()
    {
        var slider = new Slider { Name = "slider", Left = 20, Top = 60, Width = 200, Height = 20, Value = 0.5f };
        var field = new TextField { Name = "field", Left = 20, Top = 100, Width = 200, Height = 30, Text = "ab" };
        using var ui = Of(At("a", 20, 20), slider, field, At("b", 20, 160), At("side", 400, 60));
        ui.Context.SetFocus(slider);
        Push(ui, GamepadButton.DpadRight);
        Assert.Equal(("slider", 0.55f), (At(ui), MathF.Round(slider.Value, 2)));
        Push(ui, GamepadButton.DpadDown);
        Assert.Equal(("field", 0.55f), (At(ui), MathF.Round(slider.Value, 2)));
        ui.Press(Key.Left);
        Push(ui, GamepadButton.A);
        Assert.Equal(("field", "ab"), (At(ui), field.Text));
        ui.Press(Key.Down);
        Assert.Equal("b", At(ui));
        ui.Context.TakesGamepad = false; // as before without it
        ui.Context.SetFocus(slider);
        ui.Press(Key.Up);
        Assert.Equal(("slider", 0.6f), (At(ui), MathF.Round(slider.Value, 2)));
    }

    [Fact]
    public void ADropdown_IsPassed_AndChosenFromWhenOpen()
    {
        var list = new Dropdown { Name = "list", Left = 20, Top = 60, Width = 200, Height = 30 };
        list.Options.AddRange(["x", "y", "z"]);
        list.SelectedIndex = 0;
        using var ui = Of(At("a", 20, 20), list, At("b", 20, 120));
        ui.Context.SetFocus(list);
        Push(ui, GamepadButton.A); // shows it
        Push(ui, GamepadButton.A);
        Push(ui, GamepadButton.DpadDown);
        Assert.Equal((true, 1), (list.IsOpen, list.SelectedIndex));
        Push(ui, GamepadButton.B);
        Assert.False(list.IsOpen);
        Push(ui, GamepadButton.DpadDown);
        Assert.Equal(("b", 1), (At(ui), list.SelectedIndex));
    }

    [Fact]
    public void ADialog_KeepsTheFocus_AndBClosesIt()
    {
        using var ui = Of(At("a", 20, 20), At("b", 20, 500));
        ui.Context.SetFocus(ui.Context.Root.Find("a"));
        var closed = 0;
        ui.Context.Back = _ => { closed += 10; return true; };
        var dialog = Dialog.Open(ui.Context, "Sure?", null, true, new Button { Name = "yes", Text = "Yes" }, new Button { Name = "no", Text = "No" });
        dialog.Closed += () => closed++;
        ui.Frame(1f);
        Push(ui, GamepadButton.DpadRight);
        Assert.Equal("no", At(ui));
        Push(ui, GamepadButton.DpadDown);
        Push(ui, GamepadButton.DpadUp);
        Assert.True(At(ui) is "yes" or "no", At(ui));
        Push(ui, GamepadButton.B);
        Assert.Equal((1, "a"), (closed, At(ui)));
        Push(ui, GamepadButton.B);
        Assert.Equal(11, closed);
    }

    [Fact]
    public void AHeldStick_Steps_Waits_AndGoesOn()
    {
        using var ui = Of([.. Enumerable.Range(0, 20).Select(i => At($"{i}", 20, 20 + (i * 28), 80, 20))]);
        ui.Context.SetFocus(ui.Context.Root.Find("0"));
        void Hold(float y, float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.02f)
            {
                ui.Input.SetGamepad(Pad(new Vector2(0f, y)));
                ui.Frame(0.02f);
            }
        }

        Hold(-1f, 0.3f);
        Assert.Equal("1", At(ui));
        Hold(-0.5f, 0.04f); // a little less is still the same push
        Assert.Equal("1", At(ui));
        Hold(-1f, 0.6f);
        Assert.InRange(int.Parse(At(ui), System.Globalization.CultureInfo.InvariantCulture), 5, 8);
    }

    [Fact]
    public void ThePress_DoesNotReachTheGame_UntilItIsLetGo()
    {
        var clicks = 0;
        var play = At("a", 20, 20);
        play.Clicked += () => clicks++;
        var scene = new Scene();
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => [], null));
        var context = system.CreateContext();
        context.Root.AddChild(play);
        var input = new InputState();
        void Frame(Vector2 stick, params GamepadButton[] buttons)
        {
            input.BeginFrame();
            input.SetGamepad(Pad(stick, buttons));
            system.Update(input, new Vector2(800, 600), 1f, 0.016f);
        }

        Frame(new(1f, 0f), GamepadButton.A); // without the switch all of it is the game's
        Assert.True(input.WasGamepadButtonPressed(GamepadButton.A) && input.LeftStick.X > 0.9f && context.Focused is null);
        Frame(default);
        context.TakesGamepad = true;
        Frame(default); // it opens with its first button chosen, as the pad is what was used last
        Assert.Same(play, context.Focused);
        Frame(new(1f, 0f), GamepadButton.A, GamepadButton.X);
        Assert.Equal((1, Vector2.Zero, 0f), (clicks, input.LeftStick, input.GetAxis("Horizontal")));
        Assert.False(input.IsGamepadButtonDown(GamepadButton.A) || input.Gamepads[0].WasPressed(GamepadButton.A));
        Assert.True(input.WasGamepadButtonPressed(GamepadButton.X));
        context.Visible = false;
        Frame(new(1f, 0f), GamepadButton.A); // closed with A still down: the character walks, and does not jump
        Assert.True(input.LeftStick.X > 0.9f && !input.IsGamepadButtonDown(GamepadButton.A));
        Frame(default);
        Assert.False(input.WasGamepadButtonReleased(GamepadButton.A));
        Frame(default, GamepadButton.A);
        Assert.True(input.WasGamepadButtonPressed(GamepadButton.A));
    }

    [Fact]
    public void AStickHeldSinceBefore_DoesNotMoveIt_AndAGoneElementPassesItOn()
    {
        using var ui = Of(At("a", 20, 20), At("b", 20, 60), At("c", 20, 100));
        ui.Context.FirstFocus = "b";
        ui.Context.Visible = false;
        ui.Input.SetGamepad(Pad(new(0f, -1f)));
        ui.Frame();
        ui.Context.Visible = true;
        ui.Frame();
        ui.Input.SetGamepad(Pad(new(0f, -1f)));
        ui.Frame(1f);
        Assert.Equal("b", At(ui));
        ui.Input.SetGamepad(Pad(default));
        ui.Frame();
        ui.Context.Root.Find("b")!.RemoveFromParent();
        ui.Frame();
        ui.Frame();
        Assert.True(At(ui) is "a" or "c", At(ui));
    }

    [Fact]
    public void AClick_HidesTheFrame_AndAPadShowsItAgain_BeforeItPresses()
    {
        var clicks = 0;
        var a = At("a", 20, 20);
        a.Clicked += () => clicks++;
        using var ui = Of(a, At("b", 20, 60));
        ui.Press(Key.Down);
        ui.Click(a);
        Assert.Equal((1, false), (clicks, ui.Context.FocusVisible));
        Push(ui, GamepadButton.A);
        Assert.Equal((1, true), (clicks, ui.Context.FocusVisible));
        Push(ui, GamepadButton.A);
        Assert.Equal(2, clicks);
    }
}

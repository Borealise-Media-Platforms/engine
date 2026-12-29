// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Tests;

public sealed class UIChecksTests : IDisposable
{
    private readonly UIContext _context = new(Font.LoadDefault());
    private readonly Panel _root;

    public UIChecksTests() =>
        _root = _context.Root.AddChild(new Panel { Layout = LayoutMode.Absolute, Width = UIUnit.Percent(100f), Height = UIUnit.Percent(100f) });

    public void Dispose() => _context.Dispose();

    private IReadOnlyList<UIWarning> Look(float width = 1280f, float height = 720f, bool touch = false)
    {
        _context.Update(new InputState().ForUI, new Vector2(width, height), 1f, 0f);
        return UIChecks.Look(_root, _context, "Here", touch);
    }

    private void Only(UIElement element, UIProblem problem, bool touch = false)
    {
        var warning = Assert.Single(Look(touch: touch));
        Assert.Equal((element, problem), (warning.Element, warning.Problem));
        element.WithoutWarnings = true;
        Assert.Empty(Look(touch: touch));
    }

    private T Add<T>(T element, float x, float y, float width, float height)
        where T : UIElement
    {
        (element.Left, element.Top, element.Width, element.Height) = (x, y, width, height);
        return _root.AddChild(element);
    }

    [Fact]
    public void WhatReachesOut_IsTiedToTheNearestEdge()
    {
        var button = Add(new Button { Text = "Play" }, 1100f, 300f, 150f, 50f);
        Assert.Empty(Look());
        var warning = Assert.Single(Look(800f));
        Assert.Equal((UIProblem.OffScreen, true), (warning.Problem, warning.Cure is not null));
        Look(); // the screen that is edited
        Assert.True(UIChecks.Fix(warning, _context.Size));
        Assert.Empty(Look(800f));
        Look();
        Assert.Equal(new Rect(1100f, 300f, 150f, 50f), button.Bounds);
        button.Left = 200f;
        Assert.Null(Assert.Single(Look()).Cure); // tied there already
    }

    [Fact]
    public void WhatItsParentCutsOff_AndAListTooNarrow()
    {
        var panel = Add(new Panel { Overflow = Overflow.Clip, Layout = LayoutMode.Absolute }, 100f, 100f, 200f, 200f);
        var inside = panel.AddChild(new Panel { Left = 150f, Width = 100f, Height = 20f });
        Only(inside, UIProblem.CutByParent);
        var list = Add(new ScrollView(), 400f, 100f, 200f, 200f);
        list.Content.AddChild(new Panel { Width = 50f, Height = 900f }); // it scrolls
        Only(list.Content.AddChild(new Panel { Width = 300f, Height = 20f }), UIProblem.CutByParent);
    }

    [Fact]
    public void Fingers_NeedRoom_AMouseDoesNot()
    {
        var small = Add(new Button { Text = "OK" }, 100f, 100f, 60f, 30f);
        Assert.Empty(Look());
        Only(small, UIProblem.SmallForFinger, touch: true);
        small.WithoutWarnings = false;
        _context.FingerSize = UIChecks.Finger;
        Assert.Empty(Look(touch: true));
        Only(Add(new Button { Text = "No" }, 164f, 100f, 60f, 60f), UIProblem.CloseTogether, touch: true);
    }

    [Fact]
    public void AButtonUnderSomething_CannotBePressed()
    {
        var button = Add(new Button { Text = "OK" }, 100f, 100f, 100f, 60f);
        button.AddChild(new Label { Text = "in it", HitTestVisible = true, Width = UIUnit.Percent(100f), Height = UIUnit.Percent(100f) });
        var over = Add(new Panel { BackgroundColor = Color.Red }, 90f, 90f, 200f, 200f);
        Assert.Same(over, Assert.Single(Look()).Other);
        over.HitTestVisible = false;
        Assert.Empty(Look());
        over.HitTestVisible = null;
        Only(button, UIProblem.Covered);
    }

    [Fact]
    public void Texts_AreReadable_AndWhole()
    {
        Only(Add(new Label { Text = "Something much longer" }, 10f, 10f, 50f, 30f), UIProblem.TextCut);
        Only(Add(new Label { Text = "tiny", FontSize = 8f }, 10f, 100f, 50f, 30f), UIProblem.SmallText);
        var wrong = Add(new Panel { MinWidth = 100f, MaxWidth = 50f }, 10f, 200f, 60f, 30f);
        Only(wrong, UIProblem.SizesDisagree);
    }

    [Fact]
    public void TheSameOnSeveralScreens_IsOneWarning()
    {
        var button = new Button();
        UIWarning On(string screen, string? cure = null) => new(button, UIProblem.OffScreen, "out", [screen]) { Cure = cure };
        var one = Assert.Single(UIChecks.Together([On("A"), On("B", "tie"), On("A")]));
        Assert.Equal(["A", "B"], one.Screens);
        Assert.Equal("tie", one.Cure);
    }

    /// <summary>Ready things must be ready: with sizes for fingers on, nothing in them is to be warned about. Only on the smallest phones their texts are too small, and the maker is told.</summary>
    [Theory]
    [InlineData(1280f, 720f, false)]
    [InlineData(915f, 412f, true)]
    [InlineData(412f, 915f, true)]
    [InlineData(1024f, 768f, true)]
    [InlineData(640f, 360f, true)]
    [InlineData(360f, 640f, true)]
    public void EveryPieceOfThePalette_IsFineOnEveryScreen(float width, float height, bool touch)
    {
        _context.FitDesign(UIWiring.Design);
        _context.FingerSize = touch ? UIChecks.Finger : 0f;
        List<string> problems = [];
        foreach (var piece in UIPieces.All)
        {
            var made = _root.AddChild(piece.Make());
            (made.Anchor, made.Pivot) = piece.IsScreen ? (Vector2.Zero, Vector2.Zero) : (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            if (piece.IsScreen)
            {
                (made.Width, made.Height) = (UIUnit.Percent(100f), UIUnit.Percent(100f));
            }

            problems.AddRange(Look(width, height, touch).Where(w => w.Problem != UIProblem.SmallText || MathF.Min(width, height) > 400f).Select(w => $"{piece.Name}: {UIChecks.Name(w.Element)} {w.Text}"));
            _root.RemoveChild(made);
        }

        Assert.Empty(problems);
    }

    [Fact]
    public void ANewScreen_FitsLikeTheOthersOfTheScene()
    {
        var scene = new Scene();
        var first = UIWiring.Place(scene, Guid.NewGuid(), "Hud");
        Assert.Equal(new UIDesign(UIWiring.Design, UIFit.Whole, 0f), UIWiring.DesignOf(first));
        (first.DesignedFor, first.Fit, first.FingerSize) = (new Vector2(320f, 180f), UIFit.WholePixels, 44f);
        Assert.Equal(UIWiring.DesignOf(first), UIWiring.DesignOf(UIWiring.Place(scene, Guid.NewGuid(), "Menu")));
    }
}

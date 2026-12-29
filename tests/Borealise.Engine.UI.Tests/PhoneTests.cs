// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Reactivity;
using Borealise.Engine.UI.Widgets;
using Xunit;

namespace Borealise.Engine.UI.Tests;

/// <summary>What a small touch screen asks of the widgets: swipes, touch sizes, pages that scroll as one, dialogs that fit.</summary>
public sealed class PhoneTests
{
    private static UIElement Tall(float height = 1000f) => new() { Width = 100, Height = height, HitTestVisible = true };

    private static void Press(UIHarness ui, Vector2 at)
    {
        ui.Input.PointerIsTouch = true;
        ui.Input.SetMousePosition(at);
        ui.Input.SetMouseButton(MouseButton.Left, true);
        ui.Frame();
    }

    private static void Drag(UIHarness ui, Vector2 to)
    {
        ui.Input.SetMousePosition(to);
        ui.Frame();
    }

    private static void Release(UIHarness ui)
    {
        ui.Input.SetMouseButton(MouseButton.Left, false);
        ui.Frame();
    }

    [Fact]
    public void Swipe_GoesOn_WhenTheRowUnderTheFingerIsRebuilt()
    {
        using var ui = new UIHarness(200, 100);
        var view = ui.Context.Root.AddChild(new ScrollView { Width = 200, Height = 100 });
        var row = view.Content.AddChild(Tall());
        ui.Frame();
        Press(ui, new(50, 80));
        row.Dispose(); // the list refreshed
        view.Content.AddChild(Tall());
        Drag(ui, new(50, 50));
        Drag(ui, new(50, 20));

        Assert.True(view.ScrollOffset > 20f, $"scrolled {view.ScrollOffset}");
        Release(ui);
        Drag(ui, new(50, 90));
        Assert.True(view.ScrollOffset > 20f, "a finger that is up scrolls nothing");
    }

    [Theory]
    [InlineData(0f, -60f, 60f, 0.5f)] // up over the slider: the page scrolls, the value is as it was
    [InlineData(40f, 0f, 0f, 0.7f)] // along it: the slider's
    public void Slider_KeepsOnlyADragAlongIt(float x, float y, float scrolled, float value)
    {
        using var ui = new UIHarness(240, 100);
        var view = ui.Context.Root.AddChild(new ScrollView { Width = 226, Height = 100 });
        var slider = view.Content.AddChild(new Slider { Width = 216, Height = 90, Value = 0.5f });
        view.Content.AddChild(Tall());
        ui.Frame();
        Press(ui, new(108, 80));
        Drag(ui, new Vector2(108, 80) + (new Vector2(x, y) / 2f));
        Drag(ui, new Vector2(108, 80) + new Vector2(x, y));
        Release(ui);

        Assert.Equal(scrolled, view.ScrollOffset, 1);
        Assert.Equal(value, slider.Value, 2);
    }

    [Fact]
    public void TouchTarget_IsTheLeastSizeOfAControl_AndOfNothingElse()
    {
        using var ui = new UIHarness(400, 200);
        var row = ui.Context.Root.AddChild(new UIElement { Layout = LayoutMode.Row, Width = 400, AlignItems = Align.Center });
        var button = row.AddChild(new Button { Text = "x" });
        var icon = row.AddChild(new Button { Width = 30, Height = 30 });
        var label = row.AddChild(new Label { Text = "x" });
        ui.Frame();
        Assert.Equal(30f, icon.Bounds.Height);

        ui.Context.TouchTarget = 44f;
        ui.Frame();
        Assert.True(button.Bounds is { Width: >= 44f, Height: >= 44f });
        Assert.Equal((44f, 44f), (icon.Bounds.Width, icon.Bounds.Height));
        Assert.True(label.Bounds.Height < 44f);
    }

    [Theory]
    [InlineData(false, 60f)] // a fixed header, the list scrolls
    [InlineData(true, 0f)] // the header goes with the list
    public void StillViews_TurnAFixedHeaderIntoOneLongPage(bool one, float headerStays)
    {
        using var ui = new UIHarness(200, 300);
        var outer = ui.Context.Root.AddChild(new ScrollView { Width = 200, Height = 300, Still = !one });
        var page = outer.Content.AddChild(new UIElement { Layout = LayoutMode.Column, FlexGrow = 1f });
        page.AddChild(new UIElement { Height = 60 });
        var list = page.AddChild(new ScrollView { FlexGrow = 1f, Still = one });
        list.Content.AddChild(Tall());
        ui.Frame();
        var (scrolls, still) = one ? (outer, list) : (list, outer);

        Assert.Equal(0f, still.MaxOffset);
        Assert.Equal(1060f - 300f, scrolls.MaxOffset, 1);
        scrolls.ScrollOffset = 500f;
        ui.Frame();
        Assert.Equal(one ? 60f - 500f : headerStays, list.Bounds.Y, 1);
    }

    [Fact]
    public void Slide_KeepsWhereAPageWasScrolled()
    {
        using var ui = new UIHarness(200, 60);
        var index = Signal.Create(0);
        var view = new ScrollView { FlexGrow = 1f };
        view.Content.AddChild(Tall(300f)); // little to scroll: laid out at another height for the slide, it would lose its end
        var pages = ui.Context.Root.AddChild(new PagesRegion(() => index.Value, [() => view, () => new UIElement { FlexGrow = 1f }]).Slide(0.2f));
        (pages.Width, pages.Height) = (200, 60);
        ui.Frame();
        view.ScrollOffset = view.MaxOffset;
        ui.Frame();
        Assert.Equal(240f, view.ScrollOffset, 1);
        foreach (var page in new[] { 1, 0 })
        {
            index.Value = page;
            for (var frame = 0; frame < 30; frame++)
            {
                ui.Frame();
            }
        }

        Assert.False(pages.IsSliding);
        Assert.Equal(240f, view.ScrollOffset, 1);
    }

    [Theory]
    [InlineData(800f, false)]
    [InlineData(300f, true)]
    public void Dialog_TallerThanTheWindow_ScrollsItsBody_BetweenTitleAndButtons(float window, bool scrolls)
    {
        using var ui = new UIHarness(700, window);
        var ok = V.Button("OK");
        var dialog = Dialog.Open(ui.Context, "Player", new UIElement { Width = 300, Height = 400 }, true, ok);
        ui.Frame();
        ui.Frame(1f);
        ui.Frame(1f);
        var body = dialog.Children.OfType<ScrollView>().Single();

        Assert.Equal(scrolls, body.MaxOffset > 0f);
        Assert.InRange(dialog.Bounds.Y, 7.9f, window);
        Assert.InRange(ok.Bounds.Y + ok.Bounds.Height, 0f, window - 8f);
        Assert.Equal(scrolls, body.Bounds.Height < 399f);
    }

    [Fact]
    public void Dialog_KeepsAMargin_WhenItsBodyTakesAllItCanGet()
    {
        using var ui = new UIHarness(480, 900);
        var dialog = Dialog.Open(ui.Context, "Add tracks", V.Column(V.Text("body")).FillWidth(), true, V.Button("Done"));
        ui.Frame();
        ui.Frame(1f);

        Assert.Equal((8f, 464f), (dialog.Bounds.X, dialog.Bounds.Width));
    }

    [Fact]
    public void Dialog_ShowsAllOfATextThatWrapsInIt_WhenTheWindowHasTheHeight()
    {
        using var ui = new UIHarness(1040, 480);
        var text = string.Join(' ', Enumerable.Repeat("word", 16)); // one line in the window, more in the dialog
        var dialog = Dialog.Open(ui.Context, "Disconnected", V.Column(V.Text(text).Wrap(), V.Text("Trying again in 5 s")).Gap(6), true, V.Button("OK"));
        ui.Frame();
        ui.Frame(1f);
        ui.Frame(1f);

        Assert.Equal(0f, dialog.Children.OfType<ScrollView>().Single().MaxOffset, 1);
    }

    [Fact]
    public void Shorten_EndsInAnEllipsis_AndFits()
    {
        var style = new TextStyle(UIHarness.Font, 16f);
        var whole = TextLayout.Create("a room with a rather long name", style);
        var cut = TextBlock.Shorten(whole, 100f);

        Assert.StartsWith("a room", cut, StringComparison.Ordinal);
        Assert.True(cut.EndsWith('…') || cut.EndsWith("...", StringComparison.Ordinal), cut);
        Assert.InRange(TextLayout.Measure(cut, style).X, 40f, 100f);
    }

    [Theory]
    [InlineData(UIFit.Whole, 640f, 360f, 0.5f)]
    [InlineData(UIFit.Whole, 412f, 915f, 0.5722f)] // held upright: long side to long side
    [InlineData(UIFit.Width, 915f, 412f, 0.7148f)] // the height does not fit
    [InlineData(UIFit.Height, 915f, 412f, 0.5722f)]
    [InlineData(UIFit.Width, 412f, 915f, 0.5722f)]
    public void ADesign_FitsAsItWasTold(UIFit fit, float width, float height, float scale)
    {
        using var ui = new UIHarness(width, height);
        ui.Context.FitDesign(new Vector2(1280f, 720f), fit);
        ui.Frame();
        Assert.Equal(scale, ui.Context.Scale, 0.001f);
    }

    [Fact]
    public void PixelArt_GrowsByWholeSteps_OfTheScreensPixels()
    {
        float On(float width, float height, float density)
        {
            using var context = new UIContext(UIHarness.Font);
            context.FitDesign(new Vector2(320f, 180f), UIFit.WholePixels);
            context.Update(new InputState().ForUI, new Vector2(width, height), density, 0f);
            return context.Scale;
        }

        Assert.Equal((4f, 2f, 1f), (On(1280f, 720f, 1f), On(915f, 412f, 1f), On(300f, 170f, 1f)));
        Assert.Equal(2.5f, On(915f, 480f, 2f)); // five of the screen's
    }

    [Theory]
    [InlineData(640f, 360f)]
    [InlineData(1280f, 720f)]
    public void AFinger_IsAsLargeOnEveryScreen(float width, float height)
    {
        using var ui = new UIHarness(width, height);
        var root = ui.Context.Root.AddChild(new Panel { Width = UIUnit.Percent(100), Height = UIUnit.Percent(100), Layout = LayoutMode.Absolute });
        var (button, panel) = (root.AddChild(new Button { Width = 10, Height = 10 }), root.AddChild(new Panel { Width = 10, Height = 10 }));
        ui.Context.FitDesign(new Vector2(1280f, 720f));
        ui.Frame();
        Assert.Equal(10f, button.Bounds.Height);
        ui.Context.FingerSize = 44f;
        ui.Frame();
        Assert.Equal((44f, 44f), (button.Bounds.Width * ui.Context.Scale, button.Bounds.Height * ui.Context.Scale));
        Assert.Equal(10f, panel.Bounds.Height);
    }

    [Fact]
    public void ATextThatDoesNotFit_IsKnown()
    {
        using var ui = new UIHarness(400, 300);
        var root = ui.Context.Root.AddChild(new Panel { Width = 400, Height = 300, Layout = LayoutMode.Absolute });
        const string Long = "Something that is much longer than that";
        UIElement[] cut = [new Label { Text = Long, Width = 60 }, new Button { Text = Long, Width = 60, Height = 40 }, new Label { Text = Long, Wrap = true, Width = 60, Height = 20 }];
        UIElement[] whole = [new Label { Text = Long }, new Button { Text = "OK", Width = 60, Height = 40 }, new Label { Text = Long, Wrap = true, Width = 100 }, new Panel { Width = 1 }];
        foreach (var element in cut.Concat(whole))
        {
            root.AddChild(element);
        }

        ui.Frame();
        Assert.All(cut, e => Assert.True(e.IsTextCut));
        Assert.All(whole, e => Assert.False(e.IsTextCut));
    }
}

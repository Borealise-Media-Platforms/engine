// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

public sealed class LongTextTests
{
    private const string Long = "A rather long text that never fits into a narrow place";

    private static Font Font => UIHarness.Font;

    private static FittedText.Result Fit(string text, float width, TextWishes wishes, RichText? rich = null)
    {
        using var ui = new UIHarness();
        var label = ui.Context.Root.AddChild(new Label { FontSize = 20f });
        return new FittedText().Get(label, text, rich, label.ResolveStyle(), width, wishes);
    }

    private static TextWishes Wishes(bool wrap = false, int lines = 0, float shrink = 0f, bool shortWords = false) => new(wrap, lines, shrink, true, shortWords, TextAlign.Left, false, 1f, 0f);

    [Fact]
    public void ItEndsInAnEllipsis_AfterTheLastLineItMayHave()
    {
        var one = Fit(Long, 120f, Wishes());
        Assert.True(one.Cut && one.Size.X <= 120.5f && one.Layout.Text.EndsWith('…'));
        var two = Fit(Long, 120f, Wishes(wrap: true, lines: 2));
        Assert.True(two.Cut && two.Layout.Text.EndsWith('…'));
        Assert.Equal(2, two.Layout.Lines.Count);
        Assert.True(two.Layout.Text.Length > one.Layout.Text.Length);
        Assert.False(Fit(Long, 120f, Wishes(wrap: true)).Cut);
        Assert.False(Fit("Hi", 120f, Wishes(wrap: true, lines: 1)).Cut);
    }

    [Fact]
    public void ItShrinks_ButNotUnderTheSmallest()
    {
        var natural = Fit("Play again", float.PositiveInfinity, Wishes(shrink: 8f));
        Assert.Equal(20f, natural.FontSize);
        var smaller = Fit("Play again", natural.Size.X * 0.7f, Wishes(shrink: 8f));
        Assert.InRange(smaller.FontSize, 12.5f, 14.2f);
        Assert.False(smaller.Cut);
        var least = Fit(Long, 60f, Wishes(shrink: 12f));
        Assert.Equal((12f, true), (least.FontSize, least.Cut));
    }

    [Fact]
    public void ShortWords_GoWithTheNext()
    {
        Assert.Equal("Idę z\u00A0psem i\u00A0kotem do a", FittedText.Joined("Idę z psem i kotem do a"));
        for (var width = 120f; width < 300f; width += 20f)
        {
            var text = Fit("Idę z psem i z kotem w deszczu", width, Wishes(wrap: true, shortWords: true)).Layout;
            Assert.DoesNotContain(text.Lines.SkipLast(1), l => text.Text[l.Start..l.End].TrimEnd().Split(' ')[^1].Length == 1);
        }
    }

    [Fact]
    public void AButtonThatWraps_GetsHigher_AndAnOldOneDoesNot()
    {
        using var ui = new UIHarness();
        var old = ui.Context.Root.AddChild(new Button { Text = Long, Width = 160 });
        var wraps = ui.Context.Root.AddChild(new Button { Text = Long, Width = 160, Wrap = true, MinHeight = 20f });
        ui.Frame();
        Assert.True(wraps.Bounds.Height > old.Bounds.Height * 1.8f);
        Assert.True(old.IsTextCut);
        Assert.False(wraps.IsTextCut);
    }

    [Fact]
    public void ACutText_ShowsAllOfIt_UnderThePointer_AndSlides()
    {
        using var ui = new UIHarness();
        var label = ui.Context.Root.AddChild(new Label { Text = Long, Width = 100, ShowsWhole = true });
        ui.Frame();
        Assert.Equal(Long, label.HoverText);
        label.Tooltip = "Its own";
        Assert.Equal("Its own", label.HoverText);
        (label.Tooltip, label.Text) = (null, "Hi");
        ui.Frame();
        Assert.Null(label.HoverText);
    }

    [Fact]
    public void TextsBesideEachOther_AreAsLargeAsTheSmallest()
    {
        using var ui = new UIHarness();
        var row = ui.Context.Root.AddChild(new Panel { Layout = LayoutMode.Column, EvenText = true, Width = 120 });
        var (small, large) = (row.AddChild(new Label { Text = "Options and more", FontSize = 24f, ShrinkTo = 8f }), row.AddChild(new Label { Text = "Go", FontSize = 24f, ShrinkTo = 8f }));
        ui.Frame();
        var size = small.Drawn(small.ResolveStyle()).FontSize;
        Assert.True(size < 24f);
        Assert.Equal(size, large.Drawn(large.ResolveStyle()).FontSize);
    }

    [Fact]
    public void Marks_AreRead_AndWhatIsNoneIsShown()
    {
        var text = RichText.Parse("[b]Take[/b] the [color=#ff0000]red[/color] [icon=key], [action=Jump]", a => a == "Jump" ? "Space" : "");
        Assert.Equal("Take the red \uFFFC, Space", text.Plain);
        Assert.Equal("Take the red , Space", text.Copied);
        Assert.True(text.LookAt(0).Bold && !text.LookAt(4).Bold);
        Assert.Equal(new Color(1f, 0f, 0f, 1f), text.LookAt(9).Color);
        Assert.Equal((13, "key", 1f), Assert.Single(text.Icons));
        foreach (var plain in new[] { "[b]open", "[/b]", "[size=99]x[/size]", "[color=red]x[/color]", "[ ]", "a [", "[quest]" })
        {
            Assert.Equal(plain, RichText.Parse(plain).Plain);
        }

        const string Name = "[b]x[/b] [[";
        Assert.Equal(Name, RichText.Parse(RichText.Escape(Name)).Plain);
        Assert.Equal(RichText.Marks("[b]a[/b] [icon=coin]"), RichText.Marks("[icon=coin] [b]c[/b]"));
        Assert.True(RichText.Parse("[wave]a[/wave]").Moves);
    }

    [Fact]
    public void ALargeWord_MakesItsLineHigher_AndACutKeepsTheLooks()
    {
        var rich = RichText.Parse("one [size=2]two[/size]");
        Assert.True(Fit("", 500f, Wishes(), rich).Size.Y > Fit("one two", 500f, Wishes()).Size.Y * 1.5f);
        var cut = Fit("", 90f, Wishes(), RichText.Parse("[b]" + Long + "[/b]"));
        Assert.True(cut.Cut && cut.Rich!.LookAt(0).Bold && !cut.Rich.LookAt(cut.Rich.Plain.Length - 1).Bold);
    }
}

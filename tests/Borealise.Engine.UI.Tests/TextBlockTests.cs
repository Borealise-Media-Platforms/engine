// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

/// <summary>Text is laid out again when it, its style or its width changed, not because a layout pass ran.</summary>
[Collection(UICounters.Name)]
public sealed class TextBlockTests
{
    [Fact]
    public void TheLastTwoWidths_AreKept_AndTheLastOneAskedForIsTheCurrentOne()
    {
        using var ui = new UIHarness();
        var label = ui.Context.Root.AddChild(new Label { Text = "one two three four five six" });
        var style = label.ResolveStyle();
        var block = new TextBlock();
        var wide = block.Get(label, label.Text, style, 400f, wrap: true);
        var wideSize = block.Size;
        var narrow = block.Get(label, label.Text, style, 60f, wrap: true);
        Assert.True(block.Size.Y > wideSize.Y);

        Assert.Same(wide, block.Get(label, label.Text, style, 400f, wrap: true));
        Assert.Same(wide, block.Layout);
        Assert.Equal(wideSize, block.Size);
        Assert.Same(narrow, block.Get(label, label.Text, style, 60f, wrap: true));

        Assert.NotSame(narrow, block.Get(label, "other", style, 60f, wrap: true));
        Assert.NotSame(narrow, block.Get(label, label.Text, style, 60f, wrap: true)); // the text before is not kept
    }

    [Fact]
    public void WrappedTextInARow_IsNotLaidOutAgain_WhenSomethingElseChanges()
    {
        using var ui = new UIHarness(width: 300);
        var row = ui.Context.Root.AddChild(new Panel { Layout = LayoutMode.Row, Width = 200 });
        row.AddChild(new Label { Text = "Name" });
        var line = row.AddChild(new Label { Text = "said something long enough to wrap over a few lines", Wrap = true, FlexGrow = 1 });
        ui.Frame();
        var (bounds, builds) = (line.Bounds, TextBlock.Builds);

        ui.Context.Root.InvalidateLayout();
        ui.Frame();

        Assert.Equal(builds, TextBlock.Builds);
        Assert.Equal(bounds, line.Bounds);
        Assert.True(line.Bounds.Height > 30f);
    }
}

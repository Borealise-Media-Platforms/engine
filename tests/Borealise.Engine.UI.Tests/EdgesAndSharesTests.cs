// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Borealise.Engine.UI.Tests;

/// <summary>Elements that hold the edges of their parent, and rows and columns that share out their space.</summary>
public sealed class EdgesAndSharesTests
{
    private static Rect Place(UIElement element, float width, float height = 600f)
    {
        using var ui = new UIHarness(width, height);
        ui.Context.Root.AddChild(element);
        ui.Frame();
        var bounds = element.Bounds;
        element.RemoveFromParent();
        return bounds;
    }

    [Theory]
    [InlineData(1280f, 1248f)]
    [InlineData(412f, 380f)]
    [InlineData(20f, 0f)] // never less than nothing
    public void BothEdgesHeld_ItIsAsWideAsTheyLeave(float screen, float width)
    {
        var bar = new Panel { Left = 16, Right = 16, Bottom = 16, Width = 100, Height = 48, Anchor = new Vector2(0.5f, 0f), Pivot = new Vector2(0.5f, 0f) };
        Assert.Equal(new Rect(16f, 536f, width, 48f), Place(bar, screen));
    }

    [Fact]
    public void HeldEdges_ShareAndMarginAndLimit()
    {
        Assert.Equal(new Rect(100f, 0f, 650f, 10f), Place(new Panel { Left = UIUnit.Percent(10), Right = UIUnit.Percent(25), Height = 10 }, 1000f));
        Assert.Equal(new Rect(15f, 0f, 960f, 10f), Place(new Panel { Left = 10, Right = 10, Margin = new Thickness(5, 0, 15, 0), Height = 10 }, 1000f));
        var window = new Panel { Left = 16, Right = 16, MaxWidth = 720, Height = 10, Pivot = new Vector2(0.5f, 0f) };
        Assert.Equal(new Rect(140f, 0f, 720f, 10f), Place(window, 1000f)); // in the middle of a monitor
        Assert.Equal(new Rect(16f, 0f, 380f, 10f), Place(window, 412f)); // all of a phone
        Assert.Equal(new Rect(884f, 0f, 100f, 10f), Place(new Panel { Right = 16, Width = 100, Height = 10, Anchor = new Vector2(0.5f, 0f) }, 1000f)); // the right one alone
        Assert.Equal(new Rect(0f, 20f, 10f, 550f), Place(new Panel { Top = 20, Bottom = 30, Width = 10 }, 1000f));
    }

    [Fact]
    public void AParentAsLargeAsItsContent_IsNotMadeLargerByWhatHoldsItsEdges()
    {
        var back = new Panel { Left = 0, Right = 0, Top = 0, Bottom = 0 };
        var parent = new UIElement();
        parent.AddChild(back);
        parent.AddChild(new Panel { Width = 200, Height = 50 });
        Assert.Equal(new Rect(0f, 0f, 200f, 50f), Place(parent, 1000f));
        Assert.Equal(parent.Bounds, back.Bounds);
    }

    [Fact]
    public void EqualParts_AreEqualWhateverIsInThem()
    {
        var row = new UIElement { Layout = LayoutMode.Row, Gap = 10f, Width = 620 };
        foreach (var text in new[] { "OK", "Cancel", "Restore the default settings" })
        {
            row.AddChild(new Button { Text = text, FlexGrow = 1f, FlexFrom = FlexFrom.Zero });
        }

        Place(row, 1000f);
        Assert.All(row.Children, c => Assert.Equal(200f, c.Bounds.Width, 0.01f));

        row.Width = UIUnit.Auto; // as wide as it needs to be: three times the longest
        Place(row, 2000f);
        var longest = Place(new Button { Text = "Restore the default settings" }, 2000f).Width;
        Assert.All(row.Children, c => Assert.Equal(longest, c.Bounds.Width, 0.01f));

        row.Width = 20;
        Place(row, 1000f);
        Assert.All(row.Children, c => Assert.Equal(0f, c.Bounds.Width, 0.01f));
    }

    [Fact]
    public void WrappedTextInEqualParts_MakesTheRowAsTallAsItIs()
    {
        var row = new UIElement { Layout = LayoutMode.Row, Width = 300 };
        const string Long = "A text that has to go on in the next line, and in one more, and in another after that one";
        var text = row.AddChild(new Label { Text = Long, Wrap = true, FlexGrow = 1f, FlexFrom = FlexFrom.Zero });
        row.AddChild(new Panel { FlexGrow = 1f, FlexFrom = FlexFrom.Zero });
        Place(row, 1000f);
        Assert.Equal(Place(new Label { Text = Long, Wrap = true, Width = 150 }, 1000f).Height, row.Bounds.Height, 0.01f);
        Assert.Equal(150f, text.Bounds.Width, 0.01f);
    }

    /// <summary>Children as wants/grow/shrink/least/most, "=" before one from zero.</summary>
    [Theory]
    [InlineData(300, "50/1/0/0/0 50/1/0/0/0 50/0/0/0/0", "125 125 50")]
    [InlineData(300, "50/1/0/0/80 50/1/0/0/0 50/0/0/0/0", "80 170 50")] // what one cannot take the others get
    [InlineData(300, "50/1/0/0/60 50/1/0/0/70 50/1/0/0/0", "60 70 170")]
    [InlineData(300, "50/1/0/0/60 50/1/0/0/70", "60 70")]
    [InlineData(300, "=50/1/0/0/0 =150/1/0/0/0", "150 150")]
    [InlineData(300, "=50/1/0/0/0 =150/2/0/0/0", "100 200")]
    [InlineData(300, "=50/1/0/200/0 =50/1/0/0/0", "200 100")]
    [InlineData(300, "=50/1/0/0/0 =50/1/0/0/40 =50/1/0/0/0", "130 40 130")]
    [InlineData(200, "150/0/0/0/0 150/0/0/0/0", "150 150")] // nothing gives way
    [InlineData(200, "150/0/1/0/0 150/0/0/0/0", "50 150")]
    [InlineData(200, "150/0/1/0/0 150/0/1/0/0", "100 100")]
    [InlineData(200, "300/0/1/0/0 100/0/1/0/0", "150 50")] // by their size, or the small one would be gone first
    [InlineData(200, "150/0/1/120/0 150/0/1/0/0", "120 80")] // the others give what one cannot
    [InlineData(200, "150/0/1/120/0 150/0/1/120/0", "120 120")]
    [InlineData(200, "150/1/0/120/0 150/1/0/0/0", "120 80")]
    [InlineData(100, "80/0/1/0/0 =10/1/0/44/0", "56 44")]
    [InlineData(200, "100/0/1/0/0 50/0/1/0/0", "100 50")]
    public void SpaceIsSharedOut_InRowsAndColumns(float length, string children, string expected)
    {
        foreach (var row in new[] { true, false })
        {
            var parent = new UIElement { Layout = row ? LayoutMode.Row : LayoutMode.Column };
            (parent.Width, parent.Height) = row ? ((UIUnit)length, (UIUnit)100f) : ((UIUnit)100f, (UIUnit)length);
            foreach (var item in children.Split(' '))
            {
                var n = item.TrimStart('=').Split('/').Select(float.Parse).ToArray();
                var child = new UIElement { FlexGrow = n[1], FlexShrink = n[2], FlexFrom = item[0] == '=' ? FlexFrom.Zero : FlexFrom.Content };
                var most = n[4] > 0f ? n[4] : float.PositiveInfinity;
                if (row)
                {
                    (child.Width, child.MinWidth, child.MaxWidth) = (n[0], n[3], most);
                }
                else
                {
                    (child.Height, child.MinHeight, child.MaxHeight) = (n[0], n[3], most);
                }

                parent.AddChild(child);
            }

            Place(parent, 1000f);
            Assert.Equal(expected, string.Join(' ', parent.Children.Select(c => MathF.Round(row ? c.Bounds.Width : c.Bounds.Height))));
        }
    }

    [Theory]
    [InlineData(Justify.SpaceAround, "50 250")]
    [InlineData(Justify.SpaceEvenly, "67 233")]
    [InlineData(Justify.SpaceBetween, "0 300")]
    public void FreeSpaceGoesAroundTheChildren(Justify justify, string expected)
    {
        var row = new UIElement { Layout = LayoutMode.Row, Justify = justify, Width = 400, Height = 10 };
        row.AddChild(new Panel { Width = 100 });
        row.AddChild(new Panel { Width = 100 });
        Place(row, 1000f);
        Assert.Equal(expected, string.Join(' ', row.Children.Select(c => MathF.Round(c.Bounds.X))));
    }

    [Fact]
    public void ANewProperty_IsSavedAndRaisesTheVersion()
    {
        static int Version(string json) => (int)JObject.Parse(json)["schemaVersion"]!;
        Assert.Equal(1, Version(UILayoutSerializer.Save(new Panel { Left = 16, FlexGrow = 1f })));
        foreach (var element in new[] { new Panel { Right = 16 }, new Panel { Bottom = UIUnit.Percent(5) }, new Panel { FlexShrink = 1f }, new Panel { FlexFrom = FlexFrom.Zero }, new Panel { Justify = Justify.SpaceEvenly } })
        {
            var json = UILayoutSerializer.Save(element);
            Assert.Equal(2, Version(json));
            Assert.Equal(json, UILayoutSerializer.Save(UILayoutSerializer.Load(json, "test")));
        }

        Assert.Contains("\"right\": \"16px\"", UILayoutSerializer.Save(new Panel { Right = 16 }), StringComparison.Ordinal);
    }
}

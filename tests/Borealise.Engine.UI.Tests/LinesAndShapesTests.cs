// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.UI.Tests;

public sealed class LinesAndShapesTests
{
    private static T Place<T>(T element, float width, float height = 600f) where T : UIElement
    {
        LayoutEngine.Layout(element.Parent ?? element, new Rect(0f, 0f, width, height));
        return element;
    }

    private static Panel Of(LayoutMode layout, int count, Func<int, Panel> child)
    {
        var panel = new Panel { Layout = layout, Width = UIUnit.Percent(100f), AlignItems = Align.Start };
        for (var i = 0; i < count; i++)
        {
            panel.AddChild(child(i));
        }

        new Panel().AddChild(panel); // the root itself is as large as the screen
        return panel;
    }

    [Theory]
    [InlineData(1280f, 8, 1)]
    [InlineData(640f, 5, 2)] // five and their gaps are 540, six 650
    [InlineData(412f, 3, 3)]
    [InlineData(90f, 1, 8)]
    public void ARowThatWraps_GoesOnInTheNextLine(float width, int inFirst, int lines)
    {
        var row = Of(LayoutMode.Row, 8, _ => new Panel { Width = 100, Height = 40 });
        (row.Gap, row.LineGap, row.WrapsLines) = (10f, 4f, true);
        Place(row, width);
        Assert.Equal(inFirst, row.Children.Count(c => c.Bounds.Y == row.Children[0].Bounds.Y));
        Assert.Equal(lines, row.Children.Select(c => c.Bounds.Y).Distinct().Count());
        Assert.Equal((lines * 40f) + ((lines - 1) * 4f), row.Bounds.Height, 2);
        Assert.Equal(110f, inFirst > 1 ? row.Children[1].Bounds.X : 110f);
    }

    [Fact]
    public void LinesAreAsHighAsTheirHighest_OrAllAlike()
    {
        var row = Of(LayoutMode.Row, 4, i => new Panel { Width = 100, Height = i == 0 ? 80 : 40 });
        row.WrapsLines = true;
        Place(row, 200f);
        Assert.Equal((120f, 80f), (row.Bounds.Height, row.Children[2].Bounds.Y));
        row.EvenRows = true;
        Place(row, 200f);
        Assert.Equal(160f, row.Bounds.Height);

        var column = Of(LayoutMode.Column, 4, _ => new Panel { Width = 50, Height = 100 });
        (column.WrapsLines, column.Height) = (true, 200);
        Place(column, 400f);
        Assert.Equal([0f, 0f, 50f, 50f], column.Children.Select(c => c.Bounds.X));
    }

    [Theory]
    [InlineData(1280f, 11)]
    [InlineData(640f, 5)]
    [InlineData(412f, 3)]
    [InlineData(90f, 1)]
    public void AGridWithACell_HasAsManyColumnsAsFit(float width, int columns)
    {
        var grid = Of(LayoutMode.Grid, 24, _ => new Panel { Height = 20 });
        (grid.GridCell, grid.Gap) = (100f, 10f);
        Place(grid, width);
        Assert.Equal(columns, grid.Children.Count(c => c.Bounds.Y == 0f));
        Assert.Equal(width, grid.Children[columns - 1].Bounds.X + grid.Children[columns - 1].Bounds.Width, 1); // they share all of it
        Place(Of(LayoutMode.Grid, 0, _ => new Panel()), width);
    }

    [Fact]
    public void OnlyEvenRows_LineUpWhatIsInACell()
    {
        var grid = Of(LayoutMode.Grid, 4, i => new Panel { Width = 20, Height = i == 0 ? 80 : 40 });
        (grid.GridColumns, grid.AlignItems) = (2, Align.Center);
        Place(grid, 200f);
        Assert.Equal((0f, 120f), (grid.Children[1].Bounds.Y, grid.Bounds.Height));
        grid.EvenRows = true;
        Place(grid, 200f);
        Assert.Equal((20f, 160f), (grid.Children[1].Bounds.Y, grid.Bounds.Height));
    }

    [Fact]
    public void AShape_FollowsTheGivenSide()
    {
        var root = new Panel { Width = UIUnit.Percent(100f), Height = UIUnit.Percent(100f) };
        var wide = root.AddChild(new Panel { Width = 300, Aspect = 2f });
        var high = root.AddChild(new Panel { Height = 100, Aspect = 2f });
        var both = root.AddChild(new Panel { Width = 300, Height = 100, Aspect = 1f });
        var least = root.AddChild(new Panel { Width = 300, Aspect = 2f, MinHeight = 200f });
        var none = root.AddChild(new Panel { Width = 300 });
        Place(root, 800f);
        Assert.Equal((150f, 200f, 100f, 200f, 0f), (wide.Bounds.Height, high.Bounds.Width, both.Bounds.Height, least.Bounds.Height, none.Bounds.Height));
    }

    [Fact]
    public void APicture_HasItsOwnShape_AndTheSavedOneUntilItIsThere()
    {
        var root = new Panel { Width = UIUnit.Percent(100f), Height = UIUnit.Percent(100f) };
        var image = root.AddChild(new Image { Width = 300, AspectOfPicture = true });
        Place(root, 800f);
        Assert.Equal(300f, image.Bounds.Height);
        image.Aspect = 2f;
        Place(root, 800f);
        Assert.Equal(150f, image.Bounds.Height);
    }

    [Fact]
    public void NewProperties_RaiseTheVersion_AndComeBack()
    {
        UIElement[] all =
        [
            new Panel { WrapsLines = true, LineGap = 4f }, new Panel { GridCell = 120f }, new Panel { EvenRows = true }, new Panel { Aspect = 1.5f }, new Panel { EvenText = true }, new Image { AspectOfPicture = true },
            new Label { Markup = true }, new Label { MaxLines = 2 }, new Button { Wrap = true }, new Checkbox { ShrinkTo = 9f }, new ScrollView { SnapsToItems = true }, new ScrollView { ShowsMore = true },
            new DataList { Items = "items", RowHeight = 40f },
        ];
        foreach (var element in all)
        {
            var json = UILayoutSerializer.Save(element);
            Assert.Equal(3, (int)JObject.Parse(json)["schemaVersion"]!);
            Assert.Equal(json, UILayoutSerializer.Save(UILayoutSerializer.Load(json, "test")));
        }

        Assert.Equal(1, (int)JObject.Parse(UILayoutSerializer.Save(new Label { Wrap = true }))["schemaVersion"]!);
        Assert.Equal(1, (int)JObject.Parse(UILayoutSerializer.Save(new Button { Text = "Play" }))["schemaVersion"]!);
    }
}

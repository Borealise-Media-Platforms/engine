// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Tests;

public sealed class UILineUpTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-uistack-").FullName;
    private readonly Font _font = Font.LoadDefault();

    public void Dispose()
    {
        _font.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void WhereThingsLie_SaysHowTheyWereMeant()
    {
        var column = UILineUp.Of([new Rect(100f, 300f, 80f, 40f), new Rect(100f, 200f, 120f, 40f), new Rect(100f, 251f, 60f, 40f)]);
        Assert.Equal((LayoutMode.Column, 11f, Align.Start, false), (column.Mode, column.Gap, column.Align, column.Overlap));
        Assert.Equal([1, 2, 0], column.Order);

        var row = UILineUp.Of([new Rect(200f, 90f, 80f, 60f), new Rect(100f, 100f, 80f, 40f)]);
        Assert.Equal((LayoutMode.Row, 20f, Align.Center), (row.Mode, row.Gap, row.Align));
        Assert.Equal([1, 0], row.Order);

        var grid = UILineUp.Of([new Rect(0f, 0f, 50f, 50f), new Rect(60f, 2f, 50f, 50f), new Rect(120f, 0f, 50f, 50f), new Rect(60f, 60f, 50f, 50f), new Rect(0f, 60f, 50f, 50f)]);
        Assert.Equal((LayoutMode.Grid, 3, 10f), (grid.Mode, grid.Columns, grid.Gap));
        Assert.Equal([0, 1, 2, 4, 3], grid.Order);

        var over = UILineUp.Of([new Rect(0f, 0f, 50f, 50f), new Rect(0f, 30f, 50f, 50f)]);
        Assert.Equal((LayoutMode.Column, 0f, true), (over.Mode, over.Gap, over.Overlap));
        Assert.Equal((LayoutMode.Column, 0f), (UILineUp.Of([new Rect(5f, 5f, 9f, 9f)]).Mode, UILineUp.Of([new Rect(5f, 5f, 9f, 9f)]).Gap));
    }

    [Theory]
    [InlineData(null, LayoutMode.Column)]
    [InlineData(LayoutMode.Absolute, LayoutMode.Absolute)]
    public void LooseButtons_AreGrouped_AndTakenApart_WithoutAJump(LayoutMode? wanted, LayoutMode made)
    {
        var document = Create();
        var root = document.Root;
        UIElement[] buttons = [Free(document, 900f, 100f, 200f, 40f), Free(document, 900f, 150f, 160f, 40f), Free(document, 900f, 200f, 200f, 40f)];
        root.AddChild(new Panel { Name = "Last" });
        Arrange(document);
        var places = buttons.Select(b => b.Bounds).ToList();
        document.Select(buttons);
        Assert.Equal(made, document.Group(wanted)!.Mode);
        Arrange(document);
        var panel = document.Selected!;
        Assert.Equal((made == LayoutMode.Column ? "Column" : "Group", 2), (panel.Name, root.Children.Count));
        Assert.Equal(places, buttons.Select(b => b.Bounds));
        Assert.Equal(buttons, panel.Children);
        document.Commit();
        Assert.Equal(1, document.Steps);

        Assert.True(document.Ungroup());
        Arrange(document);
        Assert.Equal(places, buttons.Select(b => b.Bounds));
        Assert.Equal([.. buttons, root.Children[3]], root.Children);
        Assert.Equal(buttons, document.Selection);
    }

    [Fact]
    public void ABarThatHeldTheEdges_StillDoes_InItsColumn_AndAfterIt()
    {
        var document = Create();
        var bar = Free(document, 100f, 20f, 100f, 40f);
        (bar.Left, bar.Right, bar.Width) = (20f, 30f, UIUnit.Auto);
        var below = Free(document, 20f, 80f, 200f, 40f);
        Arrange(document);
        document.Select([bar, below]);
        document.Group();
        Arrange(document, 800f);
        Assert.Equal(new Rect(20f, 20f, 750f, 40f), bar.Bounds);
        Assert.Equal(new Rect(20f, 80f, 200f, 40f), below.Bounds);

        document.Ungroup();
        Arrange(document, 1000f);
        Assert.Equal(new Rect(20f, 20f, 950f, 40f), bar.Bounds);
        Assert.Equal(200f, below.Bounds.Width);
    }

    [Fact]
    public void PartsOfDifferentPanels_GoToTheNearestThatHoldsThemAll()
    {
        var document = Create();
        var window = document.Root.AddChild(new Panel { Left = 100f, Top = 100f, Width = 600f, Height = 400f });
        var (left, right) = (window.AddChild(new Panel { Width = 200f, Height = 400f }), window.AddChild(new Panel { Left = 300f, Width = 200f, Height = 400f }));
        var (a, b) = (left.AddChild(new Panel { Top = 50f, Width = 50f, Height = 50f }), right.AddChild(new Panel { Top = 50f, Width = 50f, Height = 50f }));
        Arrange(document);
        document.Select([a, b]);
        Assert.Equal((LayoutMode.Row, 250f), (document.Group()!.Mode, document.Selected!.Gap));
        Assert.Same(window, document.Selected.Parent);
        Arrange(document);
        Assert.Equal((new Rect(100f, 150f, 50f, 50f), new Rect(400f, 150f, 50f, 50f)), (a.Bounds, b.Bounds));

        document.Selected = document.Root;
        Assert.Null(document.Group());
        Assert.False(document.Ungroup());
    }

    [Fact]
    public void SeveralAreDropped_IntoAColumn_InIt_AndOutOfIt()
    {
        var document = Create();
        var column = document.Root.AddChild(new Panel { Left = 100f, Top = 100f, Layout = LayoutMode.Column, Gap = 10f });
        UIElement[] there = [.. Enumerable.Range(0, 3).Select(i => column.AddChild(new Panel { Name = $"P{i}", Width = 100f, Height = 40f }))];
        var (one, two) = (Free(document, 500f, 100f, 80f, 30f), Free(document, 500f, 200f, 80f, 30f));
        (two.Left, two.Right, two.Width) = (500f, 700f, UIUnit.Auto); // between edges
        Arrange(document);

        // The rim is still the screen's; between the first and the second is a line.
        UIElement[] moving = [two, one];
        Assert.Same(document.Root, document.HolderAt(new Vector2(103f, 145f), moving, 8f));
        Assert.Same(column, document.HolderAt(new Vector2(103f, 145f), moving, 8f, own: column));
        Assert.Same(column, document.HolderAt(new Vector2(150f, 145f), moving, 8f));
        Assert.Equal(1, UIPlacement.IndexAt(column, moving, new Vector2(150f, 145f)));
        Assert.Equal((new Vector2(100f, 145f), new Vector2(200f, 145f)), UIPlacement.DropLine(column, moving, 1));
        Assert.Equal((new Vector2(100f, 95f), new Vector2(200f, 95f)), UIPlacement.DropLine(column, moving, 0));
        Assert.Equal((new Vector2(100f, 245f), new Vector2(200f, 245f)), UIPlacement.DropLine(column, moving, 3));

        Assert.True(document.MoveInto(moving, column, 1));
        Assert.Equal([there[0], one, two, there[1], there[2]], column.Children); // in their order
        Assert.Equal([two, one], document.Selection);
        Arrange(document);
        Assert.Equal(new Rect(100f, 150f, 80f, 30f), one.Bounds);
        Assert.Equal(new Rect(100f, 190f, 80f, 30f), two.Bounds);

        Assert.True(document.MoveInto([there[0], one], column, 3));
        Assert.Equal([two, there[1], there[2], there[0], one], column.Children);
        Assert.False(document.MoveInto([there[0], one], column, 3)); // where they are
        Arrange(document);
        var seen = one.Bounds;
        Assert.True(document.MoveInto([one], document.Root, 1));
        Arrange(document);
        Assert.Equal(seen, one.Bounds);
        var to = new Rect(900f, 500f, 80f, 30f);
        Assert.True(document.MoveInto([two], document.Root, 0, _ => to)); // let go there
        Arrange(document);
        Assert.Equal(to, two.Bounds);
        Assert.False(document.MoveInto([column], column, 0));
    }

    [Fact]
    public void AStretchedChild_StaysAsWide_AndATextGoesOnFittingItsContent()
    {
        var document = Create();
        var column = document.Root.AddChild(new Panel { Width = 300f, Height = 300f, Layout = LayoutMode.Column, AlignItems = Align.Stretch });
        var (bar, text) = (column.AddChild(new Panel { Height = 20f }), column.AddChild(new Label { Text = "Coins", Font = _font, AlignSelf = Align.Start }));
        Arrange(document);
        document.Select([column]);
        document.Ungroup();
        Assert.Equal((UIUnit.Pixels(300f), UIUnit.Auto), (bar.Width, text.Width));
        Assert.Null(text.AlignSelf);
    }

    [Fact]
    public void AThingOfThePalette_LandsBetweenTheOthers()
    {
        var document = Create();
        var row = document.Root.AddChild(new Panel { Layout = LayoutMode.Row, Gap = 10f });
        var (a, b) = (row.AddChild(new Panel { Width = 100f, Height = 60f }), row.AddChild(new Panel { Width = 100f, Height = 60f }));
        Arrange(document);
        var added = document.AddAt("Checkbox", new Vector2(105f, 30f));
        Assert.Equal([a, added, b], row.Children);
    }

    private UILayoutDocument Create()
    {
        var path = Path.Combine(_root, "Menu.brlsui");
        UILayoutDocument.CreateNew(path);
        return new UILayoutDocument(path, _ => null);
    }

    private static Panel Free(UILayoutDocument document, float x, float y, float width, float height) =>
        document.Root.AddChild(new Panel { Left = x, Top = y, Width = width, Height = height });

    private static void Arrange(UILayoutDocument document, float width = 1280f, float height = 720f) => LayoutEngine.Layout(document.Root, new Rect(0f, 0f, width, height));
}

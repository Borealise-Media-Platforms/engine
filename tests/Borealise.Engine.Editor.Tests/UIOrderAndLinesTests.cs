// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Tests;

public sealed class UIOrderAndLinesTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-order-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static Panel Parent(LayoutMode layout, int count, float size = 100f)
    {
        var parent = new Panel { Layout = layout, Width = 320f, Height = 300f, Gap = 10f };
        for (var i = 0; i < count; i++)
        {
            parent.AddChild(new Panel { Name = $"P{i}", Width = size, Height = 40f });
        }

        return parent;
    }

    private static void Arrange(UIElement root) => LayoutEngine.Layout(root, new Rect(0f, 0f, 320f, 300f));

    [Fact]
    public void ADropInTheSecondLine_LandsThere()
    {
        foreach (var layout in new[] { LayoutMode.Row, LayoutMode.Grid })
        {
            var parent = Parent(layout, 6);
            (parent.WrapsLines, parent.GridColumns) = (layout == LayoutMode.Row, 3);
            Arrange(parent);
            Assert.Equal(50f, parent.Children[3].Bounds.Y);
            Assert.Equal(1, UIPlacement.IndexAt(parent, [], new Vector2(100f, 20f)));
            Assert.Equal(4, UIPlacement.IndexAt(parent, [], new Vector2(100f, 70f)));
            Assert.Equal(3, UIPlacement.IndexAt(parent, [], new Vector2(319f, 20f))); // after the last of the first line
            Assert.Equal(6, UIPlacement.IndexAt(parent, [], new Vector2(319f, 70f)));
            Assert.Equal(50f, UIPlacement.DropLine(parent, [], 4)!.Value.From.Y);
        }
    }

    [Fact]
    public void Shift_KeepsTheShape()
    {
        var was = new Rect(100f, 100f, 80f, 40f);
        Assert.Equal(new Rect(100f, 100f, 160f, 80f), UIPlacement.InShape(was, new Rect(100f, 100f, 160f, 50f), UIEdges.Right | UIEdges.Bottom));
        Assert.Equal(new Rect(20f, 60f, 160f, 80f), UIPlacement.InShape(was, new Rect(20f, 90f, 160f, 50f), UIEdges.Left | UIEdges.Top));
    }

    [Fact]
    public void Order_ChangesPlaces_AndInARowTheZIndex()
    {
        var document = Document(Parent(LayoutMode.Absolute, 4));
        var root = document.Root;
        var (first, last) = (root.Children[0], root.Children[3]);
        document.Selected = first;
        Assert.False(document.Arrange(UIOrder.Back));
        Assert.True(document.Arrange(UIOrder.Forward));
        Assert.Equal(1, IndexOf(root, first));
        Assert.True(document.Arrange(UIOrder.Front));
        Assert.Equal(3, IndexOf(root, first));
        document.Selected = last;
        Assert.True(document.Arrange(UIOrder.Back));
        Assert.Equal(0, IndexOf(root, last));

        document = Document(Parent(LayoutMode.Row, 3));
        root = document.Root;
        document.Selected = root.Children[0];
        Assert.True(document.Arrange(UIOrder.Front));
        Assert.Equal((0, 1), (IndexOf(root, document.Selected), document.Selected.ZIndex));
        Assert.True(document.Arrange(UIOrder.Back));
        Assert.Same(document.Selected, root.Children.OrderBy(c => c.ZIndex).First());
    }

    [Fact]
    public void Screens_AreReordered() => Assert.Equal(["b", "a", "c"], UIWiring.Reordered(["a", "b", "c"], 0, 1, after: true));

    [Fact]
    public void OtherTexts_AreOnlyTried()
    {
        IReadOnlyList<IReadOnlyList<string>> table = [["en", "pl"], ["Play", "Graj"], ["Quit", ""]];
        Assert.Equal([UITextPreview.AsTheyAre, UITextPreview.Longer, UITextPreview.PolishLetters, "pl"], UITextPreview.Names(table));
        Assert.Null(UITextPreview.For(UITextPreview.AsTheyAre, table));
        var polish = UITextPreview.For("pl", table)!;
        Assert.Equal(("Graj", "Quit"), (polish("Play"), polish("Quit")));
        Assert.True(UITextPreview.For(UITextPreview.Longer, table)!("Settings").Length >= 11);
        Assert.Equal("[b]Save[/b] S", UITextPreview.For(UITextPreview.Longer, table)!("[b]Save[/b]"));
        Assert.Equal("[color=accent]ąćę[/color] {0}", UITextPreview.For(UITextPreview.PolishLetters, table)!("[color=accent]ace[/color] {0}"));
    }

    [Fact]
    public void ANewButtonWraps_AndADataListHasARowAndAnEmptyText()
    {
        var button = Assert.IsType<Button>(Document(Parent(LayoutMode.Absolute, 0)).Add("Button"));
        Assert.True(button.Wrap);
        var list = Assert.IsType<DataList>(UIPieces.All.Single(p => p.Name == "Data list").Make());
        Assert.Equal(2, list.Content.Children.Count);
        var json = UILayoutSerializer.Save(list);
        Assert.Equal(json, UILayoutSerializer.Save(UILayoutSerializer.Load(json, "test")));
    }

    private static int IndexOf(UIElement parent, UIElement child) => parent.Children.ToList().IndexOf(child);

    private UILayoutDocument Document(UIElement root)
    {
        var path = Path.Combine(_root, "Menu.brlsui");
        File.WriteAllText(path, UILayoutSerializer.Save(root));
        return new UILayoutDocument(path, _ => null);
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

public sealed class DataListTests : IDisposable
{
    private sealed record Thing(int Id, string Name)
    {
        public int Count { get; set; } = 1;
    }

    private readonly UIHarness _ui = new();
    private readonly List<Thing> _things = [];
    private readonly List<string> _used = [];
    private readonly UIData _data = new();

    public void Dispose() => _ui.Dispose();

    private DataList Create(float rowHeight = 40f, Action<DataList>? also = null)
    {
        var list = new DataList { Items = "items", Width = 300, Height = 200, RowHeight = rowHeight };
        var row = new Panel { Name = "Row", Layout = LayoutMode.Row };
        var name = row.AddChild(new Label { Name = "Name" });
        name.DataBindings["text"] = "name";
        var title = row.AddChild(new Label { Name = "Title" });
        title.DataBindings["text"] = "title";
        row.AddChild(new Button { Name = "Use", Text = "Use", Action = "use" });
        list.Content.Layout = LayoutMode.Column;
        list.Content.AddChild(row);
        list.Content.AddChild(new Label { Name = "Empty", Text = "Nothing" });
        also?.Invoke(list);
        _data.Set("title", () => "Bag");
        _data.SetList("items", () => _things, t => t.Id, (r, t) => r.Set("name", () => $"{t.Name} {t.Count}").On("use", () => _used.Add(t.Name)));
        list = (DataList)UILayoutSerializer.Load(UILayoutSerializer.Save(list), "test");
        _ui.Context.Root.AddChild(list);
        _data.Apply(list);
        Frames();
        return list;
    }

    private void Frames()
    {
        for (var i = 0; i < 3; i++)
        {
            _ui.Frame();
        }
    }

    private void Fill(int count) => _things.AddRange(Enumerable.Range(0, count).Select(i => new Thing(i, $"T{i}")));

    private static string Names(DataList list) => string.Join(',', list.Rows.Select(r => ((Label)r.Element.Children[0]).Text));

    [Fact]
    public void RowsFollowTheList()
    {
        Fill(3);
        var list = Create();
        var empty = list.Content.Children.Single(c => c.Name == "Empty");
        Assert.Equal("T0 1,T1 1,T2 1", Names(list));
        Assert.Equal("Bag", ((Label)list.Rows[0].Element.Children[1]).Text); // the screen's own name
        Assert.False(empty.Visible);

        var second = list.Rows[1].Element;
        _things[1].Count = 5; // a plain field
        _things.Reverse();
        Frames();
        Assert.Equal("T2 1,T1 5,T0 1", Names(list));
        Assert.Same(second, list.Rows[1].Element);
        Assert.Equal([0f, 40f, 80f], list.Rows.Select(r => r.Element.Bounds.Y));

        _things[0] = new Thing(2, "New"); // another object with the same key
        _things.RemoveAt(1);
        Frames();
        Assert.Equal("New 1,T0 1", Names(list));
        _things.Clear();
        Frames();
        Assert.True(empty.Visible);
        Assert.Empty(list.Rows);
    }

    [Fact]
    public void AButtonInARow_KnowsItsThing_AndTheScreenDoesNotHear()
    {
        Fill(3);
        var list = Create();
        var heard = 0;
        _ui.Context.ActionInvoked += (_, _) => heard++;
        _ui.Click(list.Rows[1].Element.Children[2]);
        Assert.Equal(["T1"], _used);
        Assert.Equal(0, heard);
    }

    [Fact]
    public void WhenAThingGoes_TheFocusIsOnTheOneInItsPlace()
    {
        Fill(4);
        var list = Create();
        _ui.Context.SetFocus(list.Rows[1].Element.Children[2]);
        _things.RemoveAt(1);
        Frames();
        Assert.Same(list.Rows[1].Element.Children[2], _ui.Context.Focused);
        _things.RemoveRange(1, 2);
        Frames();
        Assert.Same(list.Rows[0].Element.Children[2], _ui.Context.Focused);
    }

    [Fact]
    public void ThousandsHaveOnlyTheRowsThatAreSeen()
    {
        Fill(5000);
        var list = Create();
        Assert.InRange(list.Rows.Count, 5, 10);
        Assert.Equal(200000f, list.ContentHeight, 0);
        list.ScrollOffset = 100000f;
        Frames();
        Assert.InRange(list.Rows.Count, 5, 10);
        var row = list.Rows.Single(r => r.Index == 2500);
        Assert.Equal((list.ContentBounds.Y, "T2500 1"), (row.Element.Bounds.Y, ((Label)row.Element.Children[0]).Text));
        _things.RemoveRange(10, 4990);
        Frames();
        Assert.Equal(list.MaxOffset, list.ScrollOffset);
        Assert.Equal(9, list.Rows[^1].Index);
    }

    [Fact]
    public void WithoutAHeight_ItStopsAtSomeRows_AndAGridHasColumns()
    {
        Fill(300);
        Assert.Equal(DataList.MostWithoutHeight, Create(rowHeight: 0f).Rows.Count);
        var grid = Create(also: l => (l.Content.Layout, l.Content.GridCell) = (LayoutMode.Grid, 90f));
        Assert.Equal(3, grid.Rows.Count(r => r.Element.Bounds.Y == grid.ContentBounds.Y));
        Assert.Equal(4000f, grid.ContentHeight, 0);
    }

    [Fact]
    public void AList_ComesToRestAtAnItem()
    {
        var list = _ui.Context.Root.AddChild(new ScrollView { Width = 100, Height = 100, SnapsToItems = true, Smoothing = 0f, ShowsMore = true });
        list.Content.Layout = LayoutMode.Column;
        for (var i = 0; i < 6; i++)
        {
            list.Content.AddChild(new Panel { Height = 80 });
        }

        Frames();
        Assert.Equal(0f, list.Fades.Before);
        list.ScrollOffset = 95f;
        Frames();
        Assert.Equal(80f, list.ScrollOffset);
        Assert.True(list.Fades is { Before: > 0f, After: > 0f });
        list.ScrollOffset = list.MaxOffset;
        Frames();
        Assert.Equal((list.MaxOffset, 0f), (list.ScrollOffset, list.Fades.After));
    }
}

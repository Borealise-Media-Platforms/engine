// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Structure;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Tests;

public sealed class TreeOrderTests
{
    private readonly Scene _scene = new();
    private readonly GameObject _a, _b, _c, _d;

    public TreeOrderTests() => (_a, _b, _c, _d) = (Make("A"), Make("B"), Make("C"), Make("D"));

    private GameObject Make(string name, GameObject? parent = null) => _scene.CreateGameObject(name, parent?.Transform);

    private string Roots => string.Concat(_scene.RootObjects.Select(o => o.Name));

    private static string Under(GameObject parent) => string.Concat(parent.Transform.Children.Select(c => c.GameObject.Name));

    [Fact]
    public void Roots_GoBeforeAndAfterEachOther()
    {
        Assert.True(TreeOrder.Move([_d], _b, TreePlace.Before));
        Assert.Equal("ADBC", Roots);
        Assert.True(TreeOrder.Move([_a], _c, TreePlace.After));
        Assert.Equal("DBCA", Roots);
        Assert.True(TreeOrder.Move([_d], null, TreePlace.After));
        Assert.Equal("BCAD", Roots);
    }

    [Fact]
    public void ToWhereItIs_ChangesNothing()
    {
        Assert.False(TreeOrder.Move([_b], _a, TreePlace.After));
        Assert.False(TreeOrder.Move([_b], _c, TreePlace.Before));
        Assert.False(TreeOrder.Move([_b], _b, TreePlace.After));
        Assert.False(TreeOrder.Move([_d], null, TreePlace.After));
        Assert.Equal("ABCD", Roots);
    }

    [Fact]
    public void Several_KeepTheirOrder_WhateverOrderTheyWereSelectedIn()
    {
        Assert.True(TreeOrder.Move([_d, _a], _c, TreePlace.Before));
        Assert.Equal("BADC", Roots);
        Assert.True(TreeOrder.Move([_c, _b], _b, TreePlace.After)); // next to one that goes along
        Assert.Equal("BCAD", Roots);
    }

    [Fact]
    public void Into_IsLast_AndUnderAnOpenRowFirst()
    {
        Assert.True(TreeOrder.Move([_b], _a, TreePlace.Inside));
        Assert.True(TreeOrder.Move([_c], _a, TreePlace.Inside));
        Assert.True(TreeOrder.Move([_d], _a, TreePlace.InsideFirst));
        Assert.Equal(("A", "DBC"), (Roots, Under(_a)));
        Assert.True(TreeOrder.Move([_b, _c], _a, TreePlace.Before)); // out again
        Assert.Equal(("BCA", "D"), (Roots, Under(_a)));
    }

    [Fact]
    public void AChildSelectedWithItsParent_GoesAlongInIt_AndPlacesInTheWorldStay()
    {
        _b.Transform.Position = new Vector2(5f, 0f);
        var child = Make("x", _b);
        child.Transform.Position = new Vector2(7f, 1f);
        _a.Transform.Position = new Vector2(1f, 1f);
        Assert.True(TreeOrder.Move([child, _b], _a, TreePlace.Inside));
        Assert.Equal(("B", "x"), (Under(_a), Under(_b)));
        Assert.Equal(new Vector2(7f, 1f), child.Transform.Position);
    }

    [Fact]
    public void ARowsEndsAreForBetween_AndItsMiddleForInto()
    {
        Assert.Equal(TreePlace.Before, StructureDrag.PlaceIn(0.1, null));
        Assert.Equal(TreePlace.Inside, StructureDrag.PlaceIn(0.5, false));
        Assert.Equal(TreePlace.After, StructureDrag.PlaceIn(0.9, false));
        Assert.Equal(TreePlace.InsideFirst, StructureDrag.PlaceIn(0.9, true));
    }

    [Theory]
    [InlineData(2, 3, 0, 0)] // far left: out to the root
    [InlineData(20, 3, 0, 1)]
    [InlineData(200, 3, 0, 3)] // never further in than the row above
    [InlineData(2, 2, 1, 1)] // nor out past the row below
    [InlineData(2, 1, 2, 1)]
    public void UnderALastChild_ThePointerSaysHowFarOut(double x, int row, int next, int depth) => Assert.Equal(depth, StructureDrag.DepthAt(x, row, next));
}

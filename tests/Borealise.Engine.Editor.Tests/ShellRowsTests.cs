// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Structure;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellRowsTests
{
    private sealed record Row(string Look);

    [Theory]
    [InlineData("a b c", "a b c", 0)]
    [InlineData("a b c", "a x c", 1)] // one renamed
    [InlineData("a b c", "a b c d", 1)]
    [InlineData("a b c d", "a d", 0)]
    [InlineData("a b c", "c a b", 1)]
    [InlineData("- a - b", "- b - a", 2)] // equal lines; what moved up is made anew
    [InlineData("", "a a", 2)]
    [InlineData("a a", "", 0)]
    public void OnlyTheRowsThatDiffer_AreMadeAnew(string before, string after, int made)
    {
        static string[] Split(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = Split(before).Select(l => new Row(l)).ToList();
        var old = rows.ToHashSet(ReferenceEqualityComparer.Instance);
        var count = 0;
        RowChanges.Apply(rows, Split(after), r => r.Look, look =>
        {
            count++;
            return new Row(look);
        });
        Assert.Equal(Split(after), rows.Select(r => r.Look));
        Assert.Equal((made, rows.Count - made), (count, rows.Count(old.Contains)));
    }

    [Fact]
    public void ARowIsTheSame_WhileWhatItShowsIs()
    {
        var player = new Scene().CreateGameObject("Player");
        var look = StructureLook.Of(player, 0, null, default);
        Assert.Equal(look, StructureLook.Of(player, 0, null, default));
        Assert.NotEqual(look, StructureLook.Of(player, 1, null, default));
        Assert.NotEqual(look, StructureLook.Of(player, 0, null, new StructureFlags { Locked = true }));
        player.Name = "Hero";
        Assert.NotEqual(look, StructureLook.Of(player, 0, null, default));
    }

    [Fact]
    public void DeepNamesGoInLess_AndThePointerStillFindsTheirDepth()
    {
        Assert.Equal((4d, 74d, 82d), (StructureRow.Inset(0), StructureRow.Inset(5), StructureRow.Inset(6)));
        Assert.All(Enumerable.Range(0, 30), depth => Assert.Equal((depth, depth), (StructureRow.DepthOf(StructureRow.Inset(depth)), StructureRow.DepthOf(StructureRow.Inset(depth) + 7))));
    }

    [Fact]
    public void ASearchForAComponentShowsAllOfIt_AndForAValueOnlyThat()
    {
        string[] labels = ["Position", "Rotation", "Scale"];
        Assert.True(PropertySearch.In("transf", "Transform", labels, folded: true) is { Everything: true, Rows: [true, true, true], Open: true });
        Assert.True(PropertySearch.In(" POSI ", "Transform", labels, folded: true) is { Everything: false, Any: true, Rows: [true, false, false], Open: true });
        Assert.False(PropertySearch.In("speed", "Transform", labels, folded: false).Any);
        Assert.True(PropertySearch.In("", "Transform", labels, folded: true) is { Everything: true, Rows: [true, true, true], Open: false }); // as it was before
    }
}

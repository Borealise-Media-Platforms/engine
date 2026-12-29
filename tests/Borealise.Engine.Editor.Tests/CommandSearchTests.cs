// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Dialogs;

namespace Borealise.Engine.Editor.Tests;

public sealed class CommandSearchTests
{
    private static readonly string[] Names = ["Add Rigidbody 2D", "Rigidbody 2D", "Duplicate", "Box Collider 2D", "Save Scene", "Save Scene As", "Player", "Player Shadow", "Clear Saved Game"];

    private static string? Best(string typed) => CommandSearch.Find(Names, typed, n => n, _ => "", 10) is [var best, ..] ? best : null;

    [Theory]
    [InlineData("dup", "Duplicate")]
    [InlineData("rb2", "Rigidbody 2D")]
    [InlineData("boxco", "Box Collider 2D")]
    [InlineData("save", "Save Scene")]
    [InlineData("scene as", "Save Scene As")]
    [InlineData("duplcate", "Duplicate")] // a letter missing
    [InlineData("dulpicate", "Duplicate")] // two swapped
    [InlineData("playerr", "Player")] // one too many
    [InlineData("PLAYER", "Player")]
    [InlineData("gameobject", null)]
    [InlineData("zzz", null)]
    [InlineData("", null)]
    [InlineData(" - ", null)]
    public void AFewLetters_FindWhatWasMeant(string typed, string? expected) => Assert.Equal(expected, Best(typed));

    [Fact]
    public void TheMenuCounts_ButTheNameFirst()
    {
        (string Name, string Place)[] entries = [("Point Light", "GameObject > Light"), ("Light It Up", "Tools")];
        Assert.Equal(["Light It Up", "Point Light"], CommandSearch.Find(entries, "light", e => e.Name, e => e.Place, 10).Select(e => e.Name));
        Assert.Equal("Point Light", Assert.Single(CommandSearch.Find(entries, "gameobject point", e => e.Name, e => e.Place, 10)).Name);
    }

    [Fact]
    public void ManyObjects_AreSearchedAtOnce()
    {
        var names = Enumerable.Range(0, 5000).Select(i => $"Enemy Ship Number {i}").ToArray();
        _ = CommandSearch.Find(names, "enemy", n => n, _ => "Object", 40);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("Enemy Ship Number 4321", CommandSearch.Find(names, "4321", n => n, _ => "Object", 40)[0]);
        Assert.Empty(CommandSearch.Find(names, "nothing like it", n => n, _ => "Object", 40));
        Assert.True(clock.ElapsedMilliseconds < 500, $"{clock.ElapsedMilliseconds} ms"); // far above what it takes, for a busy machine
    }

    [Fact]
    public void ASign_AsksForOneKind_AndNothingTyped_ShowsWhatWasUsedLast()
    {
        PaletteEntry Of(char kind, string name) => new(kind, "", name, "x", () => { });
        PaletteEntry[] entries = [Of('>', "Play"), Of('@', "Player"), Of('#', "player.png"), Of('?', "Player Help")];
        Assert.Equal(["Player"], CommandPalette.Find(entries, "@ pla", []).Select(e => e.Name));
        Assert.Equal(["player.png"], CommandPalette.Find(entries, "#", []).Select(e => e.Name));
        Assert.Equal(4, CommandPalette.Find(entries, "play", []).Count);
        Assert.Empty(CommandPalette.Find(entries, "", []));
        Assert.Equal(["Player", "Play"], CommandPalette.Find(entries, "", ["@x/Player", "@x/Gone", ">x/Play"]).Select(e => e.Name));
    }

    [Fact]
    public void Commands_KnowTheirMenu_AndWhatCannotBeDoneStaysOff()
    {
        var ran = 0;
        TopMenu menu = new("Object", () => [new("Copy", "Ctrl+C", () => ran++), MenuEntry.Separator, MenuEntry.Submenu("Light", [new("Spot...", Action: () => ran++)], enabled: false)]);
        var found = CommandPalette.Commands([menu]).ToList();
        Assert.Equal([("Copy", "Object", true), ("Spot", "Object > Light", false)], found.Select(e => (e.Name, e.Place, e.Enabled)));
        found[0].Run();
        Assert.Equal(1, ran);
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Xml.Linq;
using Avalonia.Controls;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Editor.Shell.Properties;

namespace Borealise.Engine.Editor.Tests;

public sealed class ComponentCatalogTests
{
    /// <summary>Pushes whoever stands in it. More about it.</summary>
    private sealed class Gust : Component;

    private static readonly string[] Sources = ["namespace Game;\n\n/// <summary>\n/// Pushes whoever stands in it, as <see cref=\"Fan\"/> does. More.\n/// </summary>\n[ComponentId(\"gust\")]\npublic sealed class Gust : Component\n{\n}\n"];

    private static IReadOnlyList<ComponentEntry> All() =>
        ComponentCatalog.List([typeof(BoxCollider2D), typeof(SpriteRenderer), typeof(AudioSource), typeof(Camera), typeof(Rigidbody2D), typeof(Gust)], () => Sources);

    [Fact]
    public void Components_AreGrouped_TheProjectsOwnFirst_WithWhatTheirDocumentationSays()
    {
        var all = All();
        Assert.Equal(("Gust", ComponentCatalog.OwnGroup, "Pushes whoever stands in it, as Fan does"), (all[0].Name, all[0].Group, all[0].About));
        Assert.Equal(["Your Scripts", "Rendering", "Rendering", "Physics", "Physics", "Sound"], all.Select(e => e.Group));
        Assert.NotEqual("", all.Single(e => e.Type == typeof(SpriteRenderer)).About); // carried in the editor
    }

    [Fact]
    public void EveryComponentOfTheEngine_IsKnownAsTheEngines() =>
        Assert.DoesNotContain(ComponentCatalog.OwnGroup, Build.EngineModuleSet.CreateRegistry().Types.Values.Select(ComponentCatalog.GroupOf));

    [Fact]
    public void ATypedWord_FindsNamesFirst_ThenDescriptions()
    {
        Assert.Equal("Box Collider 2D", ComponentCatalog.Find(All(), "boxcol")[0].Name);
        Assert.Equal("Box Collider 2D", ComponentCatalog.Find(All(), "coll")[0].Name);
        Assert.Equal("Gust", Assert.Single(ComponentCatalog.Find(All(), "whoever stands")).Name);
        Assert.Empty(ComponentCatalog.Find(All(), "zzz"));
        Assert.Equal(6, ComponentCatalog.Find(All(), " ").Count);
    }

    [Theory]
    [InlineData("coin counter", "CoinCounter")]
    [InlineData("Gust", "Gust")]
    [InlineData("2 fast", null)]
    [InlineData("a/b", null)]
    [InlineData("", null)]
    public void AClassName_IsMadeOfWhatWasTyped(string typed, string? expected) => Assert.Equal(expected, ComponentCatalog.ClassName(typed));

    [Fact]
    public void ADescription_IsTheFirstSentence_AndBrokenOnesAreNone()
    {
        Assert.Equal("Turns to the player", ComponentCatalog.Sentence(XElement.Parse("<summary>\n Turns to\n the player. Then waits.</summary>")));
        Assert.Equal("", ComponentCatalog.OwnDoc("Gust", ["/// <summary>half\nclass Gust { }"]));
        Assert.Equal("", ComponentCatalog.OwnDoc("Gust", ["// class Gust is gone"]));
    }

    [Theory]
    [InlineData("BoxCollider2D", "Box Collider 2D")]
    [InlineData("Light2D", "Light 2D")]
    [InlineData("moveSpeed", "Move Speed")]
    public void Names_KeepTheirDimensionTogether(string name, string expected) => Assert.Equal(expected, InspectableMember.Nicify(name));

    [Fact]
    public void ASidePanel_GrowsAwayFromItsEdge_WithinItsLimits()
    {
        Assert.Equal((300, 260), (SideGrip.Dragged(280, 20, Dock.Right), SideGrip.Dragged(280, 20, Dock.Left)));
        Assert.Equal((SideGrip.Narrowest, SideGrip.Widest), (SideGrip.Dragged(170, -50, Dock.Right), SideGrip.Dragged(600, -900, Dock.Left)));
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Modules.Tests;

public sealed class ProjectProfileTests
{
    [Theory]
    [InlineData("2d", ProjectProfile.TwoD)]
    [InlineData("3D", ProjectProfile.ThreeD)]
    [InlineData("App", ProjectProfile.App)]
    public void ProfilesParseFromTheirIds_InAnyCase(string text, ProjectProfile expected)
    {
        Assert.Equal(expected, ProjectProfiles.Parse(text));
        Assert.Equal(text.ToLowerInvariant(), expected.Id());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hybrid")]
    [InlineData("2d3d")]
    public void ThereIsNoOtherProfile(string? text)
    {
        Assert.False(ProjectProfiles.TryParse(text, out _));
        Assert.Throws<FormatException>(() => ProjectProfiles.Parse(text));
    }

    [Fact]
    public void OnlyTwoDContent_InfersTwoD_AndOnlyThreeDContent_InfersThreeD()
    {
        var twoD = ProfileInference.FromComponents([new("Borealise.Engine.Camera", "a.brls"), new("Borealise.Engine.SpriteRenderer", "a.brls"), new("Game.Player", "a.brls")]);
        Assert.Equal(ProjectProfile.TwoD, twoD.Profile);
        Assert.False(twoD.IsDefault);
        Assert.Contains("SpriteRenderer in a.brls", twoD.Describe(), StringComparison.Ordinal);

        var threeD = ProfileInference.FromComponents([new("Borealise.Engine.MeshRenderer", "b.brls"), new("Borealise.Engine.WorldTerrain", "b.brls"), new("Borealise.Engine.UIDocument", "b.brls")]);
        Assert.Equal(ProjectProfile.ThreeD, threeD.Profile);
        Assert.Equal(2, threeD.ThreeDEvidence.Count);
    }

    [Fact]
    public void MixedContent_IsAConflict_NeverAGuess()
    {
        var mixed = ProfileInference.FromComponents([new("Borealise.Engine.Tilemap", "Level.brls"), new("Borealise.Engine.Rigidbody", "Props/Crate.brlsprefab")]);
        Assert.True(mixed.IsConflict);
        Assert.Null(mixed.Profile);
        Assert.Contains("Tilemap in Level.brls", mixed.Describe(), StringComparison.Ordinal);
        Assert.Contains("Rigidbody in Props/Crate.brlsprefab", mixed.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void SharedContentOnly_FallsBackToTwoD_AndSaysSo()
    {
        var shared = ProfileInference.FromComponents([new("Borealise.Engine.Camera", "a.brls"), new("Borealise.Engine.AudioSource", "a.brls")]);
        Assert.Equal(ProjectProfile.TwoD, shared.Profile);
        Assert.True(shared.IsDefault);
        Assert.Contains("default", shared.Describe(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Borealise.Engine.Camera")]
    [InlineData("Borealise.Engine.Transform")]
    [InlineData("Borealise.Engine.AudioSource")]
    [InlineData("Borealise.Engine.UIDocument")]
    [InlineData("Borealise.Engine.MissionRunner")]
    public void SharedComponents_BelongToNoProfile(string id) => Assert.Null(ProfileInference.ProfileOf(id));
}

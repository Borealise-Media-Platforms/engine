// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Editor.Shell.Properties.Tools;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellToolsTests
{
    [Fact]
    public void ANewMixerGroupTakesTheFirstFreeNumber()
    {
        var mixer = new AudioMixer();
        mixer.Groups.Add(new AudioMixerGroup { Name = "Group 1" });
        mixer.Groups.Add(new AudioMixerGroup { Name = "Group 3" });
        Assert.Equal("Group 2", MixerGroupsTool.NewName(mixer));
    }

    [Fact]
    public void ACurveGraphShowsItsKeysWithRoomAndAtLeastOneUnit()
    {
        var flat = CurveView.RangeOf([new Borealise.Engine.Particles.CurveKey(0f, 0.5f), new Borealise.Engine.Particles.CurveKey(1f, 0.5f)]);
        Assert.True(flat.Min < 0f && flat.Max > 1f);
        var tall = CurveView.RangeOf([new Borealise.Engine.Particles.CurveKey(0f, -2f), new Borealise.Engine.Particles.CurveKey(1f, 8f)]);
        Assert.True(tall.Min < -2f && tall.Max > 8f);
    }
}

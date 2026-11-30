// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using MNVTEngine.Editor.Shell.Properties.Tools;

namespace MNVTEngine.Editor.Tests;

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
}

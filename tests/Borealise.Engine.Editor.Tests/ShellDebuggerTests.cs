// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Editor.Shell.Diagnostics;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellDebuggerTests
{
    [Fact]
    public void OutsidePlayModeTheBreakpointsAreListed()
    {
        Assert.Equal("Enter Play Mode to debug scripts.", DebuggerReport.Status(null, playing: false, s => s));
        var section = Assert.Single(DebuggerReport.Sections(null, playing: false, ["Missions/Intro.brlss:12"], [], s => s));
        Assert.Equal("Breakpoints", section.Title);
        Assert.Equal(["Missions/Intro.brlss:12"], section.Lines);
    }

    [Fact]
    public void WhileRunningWithoutRunnersThereIsNothingToList()
    {
        Assert.StartsWith("Running.", DebuggerReport.Status(null, playing: true, s => s));
        Assert.Empty(DebuggerReport.Sections(null, playing: true, ["Missions/Intro.brlss:12"], [], s => s));
    }
}

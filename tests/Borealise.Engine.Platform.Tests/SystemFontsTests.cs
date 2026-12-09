// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Platform;
using Xunit;

namespace Borealise.Engine.Platform.Tests;

public sealed class SystemFontsTests
{
    [Fact]
    public void AFontFoundIsAnExistingFile()
    {
        foreach (var font in new[] { SystemFonts.Text, SystemFonts.Monospace })
        {
            Assert.True(font is null || File.Exists(font), font);
        }
    }

    [Fact]
    public void AFontNoSystemHasIsNull() =>
        Assert.Null(SystemFonts.Find("no-such-font-mnvt.ttf", ["no-such-font-mnvt.ttf"]));

    [Fact]
    public void WindowsUsesSegoeUiWhenInstalled()
    {
        var segoe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf");
        if (OperatingSystem.IsWindows() && File.Exists(segoe))
        {
            Assert.Equal(segoe, SystemFonts.Text);
        }
    }
}

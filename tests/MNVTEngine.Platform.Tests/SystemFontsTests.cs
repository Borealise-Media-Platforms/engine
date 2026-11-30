// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-30.

using MNVTEngine.Platform;
using Xunit;

namespace MNVTEngine.Platform.Tests;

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

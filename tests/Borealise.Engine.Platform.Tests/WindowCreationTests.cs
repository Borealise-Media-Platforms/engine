// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Platform;
using Xunit;

namespace Borealise.Engine.Platform.Tests;

public sealed class WindowCreationTests
{
    [Fact]
    public void WithoutADisplay_TheReasonIsOneTheHostCanReport()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("DISPLAY") is null or ""
            && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is null or "", "There is a display to open a window on.");

        var ex = Assert.Throws<WindowCreationException>(() => new GameWindow(new GameWindowOptions { OpenGL = true }));

        Assert.Contains("desktop session", ex.Message, StringComparison.Ordinal);
    }
}

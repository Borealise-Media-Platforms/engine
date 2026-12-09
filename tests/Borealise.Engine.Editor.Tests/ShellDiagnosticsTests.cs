// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Borealise.Engine.Editor.Shell.Dialogs;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellDiagnosticsTests
{
    [Fact]
    public void ThresholdsAreFourIncreasingPercentages()
    {
        var thresholds = DiagnosticsDialog.ParseThresholds("50 80 100 150");
        Assert.NotNull(thresholds);
        Assert.Equal(0.8, thresholds.Warning, 6);
        Assert.Null(DiagnosticsDialog.ParseThresholds("50 80 100"));
        Assert.Null(DiagnosticsDialog.ParseThresholds("50 40 100 150"));
        Assert.Null(DiagnosticsDialog.ParseThresholds("50 80 x 150"));
    }
}

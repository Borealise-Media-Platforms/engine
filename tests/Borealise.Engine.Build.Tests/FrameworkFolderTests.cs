// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Build;

namespace Borealise.Engine.Build.Tests;

public sealed class FrameworkFolderTests : IDisposable
{
    private readonly string _shared = Directory.CreateTempSubdirectory("brls-shared-").FullName;

    public void Dispose() => Directory.Delete(_shared, recursive: true);

    [Fact]
    public void TheNamedVersion_IsTakenWhenItIsThere()
    {
        Directory.CreateDirectory(Path.Combine(_shared, "11.0.0"));
        Directory.CreateDirectory(Path.Combine(_shared, "11.0.2"));
        Assert.Equal(Path.Combine(_shared, "11.0.0"), BuildValidator.FrameworkFolder(_shared, "11.0.0"));
    }

    [Fact]
    public void ANewerPatch_IsWhatDotNetRollsForwardTo()
    {
        // A newer SDK (11.0.101) publishes the 11.0.1 runtime for a game whose runtime config names 11.0.0.
        Directory.CreateDirectory(Path.Combine(_shared, "11.0.1"));
        Directory.CreateDirectory(Path.Combine(_shared, "12.0.0"));
        Assert.Equal(Path.Combine(_shared, "11.0.1"), BuildValidator.FrameworkFolder(_shared, "11.0.0"));
    }

    [Fact]
    public void AnOlderPatchOrAnotherMajor_DoesNotCount()
    {
        Directory.CreateDirectory(Path.Combine(_shared, "11.0.0"));
        Directory.CreateDirectory(Path.Combine(_shared, "12.0.1"));
        Assert.Equal(Path.Combine(_shared, "11.0.3"), BuildValidator.FrameworkFolder(_shared, "11.0.3"));
    }
}

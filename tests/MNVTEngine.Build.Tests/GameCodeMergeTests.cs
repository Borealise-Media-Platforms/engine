// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-05.

using MNVTEngine.Build;
using MNVTEngine.GameAssemblies;
using MNVTEngine.Scenes;

namespace MNVTEngine.Build.Tests;

public sealed class GameCodeMergeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mnvt-merge-tests-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Inputs_AreTheGamesAssemblyFirst_ThenItsOwnLibraries_NotTheShippedOnesNorNativeOnes()
    {
        var scripts = Directory.CreateDirectory(Path.Combine(_root, "Scripts")).FullName;
        var managed = Directory.CreateDirectory(Path.Combine(_root, "Managed")).FullName;
        var library = typeof(GameCodeMergeTests).Assembly.Location; // any .NET assembly
        File.Copy(library, Path.Combine(scripts, "Game.Code.dll"));
        File.Copy(library, Path.Combine(scripts, "Game.Library.dll"));
        File.Copy(library, Path.Combine(scripts, "MNVTEngine.Core.dll"));
        File.Copy(library, Path.Combine(managed, "MNVTEngine.Core.dll"));
        var native = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "runtimes"), "*", SearchOption.AllDirectories)
            .First(f => f.Contains($"{Path.DirectorySeparatorChar}native{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        File.Copy(native, Path.Combine(scripts, "native.dll")); // a package's native library, not a .NET assembly

        var inputs = GameCodeMerge.Inputs(scripts, "Game.Code", managed).Select(Path.GetFileName);

        Assert.Equal(["Game.Code.dll", "Game.Library.dll"], inputs);
    }

    [Fact]
    public void ComponentsBuiltIntoTheExecutable_AreRegisteredFromItsAssembly()
    {
        var registry = ComponentRegistry.CreateDefault();

        Assert.Empty(GameAssemblyHost.RegisterBuiltIn(registry, typeof(GameCodeMergeTests).Assembly));
        Assert.True(registry.TryGetType("MNVTEngine.Build.Tests.MergedMarker", out var type));
        Assert.Equal(typeof(MergedMarker), type);
    }
}

[ComponentId("MNVTEngine.Build.Tests.MergedMarker")]
public sealed class MergedMarker : Component;

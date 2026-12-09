// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Build;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Build.Tests;

public sealed class GameCodeMergeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-merge-tests-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Inputs_AreTheGamesAssemblyFirst_ThenTheLibrariesItUses_NotTheShippedOnesNorOthersNorNativeOnes()
    {
        var scripts = Directory.CreateDirectory(Path.Combine(_root, "Scripts")).FullName;
        var managed = Directory.CreateDirectory(Path.Combine(_root, "Managed")).FullName;
        Assembly("Game.Code", new Version(1, 0), Path.Combine(scripts, "Game.Code.dll"), "Game.Library", "Borealise.Engine.Core", "native");
        Assembly("Game.Library", new Version(1, 0), Path.Combine(scripts, "Game.Library.dll"), "Game.Deep");
        Assembly("Game.Deep", new Version(1, 0), Path.Combine(scripts, "Game.Deep.dll"));
        Assembly("Borealise.Engine.Physics3D", new Version(1, 0), Path.Combine(scripts, "Borealise.Engine.Physics3D.dll")); // built, never used
        Assembly("Borealise.Engine.Core", new Version(1, 0), Path.Combine(scripts, "Borealise.Engine.Core.dll"));
        File.Copy(Path.Combine(scripts, "Borealise.Engine.Core.dll"), Path.Combine(managed, "Borealise.Engine.Core.dll"));
        var native = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "runtimes"), "*", SearchOption.AllDirectories)
            .First(f => f.Contains($"{Path.DirectorySeparatorChar}native{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        File.Copy(native, Path.Combine(scripts, "native.dll")); // a package's native library, not a .NET assembly

        var inputs = GameCodeMerge.Inputs(scripts, "Game.Code", managed).Select(Path.GetFileName);

        Assert.Equal(["Game.Code.dll", "Game.Deep.dll", "Game.Library.dll"], inputs);
    }

    [Fact]
    public void TheMergedExecutable_CarriesTheGamesVersion_NotTheHosts()
    {
        var package = Directory.CreateDirectory(Path.Combine(_root, "Package")).FullName;
        var scripts = Directory.CreateDirectory(Path.Combine(_root, "Scripts")).FullName;
        Directory.CreateDirectory(Path.Combine(package, Borealise.Engine.Runtime.GamePackage.ManagedFolder));
        Assembly("Game", new Version(1, 0, 0, 0), Path.Combine(package, "Game.dll"));
        Assembly("Game.Code", new Version(0, 1, 622, 0), Path.Combine(scripts, "Game.Code.dll"));
        var diagnostics = new List<BuildDiagnostic>();

        Assert.True(GameCodeMerge.Merge(package, "Game", scripts, "Game.Code", diagnostics), string.Join('\n', diagnostics));

        var merged = System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(package, "Game.dll"));
        Assert.Equal(("Game", new Version(0, 1, 622, 0)), (merged.Name, merged.Version));
    }

    [Fact]
    public void ComponentsBuiltIntoTheExecutable_AreRegisteredFromItsAssembly()
    {
        var registry = ComponentRegistry.CreateDefault();

        Assert.Empty(GameAssemblyHost.RegisterBuiltIn(registry, typeof(GameCodeMergeTests).Assembly));
        Assert.True(registry.TryGetType("Borealise.Engine.Build.Tests.MergedMarker", out var type));
        Assert.Equal(typeof(MergedMarker), type);
    }

    /// <summary>A minimal library with one type, as a host or a game's code, referencing <paramref name="references"/>.</summary>
    private static void Assembly(string name, Version version, string path, params string[] references)
    {
        using var assembly = Mono.Cecil.AssemblyDefinition.CreateAssembly(new Mono.Cecil.AssemblyNameDefinition(name, version), name, Mono.Cecil.ModuleKind.Dll);
        var module = assembly.MainModule;
        foreach (var reference in references)
        {
            module.AssemblyReferences.Add(new Mono.Cecil.AssemblyNameReference(reference, new Version(1, 0)));
        }

        module.Types.Add(new Mono.Cecil.TypeDefinition(name, "Marker", Mono.Cecil.TypeAttributes.Public | Mono.Cecil.TypeAttributes.Class, module.TypeSystem.Object));
        assembly.Write(path);
    }
}

[ComponentId("Borealise.Engine.Build.Tests.MergedMarker")]
public sealed class MergedMarker : Component;

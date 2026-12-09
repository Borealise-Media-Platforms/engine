// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Microsoft.Extensions.Logging.Abstractions;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build.Tests;

/// <summary>linux-x64 exports: file names, what a Linux build refuses, and a real export's layout (built from any system).</summary>
[Collection(GameExports.Name)]
public sealed class LinuxExportTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mnvt-linux-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A lingering build server may still hold files; the temp folder is cleaned by the OS eventually.
        }
    }

    [Theory]
    [InlineData("glfw3.dll", "libglfw.so.3")]
    [InlineData("soft_oal.dll", "libopenal.so")]
    [InlineData("vma.dll", "libvma.so")]
    [InlineData("cimgui.dll", "libcimgui.so")]
    public void NativeLibraries_AreNamedAsTheLinuxPackagesShipThem(string windows, string linux)
    {
        Assert.Equal(linux, GameTargets.NativeLibrary(windows, GameTargets.Linux));
        Assert.Equal(windows, GameTargets.NativeLibrary(windows, GameTargets.Windows));
    }

    [Fact]
    public void TheExecutableHasNoExtensionOnLinux()
    {
        Assert.Equal("Game", GameTargets.Executable("Game", GameTargets.Linux));
        Assert.Equal("Game.exe", GameTargets.Executable("Game", GameTargets.Windows));
        Assert.Contains(GameTargets.Linux, BuildProfile.SupportedTargets);
    }

    [Fact]
    public void ALinuxBuildRefusesTheBrowserModule_AndAotFromAnotherSystem()
    {
        var resolution = ModuleResolver.Resolve(ModuleCatalog.Builtin, ProjectProfile.ThreeD, new Dictionary<string, bool> { ["browser"] = true });
        var profile = new BuildProfile { Target = GameTargets.Linux, ScriptingBackend = "aot" };

        var codes = LinuxExport.Check(profile, resolution, buildingOnLinux: false).Select(d => d.Code).ToList();

        Assert.Equal(["MNVB126", "MNVB127"], codes);
        Assert.DoesNotContain("MNVB127", LinuxExport.Check(profile, resolution, buildingOnLinux: true).Select(d => d.Code));
    }

    [Fact]
    public async Task ALinuxExport_HasTheLinuxHostRuntimeAndLibraries_AndNoCrashHandler()
    {
        var engine = EngineLocation.FindRoot();
        var template = ProjectTemplates.List(EngineLocation.TemplatesDirectory(engine)).Single(t => t.Id == "basic-2d");
        var project = Path.Combine(_root, "LinuxTest");
        ProjectTemplates.Create(template, "LinuxTest", project, engine);

        var result = await new GameBuilder(NullLogger.Instance).BuildAsync(project, new BuildOptions { Target = GameTargets.Linux }, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
        var output = result.OutputDirectory!;
        Assert.Equal(Path.Combine(output, "LinuxTest"), result.Executable);
        Assert.True(File.Exists(Path.Combine(output, "LinuxTest")));
        Assert.False(File.Exists(Path.Combine(output, "LinuxTest.exe")));
        Assert.False(File.Exists(Path.Combine(output, "MNVTCrashHandler.exe")));
        Assert.Empty(Directory.EnumerateFiles(output, "*.so*")); // all in Dependencies/Native
        foreach (var library in new[] { "libglfw.so.3", "libvma.so" }) // every game's window and GPU memory; the template has no audio
        {
            Assert.True(File.Exists(Path.Combine(output, GamePackage.NativeFolder, library)), library);
        }

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(output, GamePackage.RuntimeFolder), "libcoreclr.so", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(output, "*.exe", SearchOption.AllDirectories));
    }
}

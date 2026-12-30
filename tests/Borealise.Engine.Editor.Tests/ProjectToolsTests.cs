// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.Extensions.Logging.Abstractions;
using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Tests;

public sealed class ProjectToolsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-tools-").FullName;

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

    [Fact]
    public void RecentProjects_KeepMostRecentFirst_WithoutDuplicatesOrMissingFolders()
    {
        var file = Path.Combine(_root, "recent.json");
        var recent = new RecentProjects(file);
        Assert.Empty(recent.Load());

        string Project(string name)
        {
            var path = Path.Combine(_root, name, name + ".brlsproj");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{}");
            return path;
        }

        var a = Project("A");
        var b = Project("B");
        recent.Add(a);
        recent.Add(b);
        recent.Add(a);
        Assert.Equal([a, b], recent.Load());

        File.Delete(b);
        Assert.Equal([a], recent.Load());
        recent.Remove(a);
        Assert.Empty(recent.Load());

        File.WriteAllText(file, "not json");
        Assert.Empty(recent.Load());
    }

    [Fact]
    public async Task BuildController_BuildsAndValidatesInTheBackground()
    {
        var engine = EngineLocation.FindRoot();
        var template = ProjectTemplates.List(EngineLocation.TemplatesDirectory(engine)).Single(t => t.Id == "empty-2d");
        var project = GameProject.Load(ProjectTemplates.Create(template, "ToolGame", Path.Combine(_root, "ToolGame"), engine));
        var build = new BuildController(project, NullLoggerFactory.Instance);
        Assert.Equal("release", build.Profile);
        Assert.False(build.RunLastBuild()); // nothing built yet

        build.StartValidation();
        Assert.True(build.IsBusy);
        Assert.Throws<InvalidOperationException>(() => build.StartBuild(runWhenDone: false));
        await WaitAsync(build);
        Assert.DoesNotContain(build.LastValidation!, d => d.Severity == BuildSeverity.Error);

        build.Profile = "debug";
        build.StartBuild(runWhenDone: false);
        Assert.StartsWith("Building", build.Status, StringComparison.Ordinal);
        await WaitAsync(build);
        Assert.True(build.LastBuild!.Succeeded, string.Join("\n", build.LastBuild.Diagnostics));
        Assert.Equal(Path.Combine(project.RootDirectory, "Builds", "debug"), build.OutputDirectory);
        Assert.True(File.Exists(Path.Combine(build.OutputDirectory, GameTargets.Executable("ToolGame", OperatingSystem.IsLinux() ? GameTargets.Linux : GameTargets.Windows))));
        Assert.Null(build.Status);
        Assert.Equal([BuildStage.Preparing, BuildStage.Assets, BuildStage.Program, BuildStage.Packing, BuildStage.Checking], build.Steps.Select(s => s.Stage).Where(s => s is not (BuildStage.Scripts or BuildStage.NativeCode)));
        Assert.True(build.LastBuild.Bytes > 0);
        Assert.Null(build.Grew); // there was none before
        var report = BuildReport.Read(build.OutputDirectory)!;
        var biggest = BuildReport.Biggest(report, 5);
        Assert.Equal(5, biggest.Count);
        Assert.Equal(biggest.OrderByDescending(b => b.Bytes), biggest);

        // Stopped halfway: the game from before is still there.
        var game = Directory.GetLastWriteTimeUtc(build.OutputDirectory);
        var before = build.LastBuild;
        build.StartBuild(runWhenDone: true);
        while (build.Steps.Count < 3) // the game program is being made
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        build.Cancel();
        await WaitAsync(build);
        Assert.True(build.WasCancelled);
        Assert.Same(before, build.LastBuild);
        Assert.Equal(game, Directory.GetLastWriteTimeUtc(build.OutputDirectory));
        Assert.False(build.GameIsRunning);

        build.Quick = true;
        Assert.Equal(Path.Combine(project.RootDirectory, "Builds", "quick"), build.OutputDirectory);
    }

    private static async Task WaitAsync(BuildController build)
    {
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while (!build.Update())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.False(build.IsBusy);
    }
}

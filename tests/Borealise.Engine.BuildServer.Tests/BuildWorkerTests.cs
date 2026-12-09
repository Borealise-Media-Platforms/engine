// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.BuildServer.Tests;

public sealed class BuildWorkerTests : IDisposable
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private readonly string _root = Directory.CreateTempSubdirectory("brls-build-worker-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task ANewerPushOfTheBranch_StopsTheRunningBuild_AndBuildsTheNewestCommit()
    {
        var options = BuildPlanningTests.Options();
        options.Workspace = _root;
        var store = new BuildStore(_root, 10);
        var processes = new BlockingProcesses();
        using var http = new HttpClient();
        using var worker = new BuildWorker(store, new BuildRunner(options, store, new Workspace(options, processes), processes, TimeProvider.System),
            new GitHubStatus(http, options, NullLogger<GitHubStatus>.Instance), NullLogger<BuildWorker>.Instance);
        await worker.StartAsync(TestContext.Current.CancellationToken);

        var older = BuildPlanner.Manual(options, "master", DateTimeOffset.UtcNow)!;
        worker.Enqueue(older);
        await processes.Building.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        processes.Block = false;
        var newer = BuildPlanner.Manual(options, "master", DateTimeOffset.UtcNow.AddSeconds(1))!;
        worker.Enqueue(newer);

        await WaitAsync(() => newer.State == BuildState.Succeeded);
        Assert.Equal(BuildState.Superseded, older.State);
        await worker.StopAsync(TestContext.Current.CancellationToken);
    }

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.True(done());
    }

    /// <summary>The first game build runs until it is stopped; later ones finish.</summary>
    private sealed class BlockingProcesses : IProcessRunner
    {
        public TaskCompletionSource Building { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Block { get; set; } = true;

        public async Task<int> RunAsync(Command command, TextWriter log, CancellationToken cancellationToken)
        {
            if (command.File == "git" && command.Arguments[0] == "rev-parse")
            {
                await log.WriteLineAsync(Commit.AsMemory(), cancellationToken);
            }

            if (command.File == "dotnet" && command.Arguments.Contains("--profile"))
            {
                if (Block)
                {
                    Building.TrySetResult();
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }

                var output = command.Arguments[command.Arguments.ToList().IndexOf("--output") + 1];
                Directory.CreateDirectory(output);
                await File.WriteAllTextAsync(Path.Combine(output, "Game.exe"), "game", cancellationToken);
            }

            return 0;
        }
    }
}

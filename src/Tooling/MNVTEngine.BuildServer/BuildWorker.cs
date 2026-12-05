// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-05.

using System.Threading.Channels;

namespace MNVTEngine.BuildServer;

/// <summary>
/// Builds one at a time, in the order they came: a build takes the whole machine, and the checkouts are shared. A
/// build superseded while it waited is skipped.
/// </summary>
public sealed partial class BuildWorker(BuildStore store, BuildRunner runner, GitHubStatus status, ILogger<BuildWorker> logger) : BackgroundService
{
    private readonly Channel<string> _queue = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Stores and queues a build.</summary>
    public void Enqueue(BuildJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        store.Add(job);
        _queue.Writer.TryWrite(job.Id);
        LogQueued(logger, job.Id, job.Trigger, job.Ref, job.Reason);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var id in _queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            if (store.Find(id) is not { State: BuildState.Queued } job)
            {
                continue;
            }

            try
            {
                await runner.RunAsync(job, () => status.SetAsync(job, stoppingToken), stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                job.State = BuildState.Failed;
                job.Error = ex.Message;
                job.FinishedAt = DateTimeOffset.UtcNow;
                store.Save(job);
                LogCrashed(logger, job.Id, ex);
            }

            LogFinished(logger, job.Id, job.State);
            await status.SetAsync(job, stoppingToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Build {Id} queued: {Trigger} at {Ref} ({Reason})")]
    private static partial void LogQueued(ILogger logger, string id, string trigger, string @ref, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Build {Id} {State}")]
    private static partial void LogFinished(ILogger logger, string id, BuildState state);

    [LoggerMessage(Level = LogLevel.Error, Message = "Build {Id} stopped by an error")]
    private static partial void LogCrashed(ILogger logger, string id, Exception exception);
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Threading.Channels;

namespace Borealise.Engine.BuildServer;

/// <summary>
/// Builds one at a time, in the order they came: a build takes the whole machine, and the checkouts are shared. A
/// newer build of a branch supersedes its older one: skipped while it waits, stopped while it runs, so the newest
/// commit is built as soon as it is pushed. Tags are never superseded.
/// </summary>
public sealed partial class BuildWorker(BuildStore store, BuildRunner runner, GitHubStatus status, ILogger<BuildWorker> logger) : BackgroundService
{
    private readonly Channel<string> _queue = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Lock _gate = new();
    private (BuildJob Job, CancellationTokenSource Stop)? _running;

    /// <summary>Stores and queues a build.</summary>
    public void Enqueue(BuildJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        store.Add(job);
        lock (_gate)
        {
            if (_running is { } running && running.Job.Ref == job.Ref && !running.Job.IsTag && !job.IsTag)
            {
                running.Stop.Cancel(); // its process is killed; the worker records it as superseded
                LogSuperseding(logger, running.Job.Id, job.Id);
            }
        }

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

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            lock (_gate)
            {
                _running = (job, stop);
            }

            try
            {
                await runner.RunAsync(job, () => status.SetAsync(job, stoppingToken), stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                Superseded(job);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                job.State = BuildState.Failed;
                job.Error = ex.Message;
                job.FinishedAt = DateTimeOffset.UtcNow;
                store.Save(job);
                LogCrashed(logger, job.Id, ex);
            }

            finally
            {
                lock (_gate)
                {
                    _running = null;
                }
            }

            LogFinished(logger, job.Id, job.State);
            await status.SetAsync(job, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>Records a build a newer one stopped, and drops its unfinished output.</summary>
    private void Superseded(BuildJob job)
    {
        job.State = BuildState.Superseded;
        job.Error = "A newer commit of the branch was pushed.";
        job.FinishedAt = DateTimeOffset.UtcNow;
        store.Save(job);
        var output = Path.Combine(store.Folder(job.Id), "out");
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Build {Id} superseded by {Newer}: stopping it")]
    private static partial void LogSuperseding(ILogger logger, string id, string newer);

    [LoggerMessage(Level = LogLevel.Information, Message = "Build {Id} queued: {Trigger} at {Ref} ({Reason})")]
    private static partial void LogQueued(ILogger logger, string id, string trigger, string @ref, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Build {Id} {State}")]
    private static partial void LogFinished(ILogger logger, string id, BuildState state);

    [LoggerMessage(Level = LogLevel.Error, Message = "Build {Id} stopped by an error")]
    private static partial void LogCrashed(ILogger logger, string id, Exception exception);
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Diagnostics;

namespace Borealise.Engine.BuildServer;

/// <summary>A command a build runs: the program, its arguments, folder and extra variables.</summary>
/// <param name="Display">What the log shows instead of the arguments, which may carry secrets.</param>
public sealed record Command(string File, IReadOnlyList<string> Arguments, string WorkingDirectory, IReadOnlyDictionary<string, string> Environment, string Display);

/// <summary>Runs the commands of a build (a seam for tests).</summary>
public interface IProcessRunner
{
    /// <summary>Runs <paramref name="command"/> with its output in <paramref name="log"/>; the exit code, or -1 when it could not start.</summary>
    Task<int> RunAsync(Command command, TextWriter log, CancellationToken cancellationToken);
}

/// <summary>Runs commands as processes; a cancelled one is killed with its children.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<int> RunAsync(Command command, TextWriter log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(log);
        var start = new ProcessStartInfo(command.File)
        {
            WorkingDirectory = command.WorkingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in command.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in command.Environment)
        {
            start.Environment[name] = value;
        }

        await log.WriteLineAsync($"$ {command.Display}".AsMemory(), cancellationToken).ConfigureAwait(false);
        using var process = new Process { StartInfo = start };
        void Line(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is not null)
            {
                lock (log)
                {
                    log.WriteLine(e.Data);
                }
            }
        }

        process.OutputDataReceived += Line;
        process.ErrorDataReceived += Line;
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            await log.WriteLineAsync($"Could not start {command.File}: {ex.Message}".AsMemory(), cancellationToken).ConfigureAwait(false);
            return -1;
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return process.ExitCode;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Diagnostics;
using Borealise.Engine.Build;
using Borealise.Engine.Versioning;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// .NET's WebAssembly tools (the <c>wasm-tools</c> workload), which browser builds need once: whether they are there, and
/// getting them for somebody who never opens a terminal.
/// </summary>
public static class WebTools
{
    /// <summary>What the tools take on the disk, by an install into a fresh SDK.</summary>
    public const string Size = "about 1 GB";

    private static readonly string[] InstallArguments = ["workload", "install", "wasm-tools"];

    /// <summary>
    /// Asks the SDK that builds would use (<paramref name="directory"/>'s global.json may pin one).
    /// Null when it did not say; a build then says what is missing.
    /// </summary>
    public static async Task<bool?> InstalledAsync(string directory, CancellationToken cancellationToken)
    {
        var result = await DotnetCli.RunAsync(["workload", "list", "--machine-readable"], directory, TimeSpan.FromMinutes(2), cancellationToken).ConfigureAwait(false);
        return result.Succeeded ? Lists(result.Output) : null;
    }

    /// <summary>Reads <c>dotnet workload list --machine-readable</c>: JSON between two marker lines.</summary>
    public static bool? Lists(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var (start, end) = (output.IndexOf('{', StringComparison.Ordinal), output.LastIndexOf('}'));
        if (start < 0 || end < start)
        {
            return null;
        }

        try
        {
            return JObject.Parse(output[start..(end + 1)])["installed"] is JArray installed ? installed.Any(w => (string?)w == "wasm-tools") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether this user may add to .NET. A .NET that belongs to the system (a Linux package) cannot be changed without
    /// root, which the editor does not ask for. On Windows .NET's own installer asks for the rights it needs.
    /// </summary>
    public static bool MayInstall(string dotnet)
    {
        ArgumentNullException.ThrowIfNull(dotnet);
        if (OperatingSystem.IsWindows())
        {
            return true;
        }

        var real = File.ResolveLinkTarget(dotnet, returnFinalTarget: true)?.FullName ?? dotnet; // /usr/bin/dotnet is a link
        var probe = Path.Combine(Path.GetDirectoryName(real) ?? "/", $".brls-{Guid.NewGuid():N}");
        try
        {
            File.Create(probe, 1, FileOptions.DeleteOnClose).Dispose();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The command to run by hand when the editor may not, or its try failed.</summary>
    public static string Command(string dotnet, bool windows)
    {
        ArgumentNullException.ThrowIfNull(dotnet);
        var program = dotnet.Contains(' ', StringComparison.Ordinal) ? $"\"{dotnet}\"" : dotnet;
        // & : PowerShell, which administrators' terminals open, takes a quoted path alone for text
        return $"{(windows ? program.StartsWith('"') ? "& " : "" : "sudo ")}{program} {string.Join(' ', InstallArguments)}";
    }

    /// <summary>Installs them, telling <paramref name="progress"/> each line .NET says. Null when done, else what it said last.</summary>
    /// <exception cref="OperationCanceledException">Cancelled; what was downloaded is used by the next try.</exception>
    public static async Task<string?> InstallAsync(string directory, Action<string> progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var start = new ProcessStartInfo(DotnetProgram.Path, InstallArguments) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        var last = new Queue<string>();
        void Heard(string? line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            lock (last)
            {
                last.Enqueue(line.Trim());
                if (last.Count > 6)
                {
                    last.Dequeue();
                }
            }

            progress(line.Trim());
        }

        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => Heard(e.Data);
        process.ErrorDataReceived += (_, e) => Heard(e.Data);
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return $"Could not start '{start.FileName}': {ex.Message}";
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

        lock (last)
        {
            return process.ExitCode == 0 ? null : string.Join('\n', last);
        }
    }
}

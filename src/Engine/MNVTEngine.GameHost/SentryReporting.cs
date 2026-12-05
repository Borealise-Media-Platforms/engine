// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-05.

using System.Reflection;
using Microsoft.Extensions.Logging;
using MNVTEngine.Core.Logging;
using MNVTEngine.CrashReporting;
using Sentry;

namespace MNVTEngine.GameHost;

/// <summary>
/// The game's crashes in its Sentry project (<c>crashReporting.sentryDsn</c>, stamped into this executable by the
/// build): the SDK sends unhandled .NET exceptions with frames Sentry resolves from the uploaded symbols, and the log
/// before them as breadcrumbs. Native crashes go from the crash handler, with their minidump (<see cref="Target"/>).
/// Nothing is sent without a DSN, or with <c>MNVT_SENTRY=0</c>.
/// </summary>
internal static class SentryReporting
{
    /// <summary>The stamped Sentry project; null when the game has none.</summary>
    public static SentryTarget? Target { get; } = Read();

    /// <summary>Starts the SDK and feeds it the log; dispose it last (it sends what is queued).</summary>
    public static IDisposable? Start(LogHub hub)
    {
        if (Target is not { } target || SentryTarget.Disabled)
        {
            return null;
        }

        var sdk = SentrySdk.Init(o =>
        {
            o.Dsn = target.Dsn;
            o.Release = target.Release;
            o.Environment = target.Environment;
            o.SendDefaultPii = false; // no user name, no IP address
            o.ServerName = "game"; // not the player's machine name
            o.AutoSessionTracking = false;
            o.IsGlobalModeEnabled = true; // one player, one scope for the whole process
            o.MaxBreadcrumbs = 200;
        });
        hub.AddSink(new Breadcrumbs());
        return sdk;
    }

    private static SentryTarget? Read()
    {
        var metadata = typeof(SentryReporting).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(a => a.Key, a => a.Value, StringComparer.Ordinal);
        return metadata.GetValueOrDefault("MNVTEngine.SentryDsn") is { Length: > 0 } dsn
            ? new SentryTarget(dsn, metadata.GetValueOrDefault("MNVTEngine.SentryRelease") ?? "unknown", metadata.GetValueOrDefault("MNVTEngine.SentryEnvironment") ?? "production")
            : null;
    }

    /// <summary>The log as breadcrumbs: what the game did before it crashed.</summary>
    private sealed class Breadcrumbs : ILogSink
    {
        public void Write(LogEntry entry)
        {
            if (entry.Level >= LogLevel.Information)
            {
                SentrySdk.AddBreadcrumb(entry.Message, entry.Category, level: entry.Level switch
                {
                    LogLevel.Warning => BreadcrumbLevel.Warning,
                    LogLevel.Error => BreadcrumbLevel.Error,
                    LogLevel.Critical => BreadcrumbLevel.Fatal,
                    _ => BreadcrumbLevel.Info,
                });
            }
        }
    }
}

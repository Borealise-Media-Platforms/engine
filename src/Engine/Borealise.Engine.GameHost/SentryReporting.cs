// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Reflection;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.CrashReporting;
using Sentry;

namespace Borealise.Engine.GameHost;

/// <summary>
/// The game's crashes in its Sentry project (<c>crashReporting.sentryDsn</c>, stamped into the game's host by the
/// build), in every host (desktop, browser, Android; see Sentry.props): the SDK sends unhandled .NET exceptions and the
/// fatal errors the engine caught itself (logged as critical, as the browser host's game loop does), with frames Sentry
/// resolves from the uploaded symbols, and the log before them as breadcrumbs. On the desktop native crashes go from
/// the crash handler with their minidump (<see cref="Target"/>); on Android, Sentry's Android SDK takes them. Nothing
/// is sent without a DSN, or with <c>MNVT_SENTRY=0</c>.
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
            o.StackTraceMode = StackTraceMode.Original; // frames as type and method name, which a relay can turn back (SentryEnvelope)
        });
        hub.AddSink(new Breadcrumbs());
        return sdk;
    }

    private static SentryTarget? Read()
    {
        var metadata = typeof(SentryReporting).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(a => a.Key, a => a.Value, StringComparer.Ordinal);
        return metadata.GetValueOrDefault("Borealise.Engine.SentryDsn") is { Length: > 0 } dsn
            ? new SentryTarget(dsn, metadata.GetValueOrDefault("Borealise.Engine.SentryRelease") ?? "unknown", metadata.GetValueOrDefault("Borealise.Engine.SentryEnvironment") ?? "production")
            : null;
    }

    /// <summary>The log as breadcrumbs: what the game did before it crashed.</summary>
    private sealed class Breadcrumbs : ILogSink
    {
        public void Write(LogEntry entry)
        {
            if (entry is { Level: LogLevel.Critical, Exception: { } fatal })
            {
                SentrySdk.CaptureException(fatal); // caught by the engine, so the SDK's own hook never sees it
            }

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

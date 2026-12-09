// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.CrashReporting;

/// <summary>
/// Where an exported game sends its crashes: a Sentry project (the project's <c>crashReporting.sentryDsn</c>, stamped
/// into the game's executable by the build). The game sends .NET exceptions itself; the crash handler sends the
/// minidump of a native crash (<see cref="MinidumpUrl"/>).
/// </summary>
/// <param name="Dsn">The project's DSN: <c>https://&lt;public key&gt;@&lt;host&gt;/&lt;project id&gt;</c>.</param>
/// <param name="Release">The build, as Sentry groups crashes by it (<c>&lt;game&gt;@&lt;build id&gt;</c>).</param>
/// <param name="Environment">The build profile ("release", "debug").</param>
public sealed record SentryTarget(string Dsn, string Release, string Environment)
{
    /// <summary>Set to "0" to send nothing (a tester's machine, a CI run of the game).</summary>
    public const string DisableVariable = "MNVT_SENTRY";

    /// <summary>
    /// Sentry's minidump endpoint for <see cref="Dsn"/>: <c>https://host/api/&lt;id&gt;/minidump/?sentry_key=&lt;key&gt;</c>.
    /// Null when the DSN is not one (no key, no project id, not http or https).
    /// </summary>
    public Uri? MinidumpUrl =>
        Uri.TryCreate(Dsn, UriKind.Absolute, out var dsn) && dsn.Scheme is "https" or "http"
        && dsn.UserInfo.Split(':')[0] is { Length: > 0 } key
        && dsn.AbsolutePath.TrimEnd('/') is { Length: > 1 } path
        && path[(path.LastIndexOf('/') + 1)..] is { Length: > 0 } project
            ? new Uri($"{dsn.Scheme}://{dsn.Authority}{path[..(path.LastIndexOf('/') + 1)]}api/{project}/minidump/?sentry_key={Uri.EscapeDataString(key)}")
            : null;

    /// <summary>The handler's arguments for this target (see <see cref="CrashProtocol.SentryDsn"/>).</summary>
    public IEnumerable<string> Arguments => [CrashProtocol.SentryDsn, Dsn, CrashProtocol.SentryRelease, Release, CrashProtocol.SentryEnvironment, Environment];

    /// <summary>Off on this machine (<see cref="DisableVariable"/>).</summary>
    public static bool Disabled => System.Environment.GetEnvironmentVariable(DisableVariable) == "0";
}

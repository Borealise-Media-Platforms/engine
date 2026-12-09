// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

namespace Borealise.Engine.Runtime;

/// <summary>
/// Crash reports of the exported game sent to a Sentry project (the <c>"crashReporting"</c> section). With a DSN, the
/// game sends its unhandled .NET exceptions and the crash handler its native crashes, on their own, without asking the
/// player (say so in the game's privacy policy). With an organization and a project too, release builds upload their
/// debug symbols (PDBs, kept out of the shipped game) so Sentry shows file names and lines; the upload reads the auth
/// token from the <c>SENTRY_AUTH_TOKEN</c> environment variable, never from the project.
/// </summary>
public sealed class CrashReportingSettings
{
    /// <summary>The Sentry project's DSN (<c>https://key@o1.ingest.sentry.io/2</c>); null sends nothing.</summary>
    public string? SentryDsn { get; set; }

    /// <summary>The organization slug symbols are uploaded to.</summary>
    public string? SentryOrg { get; set; }

    /// <summary>The project slug symbols are uploaded to.</summary>
    public string? SentryProject { get; set; }

    /// <summary>Sentry's web address for the upload; another one for a self-hosted Sentry.</summary>
    public Uri SentryUrl { get; set; } = new("https://sentry.io/");

    /// <summary>True when the DSN is one: http or https, with a key and a project id.</summary>
    public static bool IsDsn(string dsn) =>
        Uri.TryCreate(dsn, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.UserInfo.Length > 0 && uri.AbsolutePath.Trim('/').Length > 0;

    /// <summary>Symbols are uploaded: a DSN, an organization and a project.</summary>
    public bool UploadsSymbols => SentryDsn is not null && SentryOrg is { Length: > 0 } && SentryProject is { Length: > 0 };
}

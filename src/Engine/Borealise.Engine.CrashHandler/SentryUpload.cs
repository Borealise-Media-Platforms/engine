// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Globalization;
using System.Net.Http.Headers;

namespace Borealise.Engine.CrashReporting;

/// <summary>
/// Sends a native crash to the game's Sentry project: the minidump (Sentry walks its stacks with the uploaded symbols),
/// with the report and the log as attachments. Failing to send is only reported: the crash report stays on disk.
/// </summary>
internal static class SentryUpload
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public static void Send(SentryTarget target, string folder, string? logFileName, int exitCode)
    {
        if (target.MinidumpUrl is not { } url)
        {
            CrashHandler.Report($"Crash not sent to Sentry: '{target.Dsn}' is not a Sentry DSN.");
            return;
        }

        try
        {
            using var client = new HttpClient { Timeout = Timeout };
            using var form = new MultipartFormDataContent();
            Attach(form, "upload_file_minidump", Path.Combine(folder, CrashReports.DumpFileName));
            Attach(form, CrashReports.ReportFileName, Path.Combine(folder, CrashReports.ReportFileName));
            if (logFileName is not null)
            {
                Attach(form, logFileName, Path.Combine(folder, logFileName));
            }

            form.Add(new StringContent(target.Release), "sentry[release]");
            form.Add(new StringContent(target.Environment), "sentry[environment]");
            form.Add(new StringContent(CrashReport.Describe(exitCode)), "sentry[tags][crash]");
            form.Add(new StringContent(exitCode.ToString("X8", CultureInfo.InvariantCulture)), "sentry[tags][exit_code]");
            using var response = client.PostAsync(url, form).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
            {
                CrashHandler.Report($"Crash not sent to Sentry: {(int)response.StatusCode} {response.ReasonPhrase}.");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            CrashHandler.Report($"Crash not sent to Sentry: {ex.Message}");
        }
    }

    private static void Attach(MultipartFormDataContent form, string name, string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var content = new ByteArrayContent(File.ReadAllBytes(path));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(content, name, Path.GetFileName(path));
    }
}

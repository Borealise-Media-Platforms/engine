// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-05.

using System.IO.Compression;
using System.Net.Http.Headers;
using MNVTEngine.Runtime;

namespace MNVTEngine.Build;

/// <summary>
/// The debug symbols of a release build for the game's Sentry project (<see cref="CrashReportingSettings"/>): every
/// .pdb leaves the shipped game for <c>Library/Build/&lt;profile&gt;/Symbols</c>, and goes to Sentry as one zip of debug
/// information files, which resolves the frames of the crashes the game sends to files and lines.
/// </summary>
public static class SentrySymbols
{
    /// <summary>The variable the upload reads Sentry's auth token from (scope project:releases or project:write).</summary>
    public const string TokenVariable = "SENTRY_AUTH_TOKEN";

    public static TimeSpan UploadTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Moves the .pdb files out of <paramref name="packageDirectory"/> into <paramref name="symbolsDirectory"/> (emptied
    /// first), with the game code's when it is not obfuscated (renamed code has no symbols that match it).
    /// </summary>
    /// <returns>The number of symbol files collected.</returns>
    public static int Collect(string packageDirectory, string symbolsDirectory, string? scriptsOutput, bool scriptsObfuscated)
    {
        if (Directory.Exists(symbolsDirectory))
        {
            Directory.Delete(symbolsDirectory, recursive: true);
        }

        Directory.CreateDirectory(symbolsDirectory);
        foreach (var pdb in Directory.EnumerateFiles(packageDirectory, "*.pdb", SearchOption.AllDirectories).ToList())
        {
            File.Move(pdb, Path.Combine(symbolsDirectory, Path.GetFileName(pdb)), overwrite: true);
        }

        if (scriptsOutput is not null && !scriptsObfuscated && Directory.Exists(scriptsOutput))
        {
            foreach (var pdb in Directory.EnumerateFiles(scriptsOutput, "*.pdb"))
            {
                File.Copy(pdb, Path.Combine(symbolsDirectory, Path.GetFileName(pdb)), overwrite: true);
            }
        }

        return Directory.GetFiles(symbolsDirectory).Length;
    }

    /// <summary>Uploads the collected symbols; problems are warnings (the game is built; the symbols stay on disk to upload again).</summary>
    public static async Task<BuildDiagnostic?> UploadAsync(CrashReportingSettings settings, string symbolsDirectory, HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.UploadsSymbols)
        {
            return null;
        }

        if (Environment.GetEnvironmentVariable(TokenVariable) is not { Length: > 0 } token)
        {
            return BuildDiagnostic.Warning("MNVB411", $"Symbols not uploaded to Sentry: set {TokenVariable}. They are in {symbolsDirectory}.");
        }

        using var zip = new MemoryStream();
        ZipFile.CreateFromDirectory(symbolsDirectory, zip, CompressionLevel.Optimal, includeBaseDirectory: false);
        using var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = UploadTimeout;
        using var request = new HttpRequestMessage(HttpMethod.Post, UploadUrl(settings));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var file = new ByteArrayContent(zip.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Content = new MultipartFormDataContent { { file, "file", "symbols.zip" } };
        try
        {
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? null
                : BuildDiagnostic.Warning("MNVB412", $"Symbols not uploaded to Sentry: {(int)response.StatusCode} {response.ReasonPhrase}. They are in {symbolsDirectory}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return BuildDiagnostic.Warning("MNVB412", $"Symbols not uploaded to Sentry: {ex.Message}. They are in {symbolsDirectory}.");
        }
    }

    /// <summary>The MSBuild properties that stamp <paramref name="target"/> into a game host (see GameHost/Sentry.props).</summary>
    public static IEnumerable<string> HostProperties(CrashReporting.SentryTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return [$"-p:MnvtSentryDsn={target.Dsn}", $"-p:MnvtSentryRelease={target.Release}", $"-p:MnvtSentryEnvironment={target.Environment}"];
    }

    /// <summary>Sentry's debug information file endpoint of the project.</summary>
    public static Uri UploadUrl(CrashReportingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new Uri(settings.SentryUrl, $"api/0/projects/{Uri.EscapeDataString(settings.SentryOrg!)}/{Uri.EscapeDataString(settings.SentryProject!)}/files/dsyms/");
    }
}

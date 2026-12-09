// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.IO.Compression;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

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
            return BuildDiagnostic.Warning("BRLB411", $"Symbols not uploaded to Sentry: set {TokenVariable}. They are in {symbolsDirectory}.");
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
                : BuildDiagnostic.Warning("BRLB412", $"Symbols not uploaded to Sentry: {(int)response.StatusCode} {response.ReasonPhrase}. They are in {symbolsDirectory}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return BuildDiagnostic.Warning("BRLB412", $"Symbols not uploaded to Sentry: {ex.Message}. They are in {symbolsDirectory}.");
        }
    }

    /// <summary>The obfuscation map's name among the release's files, which the game's crash relay downloads.</summary>
    public const string MapFileName = "mapping.json";

    /// <summary>
    /// Uploads an obfuscated build's map as a file of its Sentry release (made if missing), for a relay that turns the
    /// names of its crashes back (CrashReporting.SentryEnvelope). Problems are warnings, as for the symbols.
    /// </summary>
    public static async Task<BuildDiagnostic?> UploadMapAsync(CrashReportingSettings settings, string release, string mapPath, HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.UploadsSymbols)
        {
            return null;
        }

        if (Environment.GetEnvironmentVariable(TokenVariable) is not { Length: > 0 } token)
        {
            return BuildDiagnostic.Warning("BRLB411", $"Obfuscation map not uploaded to Sentry: set {TokenVariable}. It is {mapPath}.");
        }

        using var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.Timeout = UploadTimeout;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var releases = new Uri(settings.SentryUrl, $"api/0/organizations/{Uri.EscapeDataString(settings.SentryOrg!)}/releases/");
        try
        {
            using var made = await client.PostAsync(releases, JsonContent.Create(new { version = release, projects = new[] { settings.SentryProject } }), cancellationToken).ConfigureAwait(false);
            if (!made.IsSuccessStatusCode)
            {
                return BuildDiagnostic.Warning("BRLB412", $"Obfuscation map not uploaded to Sentry: release {(int)made.StatusCode} {made.ReasonPhrase}. It is {mapPath}.");
            }

            var file = new ByteArrayContent(await File.ReadAllBytesAsync(mapPath, cancellationToken).ConfigureAwait(false));
            file.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var form = new MultipartFormDataContent { { file, "file", MapFileName }, { new StringContent(MapFileName), "name" } };
            using var sent = await client.PostAsync(new Uri(releases, $"{Uri.EscapeDataString(release)}/files/"), form, cancellationToken).ConfigureAwait(false);
            return sent.IsSuccessStatusCode || sent.StatusCode == System.Net.HttpStatusCode.Conflict // the same build, uploaded before
                ? null
                : BuildDiagnostic.Warning("BRLB412", $"Obfuscation map not uploaded to Sentry: {(int)sent.StatusCode} {sent.ReasonPhrase}. It is {mapPath}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return BuildDiagnostic.Warning("BRLB412", $"Obfuscation map not uploaded to Sentry: {ex.Message}. It is {mapPath}.");
        }
    }

    /// <summary>The MSBuild properties that stamp <paramref name="target"/> into a game host (see GameHost/Sentry.props).</summary>
    public static IEnumerable<string> HostProperties(CrashReporting.SentryTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return [$"-p:BrlsSentryDsn={target.Dsn}", $"-p:BrlsSentryRelease={target.Release}", $"-p:BrlsSentryEnvironment={target.Environment}"];
    }

    /// <summary>Sentry's debug information file endpoint of the project.</summary>
    public static Uri UploadUrl(CrashReportingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new Uri(settings.SentryUrl, $"api/0/projects/{Uri.EscapeDataString(settings.SentryOrg!)}/{Uri.EscapeDataString(settings.SentryProject!)}/files/dsyms/");
    }
}

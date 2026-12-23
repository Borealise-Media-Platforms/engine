// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.InteropServices.JavaScript;
using Borealise.Engine.IO.Packages;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.WebHost;

/// <summary>
/// Downloads the game's data (manifest, its signature, the packages) from <see cref="Folder"/> next to the page into
/// the in-memory file system, where the engine reads it as from a disk.
/// </summary>
/// <remarks>
/// .NET in the browser has no ECDSA, so the manifest's signature is verified by the browser (Web Crypto); the manifest
/// lists each package's header hash, which covers every chunk's hash, so the packages are verified through it, as on
/// the desktop. Packages are not encrypted: in a browser the key would ship in the page for anyone to read.
/// </remarks>
internal static partial class WebContent
{
    /// <summary><c>&lt;Game&gt;_Data/</c> as brls build names it (assembly metadata), or <c>Data/</c>.</summary>
    public static string Folder { get; } = (typeof(WebContent).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "Borealise.Engine.DataFolder")?.Value ?? "Data") + "/";

    public const string Directory = "/game/Data";

    /// <exception cref="InvalidDataException">The manifest is unsigned or its signature does not verify.</exception>
    /// <exception cref="HttpRequestException">A file could not be downloaded.</exception>
    public static async Task<GamePackage> DownloadAsync(HttpClient http, PackageVerificationKey signer)
    {
        await JSHost.ImportAsync("brls-host", HostScript.Url).ConfigureAwait(true);
        System.IO.Directory.CreateDirectory(Directory);
        var manifest = await http.GetByteArrayAsync(Folder + GamePackage.ManifestFile).ConfigureAwait(true);
        var signature = (await http.GetStringAsync(Folder + GamePackage.SignatureFile).ConfigureAwait(true)).Trim();
        if (!await Verify(signer.ToBase64(), Convert.ToBase64String(manifest), signature).ConfigureAwait(true))
        {
            throw new InvalidDataException($"The build manifest's signature ({GamePackage.SignatureFile}) does not match: the game files were modified.");
        }

        File.WriteAllBytes(Path.Combine(Directory, GamePackage.ManifestFile), manifest); // the in-memory file system: no I/O to wait for
        var package = GamePackage.Load(Directory); // verified above
        var files = package.PackageFiles.ToList();
        for (var i = 0; i < files.Count; i++)
        {
            // Names were checked by Load: plain package file names, no paths.
            var (file, before) = (files[i], (float)i);
            var bytes = await DownloadAsync(http, Folder + file, part => ShowProgress(0.5f + (0.5f * (before + part) / files.Count))).ConfigureAwait(true);
            File.WriteAllBytes(Path.Combine(Directory, file), bytes); // the in-memory file system: no I/O to wait for
        }

        return package;
    }

    /// <summary>One file, saying how much of it is here (0 to 1) as it comes: the largest takes most of the wait on a phone.</summary>
    private static async Task<byte[]> DownloadAsync(HttpClient http, string address, Action<float> progress)
    {
        using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(true);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(true);
        var length = response.Content.Headers.ContentLength ?? 0;
        using var bytes = new MemoryStream((int)Math.Clamp(length, 0, int.MaxValue));
        var buffer = new byte[256 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer).ConfigureAwait(true)) > 0)
        {
            bytes.Write(buffer, 0, read);
            progress(length > 0 ? Math.Min(1f, (float)bytes.Length / length) : 0f); // compressed on the way: the length may be the packed one
        }

        progress(1f);
        return bytes.ToArray();
    }

    /// <summary>The page's bar (web/src/main.ts); the runtime's own files are its first half.</summary>
    [JSImport("globalThis.brlsProgress")]
    private static partial void ShowProgress(float part);

    /// <summary>ECDSA P-256 / SHA-256 with a 64-byte r||s signature, as <see cref="PackageVerificationKey.VerifyDetached"/>; false for a malformed signature.</summary>
    [JSImport("host.verify", "brls-host")]
    private static partial Task<bool> Verify(string spkiBase64, string dataBase64, string signatureBase64);
}

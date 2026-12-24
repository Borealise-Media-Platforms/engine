// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.InteropServices.JavaScript;
using Microsoft.Extensions.Logging;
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

    private static readonly TimeSpan DeferredLook = TimeSpan.FromSeconds(1);

    /// <summary>How many looks in a row something must want the music, with sound on, before it is downloaded.</summary>
    private const int DeferredAfterLooks = 6;

    /// <exception cref="InvalidDataException">The manifest is unsigned or its signature does not verify.</exception>
    /// <exception cref="JSException">A file could not be downloaded.</exception>
    public static async Task<GamePackage> DownloadAsync(PackageVerificationKey signer)
    {
        await JSHost.ImportAsync("brls-host", HostScript.Url).ConfigureAwait(true);
        System.IO.Directory.CreateDirectory(Directory);
        var manifest = await FetchAsync(GamePackage.ManifestFile).ConfigureAwait(true);
        var signature = System.Text.Encoding.UTF8.GetString(await FetchAsync(GamePackage.SignatureFile).ConfigureAwait(true)).Trim();
        if (!await Verify(signer.ToBase64(), Convert.ToBase64String(manifest), signature).ConfigureAwait(true))
        {
            throw new InvalidDataException($"The build manifest's signature ({GamePackage.SignatureFile}) does not match: the game files were modified.");
        }

        File.WriteAllBytes(Path.Combine(Directory, GamePackage.ManifestFile), manifest); // the in-memory file system: no I/O to wait for
        var package = GamePackage.Load(Directory); // verified above; file names were checked by it: plain package names, no paths
        foreach (var listed in package.Packages.Where(p => p.Kind != ContentPackageKinds.Deferred))
        {
            await SaveAsync(listed.File).ConfigureAwait(true);
        }

        return package;
    }

    /// <summary>
    /// Downloads the packages the game started without, once something has wanted them for a while with the sound on. A
    /// visitor who goes straight from the start screen into a room never pays for its music, which a browser would not
    /// have played before the first touch anyway. Ends when nothing is left, or with <paramref name="content"/>'s game.
    /// </summary>
    public static async Task DownloadDeferredAsync(GameContent content, ILogger logger, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(content);
        var looks = 0;
        while (content.Deferred.Count > 0 && !stop.IsCancellationRequested)
        {
            await Task.Delay(DeferredLook, CancellationToken.None).ConfigureAwait(true);
            looks = content.TakeDeferredWanted() && AudioRunning() ? looks + 1 : 0;
            if (looks < DeferredAfterLooks)
            {
                continue;
            }

            foreach (var listed in content.Deferred.ToList())
            {
                try
                {
                    await SaveAsync(listed.File).ConfigureAwait(true);
                    if (stop.IsCancellationRequested)
                    {
                        return;
                    }

                    content.MountDeferred(listed);
                }
                catch (Exception ex) when (ex is JSException or IOException)
                {
                    HostLog.DeferredFailed(logger, ex, listed.File);
                    return; // the game goes on without its music
                }
            }
        }
    }

    private static async Task SaveAsync(string file) =>
        File.WriteAllBytes(Path.Combine(Directory, file), await FetchAsync(file).ConfigureAwait(true)); // the in-memory file system: no I/O to wait for

    /// <summary>One file, whole: the page downloads it (web/src/host/content.ts), most of them since before .NET ran.</summary>
    private static async Task<byte[]> FetchAsync(string file)
    {
        var bytes = new byte[await Fetch(Folder + file).ConfigureAwait(true)];
        Take(Folder + file, bytes);
        return bytes;
    }

    [JSImport("host.contentFetch", "brls-host")]
    private static partial Task<int> Fetch(string address);

    [JSImport("host.contentTake", "brls-host")]
    private static partial void Take(string address, [JSMarshalAs<JSType.MemoryView>] Span<byte> bytes);

    [JSImport("host.audioRunning", "brls-host")]
    private static partial bool AudioRunning();

    /// <summary>ECDSA P-256 / SHA-256 with a 64-byte r||s signature, as <see cref="PackageVerificationKey.VerifyDetached"/>; false for a malformed signature.</summary>
    [JSImport("host.verify", "brls-host")]
    private static partial Task<bool> Verify(string spkiBase64, string dataBase64, string signatureBase64);
}

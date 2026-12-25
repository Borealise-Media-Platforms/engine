// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using System.Text;

namespace Borealise.Engine.Galaxy.Transport;

/// <summary>
/// The files of a web build, given out by the same port its players connect to (<see cref="WebSocketServerTransport.Files"/>): one address
/// to share, and nothing else to set up. Only what is in the folder, only reading. For many visitors put a real web server in front.
/// </summary>
public sealed class WebFiles(string folder)
{
    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8", [".js"] = "text/javascript", [".mjs"] = "text/javascript", [".css"] = "text/css", [".json"] = "application/json",
        [".wasm"] = "application/wasm", [".svg"] = "image/svg+xml", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".webp"] = "image/webp", [".ico"] = "image/x-icon",
        [".webmanifest"] = "application/manifest+json", [".txt"] = "text/plain; charset=utf-8",
    };

    private readonly string _folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;

    /// <summary>The file a request asks for; null when there is none.</summary>
    /// <param name="target">As it stands in the request: <c>/art/a%20b.png?x=1</c>.</param>
    public string? Find(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var path = Uri.UnescapeDataString(target.Split('?', '#')[0]).TrimStart('/');
        if (path.Contains('\0', StringComparison.Ordinal) || path.Contains('\\', StringComparison.Ordinal))
        {
            return null;
        }

        var file = Path.GetFullPath(Path.Combine(_folder, path.Length == 0 || path.EndsWith('/') ? path + "index.html" : path));
        // nothing beside the folder, and nothing hidden in it
        return file.StartsWith(_folder, StringComparison.Ordinal) && !file[_folder.Length..].Split(Path.DirectorySeparatorChar).Any(p => p.StartsWith('.')) && File.Exists(file) ? file : null;
    }

    internal async Task AnswerAsync(Stream stream, string target, bool brotli, CancellationToken cancellation)
    {
        if (Find(target) is not { } file)
        {
            await stream.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), cancellation).ConfigureAwait(false);
            return;
        }

        var packed = brotli && File.Exists(file + ".br");
        await using var body = new FileStream(packed ? file + ".br" : file, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        var head = new StringBuilder("HTTP/1.1 200 OK\r\n").Append(CultureInfo.InvariantCulture, $"Content-Length: {body.Length}\r\n")
            .Append(CultureInfo.InvariantCulture, $"Content-Type: {Types.GetValueOrDefault(Path.GetExtension(file), "application/octet-stream")}\r\n")
            .Append(packed ? "Content-Encoding: br\r\n" : "")
            .Append("Vary: Accept-Encoding\r\nCache-Control: no-cache\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), cancellation).ConfigureAwait(false);
        await body.CopyToAsync(stream, cancellation).ConfigureAwait(false);
    }
}

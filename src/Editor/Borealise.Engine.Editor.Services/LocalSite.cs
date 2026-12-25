// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Net;
using System.Net.Sockets;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// A small web server for one folder on this computer only, to try a browser build: a page opened as a file may not load its
/// parts. It ends with the editor.
/// </summary>
public sealed class LocalSite : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _folder;

    private LocalSite(HttpListener listener, string folder, Uri address) => (_listener, _folder, Address) = (listener, folder, address);

    public Uri Address { get; }

    /// <exception cref="HttpListenerException">No port could be opened.</exception>
    public static LocalSite Start(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        for (var attempt = 0; ; attempt++)
        {
            var address = new Uri($"http://localhost:{FreePort()}/");
            var listener = new HttpListener();
            listener.Prefixes.Add(address.AbsoluteUri);
            try
            {
                listener.Start();
            }
            catch (HttpListenerException) when (attempt < 4)
            {
                listener.Close(); // somebody took the port in between
                continue;
            }

            var site = new LocalSite(listener, Path.GetFullPath(folder) + Path.DirectorySeparatorChar, address);
            _ = Task.Run(site.ServeAsync);
            return site;
        }
    }

    /// <summary>The file for a request's path, or null: nothing outside the folder, nothing that is not there.</summary>
    public static string? Resolve(string folder, string path)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(path);
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var relative = Uri.UnescapeDataString(path).TrimStart('/');
        if (relative.Contains('\0', StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return null;
        }

        var file = Path.GetFullPath(Path.Combine(root, relative.Length == 0 || relative.EndsWith('/') ? relative + "index.html" : relative));
        return file.StartsWith(root, StringComparison.Ordinal) && File.Exists(file) ? file : null;
    }

    public static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "text/javascript",
        ".wasm" => "application/wasm", // browsers compile it while it loads only under this name
        ".json" => "application/json",
        ".css" => "text/css",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".ico" => "image/x-icon",
        _ => "application/octet-stream",
    };

    public void Dispose() => _listener.Close();

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return; // closed
            }

            _ = Task.Run(() => AnswerAsync(context));
        }
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        try
        {
            using var response = context.Response;
            response.Headers["Cache-Control"] = "no-cache"; // the next build is at the same address
            if (context.Request.HttpMethod is not ("GET" or "HEAD") || Resolve(_folder, context.Request.Url!.AbsolutePath) is not { } file)
            {
                response.StatusCode = (int)HttpStatusCode.NotFound;
                return;
            }

            await using var content = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            (response.ContentType, response.ContentLength64) = (ContentType(file), content.Length);
            if (context.Request.HttpMethod == "GET")
            {
                await content.CopyToAsync(response.OutputStream).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException or UnauthorizedAccessException)
        {
            // The browser left, or the editor is closing: there is nobody to answer.
        }
    }
}

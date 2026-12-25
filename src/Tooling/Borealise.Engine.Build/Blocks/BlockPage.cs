// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Net;
using System.Net.Sockets;
using System.Text;
using Borealise.Engine.Runtime;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build.Blocks;

/// <summary>
/// The Blocks page: a small web server for this computer only, whose page puts programs together of blocks and writes them into the
/// project's <c>Scripts/Blocks</c>. The editor opens it, and <c>brls blocks</c> without an editor.
/// </summary>
public sealed class BlockPage : IDisposable
{
    private const string Header = "X-Borealise-Blocks";
    private const int MaxFile = 8 * 1024 * 1024;

    private readonly HttpListener _listener;
    private readonly GameProject _project;
    private readonly Lock _files = new();

    private BlockPage(HttpListener listener, GameProject project, Uri address) => (_listener, _project, Address) = (listener, project, address);

    public Uri Address { get; }

    /// <summary>Where an object's blocks are changed.</summary>
    public Uri Of(string? name) => name is null ? Address : new Uri(Address, "#" + Uri.EscapeDataString(name));

    /// <summary>A script was written, by its path.</summary>
    public event Action<string>? Written;

    public static string Folder(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var scripts = project.Scripts?.Project is { Length: > 0 } file ? Path.GetDirectoryName(project.ResolveProjectFile(file))! : project.ResolveProjectFile("Scripts");
        return Path.Combine(scripts, "Blocks");
    }

    /// <summary>The objects made of blocks.</summary>
    public static IReadOnlyList<string> Names(GameProject project) => Directory.Exists(Folder(project))
        ? [.. Directory.EnumerateFiles(Folder(project), "*.blocks.json").Select(f => Path.GetFileName(f)[..^".blocks.json".Length]).Order(StringComparer.OrdinalIgnoreCase)] : [];

    /// <exception cref="HttpListenerException">No port could be opened.</exception>
    public static BlockPage Start(GameProject project, int port = 0)
    {
        ArgumentNullException.ThrowIfNull(project);
        for (var attempt = 0; ; attempt++)
        {
            var address = new Uri($"http://localhost:{(port > 0 ? port : FreePort())}/");
            var listener = new HttpListener();
            listener.Prefixes.Add(address.AbsoluteUri);
            try
            {
                listener.Start();
            }
            catch (HttpListenerException) when (attempt < 4 && port == 0)
            {
                listener.Close(); // somebody took the port in between
                continue;
            }

            var page = new BlockPage(listener, project, address);
            _ = Task.Run(page.ServeAsync);
            return page;
        }
    }

    public void Dispose() => _listener.Close();

    /// <summary>One of the page's own files.</summary>
    internal static string Text(string name)
    {
        using var stream = Resource(name) ?? throw new InvalidOperationException($"The engine was built without {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static Stream? Resource(string name) => typeof(BlockPage).Assembly.GetManifestResourceStream("blocks/" + name);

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
            var (request, path) = (context.Request, context.Request.Url!.AbsolutePath);
            response.Headers["Cache-Control"] = "no-cache";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            if (!path.StartsWith("/api/", StringComparison.Ordinal))
            {
                await using var file = Resource(path == "/" ? "index.html" : path.TrimStart('/'));
                (response.StatusCode, response.ContentType) = (file is null ? 404 : 200, Type(path));
                if (file is not null)
                {
                    await file.CopyToAsync(response.OutputStream).ConfigureAwait(false);
                }

                return;
            }

            // Other sites cannot send the header, and a name that leads here from outside is not localhost.
            if (request.Headers[Header] is null || !request.UserHostName.StartsWith("localhost:", StringComparison.Ordinal) || request.ContentLength64 > MaxFile)
            {
                response.StatusCode = 403;
                return;
            }

            using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
            var body = await reader.ReadToEndAsync().ConfigureAwait(false);
            JToken? answer;
            lock (_files)
            {
                answer = Answer(request.HttpMethod, path["/api/".Length..], request.QueryString["name"] ?? "", body);
            }

            (response.StatusCode, response.ContentType) = (answer is null ? 404 : 200, "application/json");
            if (answer is not null)
            {
                await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(answer.ToString(Formatting.None))).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // The browser left, the page is closing, or the disk said no: the page tells that it was not saved.
        }
    }

    private static string Type(string path) => Path.GetExtension(path) switch { ".js" => "text/javascript", ".css" => "text/css", ".json" => "application/json", ".svg" => "image/svg+xml", ".png" => "image/png", ".gif" => "image/gif", ".cur" => "image/x-icon", _ => "text/html; charset=utf-8" };

    /// <summary>What the page asks (<c>/api/project</c>, <c>/api/file</c>); null: there is no such thing.</summary>
    public JToken? Answer(string method, string what, string name, string body)
    {
        if (what == "project")
        {
            return Project();
        }

        if (what != "file" || !BlockCompiler.ValidName().IsMatch(name))
        {
            return null;
        }

        var (blocks, script) = (Path.Combine(Folder(_project), name + ".blocks.json"), Path.Combine(Folder(_project), name + ".cs"));
        switch (method)
        {
            case "GET": return File.Exists(blocks) ? new JObject { ["blocks"] = new JRaw(File.ReadAllText(blocks)), ["code"] = File.Exists(script) ? File.ReadAllText(script) : "" } : null;
            case "DELETE":
                File.Delete(blocks);
                File.Delete(script);
                Written?.Invoke(script);
                return new JObject();
            case "PUT":
                if (!File.Exists(blocks) && File.Exists(script))
                {
                    return new JObject { ["problems"] = new JArray(new JObject { ["what"] = $"There is a script {name}.cs already that is not made of blocks." }) };
                }

                if (_project.Scripts?.Project is null)
                {
                    EditorPackageImporter.CreateScriptsProject(_project, EngineLocation.FindRoot());
                }

                Directory.CreateDirectory(Folder(_project));
                var code = BlockCompiler.Compile(name, body, Own(), out var problems);
                Keep(blocks, body);
                if (code is not null)
                {
                    Keep(Path.Combine(Folder(_project), "BlockObject.cs"), BlockCompiler.Base);
                    if (Keep(script, code))
                    {
                        Written?.Invoke(script);
                    }
                }

                return new JObject { ["code"] = code, ["problems"] = JArray.FromObject(problems.Select(p => new { block = p.Block, what = p.What })) };
            default: return null;
        }
    }

    /// <summary>Compiles every object of the project again: after the engine or the game's own blocks changed.</summary>
    public static IReadOnlyList<(string Name, BlockProblem Problem)> CompileAll(GameProject project)
    {
        var wrong = new List<(string, BlockProblem)>();
        using var page = new BlockPage(new HttpListener(), project, new Uri("http://localhost/"));
        foreach (var name in Names(project))
        {
            _ = page.Answer("PUT", "file", name, File.ReadAllText(Path.Combine(Folder(project), name + ".blocks.json"))) is JObject answer
                && answer["problems"] is JArray { Count: > 0 } problems
                && AddAll(problems.Select(p => (name, new BlockProblem(p.Value<string>("block"), p.Value<string>("what")!))));
        }

        return wrong;

        bool AddAll(IEnumerable<(string, BlockProblem)> all)
        {
            wrong.AddRange(all);
            return true;
        }
    }

    private static bool Keep(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return false;
        }

        var next = path + ".new";
        File.WriteAllText(next, text, new UTF8Encoding(false));
        File.Move(next, path, overwrite: true); // whole or not at all
        return true;
    }

    private IReadOnlyList<JObject> Own()
    {
        var scripts = Path.GetDirectoryName(Folder(_project))!;
        return !Directory.Exists(scripts) ? [] : BlockCompiler.OwnBlocks(Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(scripts, f).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or "Blocks")).Order(StringComparer.Ordinal).Select(File.ReadAllText));
    }

    private JObject Project()
    {
        var assets = new JObject();
        foreach (var (kind, extensions) in new[] { ("Prefab", new[] { ".brlsprefab" }), ("Audio", [".wav", ".ogg", ".mp3"]), ("Scene", [".brls"]), ("Texture", [".png", ".jpg"]), ("Animation", [".brlsanim"]) })
        {
            assets[kind] = new JArray(Directory.EnumerateFiles(_project.AssetsDirectory, "*", SearchOption.AllDirectories).Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(f => (Id: Id(f + ".meta"), Name: Path.GetFileNameWithoutExtension(f))).Where(a => a.Id is not null).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Select(a => new JArray(a.Name, a.Id!)));
        }

        var things = Directory.EnumerateFiles(_project.AssetsDirectory, "*.brls*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".brls" or ".brlsprefab").SelectMany(ObjectNames).Select(Plain)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase);
        return new JObject { ["name"] = _project.Name, ["files"] = new JArray(Names(_project)), ["things"] = new JArray(things), ["assets"] = assets, ["table"] = new JArray(BlockCompiler.Table.Concat(Own()).ToArray<object>()) };
    }

    private static string? Id(string meta)
    {
        try
        {
            return File.Exists(meta) ? JObject.Parse(File.ReadAllText(meta)).Value<string>("guid") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IEnumerable<string> ObjectNames(string file)
    {
        try
        {
            return [.. JObject.Parse(File.ReadAllText(file)).Descendants().OfType<JProperty>().Where(p => p.Name == "name" && p.Parent?["components"] is not null && p.Value.Type == JTokenType.String).Select(p => p.Value.Value<string>()!)];
        }
        catch (JsonException)
        {
            return []; // half written by the editor: next time
        }
    }

    // "Coin 12" and "Coin (3)" are coins.
    private static string Plain(string name) => name.LastIndexOf(' ') is > 0 and var at && name[(at + 1)..].All(c => char.IsDigit(c) || c is '(' or ')') ? name[..at] : name;
}

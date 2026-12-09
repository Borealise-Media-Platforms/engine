// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Security.Cryptography;
using System.Text;

namespace Borealise.Engine.BuildServer;

/// <summary>
/// The server's HTTP API. <c>POST /webhook/github</c> takes GitHub's push events (signed with the webhook secret);
/// the rest needs <c>Authorization: Bearer &lt;admin key&gt;</c>: <c>GET /builds</c>, <c>GET /builds/{id}</c>,
/// <c>GET /builds/{id}/log</c>, <c>GET /builds/{id}/packages/{profile}.zip</c> and <c>POST /builds?ref=</c> to start
/// one by hand. <c>GET /health</c> is open.
/// </summary>
public static class BuildEndpoints
{
    private const int MaxPayload = 5 * 1024 * 1024;

    public static void Map(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet("/health", () => Results.Text("ok"));
        app.MapPost("/webhook/github", Webhook);
        var admin = app.MapGroup("/builds").AddEndpointFilter(async (context, next) =>
            Authorized(context.HttpContext) ? await next(context).ConfigureAwait(false) : Results.Unauthorized());
        admin.MapGet("", (BuildStore store) => Results.Json(store.All().Select(j => new { j.Id, j.Trigger, j.Ref, j.Reason, State = j.State.ToString(), j.QueuedAt, j.FinishedAt })));
        admin.MapGet("/{id}", (string id, BuildStore store) => store.Find(id) is { } job ? Results.Json(job) : Results.NotFound());
        admin.MapGet("/{id}/log", (string id, BuildStore store) =>
            store.Find(id) is not null && File.Exists(Path.Combine(store.Folder(id), "log.txt"))
                ? Results.File(Path.Combine(store.Folder(id), "log.txt"), "text/plain; charset=utf-8")
                : Results.NotFound());
        admin.MapGet("/{id}/packages/{profile}.zip", (string id, string profile, BuildStore store) =>
            store.Find(id)?.Profiles.FirstOrDefault(p => p.Profile == profile)?.Package is { } package
                ? Results.File(Path.Combine(store.Folder(id), package), "application/zip", package)
                : Results.NotFound());
        admin.MapPost("", (string? @ref, BuildServerOptions options, BuildWorker queue, TimeProvider time) =>
            @ref is { Length: > 0 and <= 200 } && BuildPlanner.Manual(options, @ref, time.GetUtcNow()) is { } job
                ? Enqueued(queue, job)
                : Results.BadRequest("No trigger builds that ref."));
    }

    private static async Task<IResult> Webhook(HttpContext context, BuildServerOptions options, BuildWorker queue, TimeProvider time)
    {
        if (context.Request.ContentLength is > MaxPayload)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        using var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body, context.RequestAborted).ConfigureAwait(false);
        if (body.Length > MaxPayload)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        if (!GitHubWebhook.Verify(body.GetBuffer().AsSpan(0, (int)body.Length), context.Request.Headers["X-Hub-Signature-256"], options.WebhookSecret))
        {
            return Results.Unauthorized();
        }

        var push = context.Request.Headers["X-GitHub-Event"] == "push" ? GitHubWebhook.Push(body.GetBuffer().AsSpan(0, (int)body.Length)) : null;
        return push is not null && BuildPlanner.Plan(options, push, time.GetUtcNow()) is { } job
            ? Enqueued(queue, job)
            : Results.Ok("Nothing to build."); // a ping, a deleted ref, or a ref no trigger builds
    }

    private static IResult Enqueued(BuildWorker queue, BuildJob job)
    {
        queue.Enqueue(job);
        return Results.Accepted($"/builds/{job.Id}", new { job.Id, job.Trigger, job.Ref });
    }

    private static bool Authorized(HttpContext context)
    {
        var key = context.RequestServices.GetRequiredService<BuildServerOptions>().AdminKey;
        var header = context.Request.Headers.Authorization.ToString();
        return key.Length > 0 && header.StartsWith("Bearer ", StringComparison.Ordinal)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header[7..]), Encoding.UTF8.GetBytes(key));
    }
}

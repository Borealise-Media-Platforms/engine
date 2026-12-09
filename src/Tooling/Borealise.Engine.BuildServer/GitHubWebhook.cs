// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Borealise.Engine.BuildServer;

/// <summary>A push GitHub reported: the repository, the ref and the commit it now points at.</summary>
public sealed record PushEvent(string Repository, string Ref, string Commit, string? Pusher);

/// <summary>GitHub's webhook deliveries: their signature (HMAC-SHA256 of the body with the secret) and push events.</summary>
public static class GitHubWebhook
{
    /// <summary>True when <paramref name="signature"/> (<c>X-Hub-Signature-256</c>) signs <paramref name="body"/> with <paramref name="secret"/>.</summary>
    public static bool Verify(ReadOnlySpan<byte> body, string? signature, string secret)
    {
        if (string.IsNullOrEmpty(secret) || signature is null || !signature.StartsWith("sha256=", StringComparison.Ordinal))
        {
            return false;
        }

        byte[] given;
        try
        {
            given = Convert.FromHexString(signature.AsSpan(7));
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body), given);
    }

    /// <summary>The push in a <c>push</c> event's payload; null for a deleted ref or a payload that is not one.</summary>
    public static PushEvent? Push(ReadOnlySpan<byte> payload)
    {
        try
        {
            using var json = JsonDocument.Parse(payload.ToArray());
            var root = json.RootElement;
            if (root.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True)
            {
                return null;
            }

            var repository = root.GetProperty("repository").GetProperty("full_name").GetString();
            var reference = root.GetProperty("ref").GetString();
            var commit = root.GetProperty("after").GetString();
            var pusher = root.TryGetProperty("pusher", out var p) && p.TryGetProperty("name", out var n) ? n.GetString() : null;
            return repository is { Length: > 0 } && reference is { Length: > 0 } && commit is { Length: 40 } && commit.All(char.IsAsciiHexDigit)
                ? new PushEvent(repository, reference, commit, pusher)
                : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }
}

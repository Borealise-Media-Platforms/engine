// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Borealise.Engine.CrashReporting;

/// <summary>
/// A Sentry envelope (the SDK's upload: a header line, then items, each a header line and a payload) with the names of
/// an obfuscated build turned back (<see cref="ObfuscationMap"/>): exception types and stack frames of its events. For
/// a relay in front of Sentry, such as a game's backend, which knows the map of each release. The game's SDK reports
/// frames as type (<c>module</c>) and method name (<c>function</c>), see SentryReporting.
/// </summary>
public static class SentryEnvelope
{
    /// <summary>The release of the envelope's first event, or null when it carries none.</summary>
    /// <exception cref="FormatException">Not an envelope.</exception>
    public static string? Release(ReadOnlySpan<byte> envelope)
    {
        foreach (var (header, payload) in Items(envelope, out _))
        {
            if (IsEvent(header))
            {
                return Json(payload) is JsonObject @event ? Text(@event, "release") : null;
            }
        }

        return null;
    }

    /// <summary>The envelope with its events' names turned back; other items are kept byte for byte.</summary>
    /// <exception cref="FormatException">Not an envelope.</exception>
    public static byte[] Deobfuscate(ReadOnlySpan<byte> envelope, ObfuscationMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var items = Items(envelope, out var envelopeHeader);
        using var output = new MemoryStream(envelope.Length);
        output.Write(envelopeHeader);
        output.WriteByte((byte)'\n');
        foreach (var (header, original) in items)
        {
            var payload = original;
            if (IsEvent(header) && Json(original) is JsonObject @event)
            {
                Rename(@event, map);
                payload = Encoding.UTF8.GetBytes(@event.ToJsonString());
            }

            header["length"] = payload.Length;
            output.Write(Encoding.UTF8.GetBytes(header.ToJsonString()));
            output.WriteByte((byte)'\n');
            output.Write(payload);
            output.WriteByte((byte)'\n');
        }

        return output.ToArray();
    }

    private static void Rename(JsonObject @event, ObfuscationMap map)
    {
        foreach (var exception in (@event["exception"]?["values"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (Text(exception, "type") is { } type && map.Type(type) is { } original)
            {
                exception["type"] = original;
            }

            foreach (var frame in (exception["stacktrace"]?["frames"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (Text(frame, "module") is not { } module)
                {
                    continue;
                }

                if (Text(frame, "function") is { } function)
                {
                    var name = function.Split('(')[0];
                    if (map.Member(module, name) is { } method)
                    {
                        frame["function"] = method + function[name.Length..];
                    }
                }

                if (map.Type(module) is { } declaring)
                {
                    frame["module"] = declaring;
                }
            }
        }
    }

    /// <summary>The payload as JSON; null when it is not (kept as it came: Sentry judges it).</summary>
    private static JsonNode? Json(byte[] payload)
    {
        try
        {
            return JsonNode.Parse(payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool IsEvent(JsonObject header) => Text(header, "type") is "event" or "transaction";

    private static List<(JsonObject Header, byte[] Payload)> Items(ReadOnlySpan<byte> envelope, out byte[] envelopeHeader)
    {
        var rest = envelope;
        envelopeHeader = Line(ref rest).ToArray();
        List<(JsonObject, byte[])> items = [];
        while (!rest.IsEmpty)
        {
            var line = Line(ref rest);
            if (line.IsEmpty)
            {
                continue;
            }

            JsonObject header;
            try
            {
                header = JsonNode.Parse(line) as JsonObject ?? throw new FormatException("An envelope item header is not an object.");
            }
            catch (JsonException ex)
            {
                throw new FormatException("An envelope item header is not JSON.", ex);
            }

            byte[] payload;
            if (header["length"] is JsonValue length && length.TryGetValue<int>(out var size))
            {
                if (size < 0 || size > rest.Length)
                {
                    throw new FormatException("An envelope item is shorter than its length.");
                }

                payload = rest[..size].ToArray();
                rest = rest[size..];
                if (!rest.IsEmpty && rest[0] == '\n')
                {
                    rest = rest[1..];
                }
            }
            else
            {
                payload = Line(ref rest).ToArray();
            }

            items.Add((header, payload));
        }

        return items;
    }

    private static ReadOnlySpan<byte> Line(ref ReadOnlySpan<byte> rest)
    {
        var end = rest.IndexOf((byte)'\n');
        var line = end < 0 ? rest : rest[..end];
        rest = end < 0 ? [] : rest[(end + 1)..];
        return line;
    }
}

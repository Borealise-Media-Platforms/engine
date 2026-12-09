// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Text.Json;

namespace Borealise.Engine.CrashReporting;

/// <summary>
/// The names an obfuscated build renamed, from its <c>ObfuscationReports/mapping.json</c>, looked up from the
/// renamed side as a crash shows them (<see cref="SentryEnvelope"/>). Types are full names, nested types joined with
/// <c>/</c> or <c>+</c> (reflection's), members are looked up within the type as it was renamed.
/// </summary>
public sealed class ObfuscationMap
{
    private readonly Dictionary<string, string> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Type, string Member), string> _members = [];

    /// <summary>The number of renamed types and members.</summary>
    public int Count => _types.Count + _members.Count;

    /// <summary>Reads a mapping.json (<c>{ "Entries": [{ "Kind", "Original", "Obfuscated" }] }</c>).</summary>
    /// <exception cref="JsonException">Not a mapping file.</exception>
    public static ObfuscationMap Load(Stream json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        var map = new ObfuscationMap();
        if (!document.RootElement.TryGetProperty("Entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Not an obfuscation map: no Entries.");
        }

        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.TryGetProperty("Original", out var o) && o.GetString() is { } original
                && entry.TryGetProperty("Obfuscated", out var r) && r.GetString() is { } renamed && original != renamed)
            {
                map.Add(entry.TryGetProperty("Kind", out var k) ? k.GetString() : null, original, renamed);
            }
        }

        return map;
    }

    /// <summary>Adds one renaming; <paramref name="kind"/> "Type", or a member kind with names as <c>Type::Member</c>.</summary>
    public void Add(string? kind, string original, string renamed)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(renamed);
        if (kind == "Type")
        {
            _types[renamed] = original;
        }
        else if (Split(original) is { } from && Split(renamed) is { } to)
        {
            _members.TryAdd((to.Type, to.Member), from.Member);
        }
    }

    /// <summary>The original full name of a renamed type (nesting kept as given), or null when it was not renamed.</summary>
    public string? Type(string renamed)
    {
        ArgumentNullException.ThrowIfNull(renamed);
        var plus = renamed.Contains('+', StringComparison.Ordinal);
        return _types.TryGetValue(plus ? renamed.Replace('+', '/') : renamed, out var original)
            ? plus ? original.Replace('/', '+') : original
            : null;
    }

    /// <summary>The original name of member <paramref name="renamed"/> of the renamed type <paramref name="renamedType"/>, or null.</summary>
    public string? Member(string renamedType, string renamed)
    {
        ArgumentNullException.ThrowIfNull(renamedType);
        ArgumentNullException.ThrowIfNull(renamed);
        return _members.GetValueOrDefault((renamedType.Replace('+', '/'), renamed));
    }

    private static (string Type, string Member)? Split(string name) =>
        name.LastIndexOf("::", StringComparison.Ordinal) is var at and > 0 ? (name[..at], name[(at + 2)..]) : null;
}

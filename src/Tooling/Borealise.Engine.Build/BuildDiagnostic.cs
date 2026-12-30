// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Build;

public enum BuildSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>
/// One problem found while validating, building or packaging a game. Codes: BRLB1xx project and profile, BRLB2xx
/// assets and content, BRLB3xx C# scripts, BRLB4xx packaging, BRLB5xx package validation.
/// </summary>
public sealed record BuildDiagnostic(BuildSeverity Severity, string Code, string Message, string? File = null, int Line = 0, int Column = 0)
{
    /// <summary>What to do about it, in a sentence; null when the message says it all.</summary>
    public string? Fix => Severity == BuildSeverity.Info ? null : BuildAdvice.For(Code, Message);

    public static BuildDiagnostic Error(string code, string message, string? file = null) => new(BuildSeverity.Error, code, message, file);

    public static BuildDiagnostic Warning(string code, string message, string? file = null) => new(BuildSeverity.Warning, code, message, file);

    public static BuildDiagnostic FromScript(ScriptDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return new(diagnostic.Severity == ScriptDiagnosticSeverity.Error ? BuildSeverity.Error : BuildSeverity.Warning, diagnostic.Code, diagnostic.Message, diagnostic.File, diagnostic.Line, diagnostic.Column);
    }

    /// <param name="file">The file the diagnostic belongs to; null when <see cref="SerializationDiagnostic.Path"/> is the file.</param>
    public static BuildDiagnostic FromSerialization(string code, SerializationDiagnostic diagnostic, string? file = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        var severity = diagnostic.Severity switch
        {
            DiagnosticSeverity.Error => BuildSeverity.Error,
            DiagnosticSeverity.Warning => BuildSeverity.Warning,
            _ => BuildSeverity.Info,
        };
        return file is null
            ? new(severity, code, diagnostic.Message, diagnostic.Path)
            : new(severity, code, diagnostic.Path.Length > 0 ? $"{diagnostic.Path}: {diagnostic.Message}" : diagnostic.Message, file);
    }

    public override string ToString()
    {
        var severity = Severity.ToString().ToLowerInvariant();
        var location = File is null ? "" : Line > 0 ? $"{File}({Line},{Column}): " : $"{File}: ";
        return $"{location}{severity} {Code}: {Message}{(Fix is { } fix ? $"\n  What to do: {fix}" : "")}";
    }
}

public static class BuildDiagnostics
{
    /// <summary>A failed <c>dotnet publish</c>: the first thing it calls an error is the message, all it said is below.</summary>
    public static BuildDiagnostic OfPublish(DotnetResult result)
    {
        var said = result.Output.Trim();
        var first = said.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains(": error ", StringComparison.Ordinal) || l.StartsWith("error ", StringComparison.Ordinal));
        return BuildDiagnostic.Error("BRLB403", $"{(first is null ? "" : first + "\n")}dotnet publish exited with code {result.ExitCode}.\n{said}");
    }

    public static bool HasErrors(this IEnumerable<BuildDiagnostic> diagnostics) => diagnostics.Any(d => d.Severity == BuildSeverity.Error);
}

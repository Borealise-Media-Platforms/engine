// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Reflection;
using System.Runtime.Loader;
using Borealise.Engine.Versioning;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// The C# compiler as a library, taken from the installed .NET SDK. Scripts need that SDK to compile anyway, so the editor does not carry
/// its own copy of the compiler (28 MB); it is loaded when somebody first writes C# in the Script Editor.
/// </summary>
public static class SdkCompiler
{
    private const string Prefix = "Microsoft.CodeAnalysis";

    private static readonly Lazy<string?> Folder = new(() => Find(DotnetProgram.Path));

    static SdkCompiler() => AssemblyLoadContext.Default.Resolving += Load;

    /// <summary>There is a compiler to load. Ask before touching anything that uses its types.</summary>
    public static bool IsAvailable => Folder.Value is not null;

    /// <summary>The folder with the compiler of the newest SDK beside <paramref name="dotnet"/>; null without one.</summary>
    public static string? Find(string dotnet)
    {
        ArgumentNullException.ThrowIfNull(dotnet);
        try
        {
            var real = File.ResolveLinkTarget(dotnet, returnFinalTarget: true)?.FullName ?? dotnet; // /usr/bin/dotnet is a link
            var sdks = Path.Combine(Path.GetDirectoryName(real) ?? "", "sdk");
            return !Directory.Exists(sdks) ? null : Directory.EnumerateDirectories(sdks)
                .Select(d => (Folder: Path.Combine(d, "Roslyn", "bincore"), Version: Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version(0, 0)))
                .Where(d => File.Exists(Path.Combine(d.Folder, Prefix + ".CSharp.dll"))).OrderByDescending(d => d.Version).Select(d => d.Folder).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static Assembly? Load(AssemblyLoadContext context, AssemblyName name) =>
        name.Name?.StartsWith(Prefix, StringComparison.Ordinal) == true && string.IsNullOrEmpty(name.CultureName) && Folder.Value is { } folder && Path.Combine(folder, name.Name + ".dll") is var file && File.Exists(file)
            ? context.LoadFromAssemblyPath(file)
            : null;
}

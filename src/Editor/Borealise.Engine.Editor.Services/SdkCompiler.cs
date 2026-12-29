// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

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

    private static readonly Lazy<string?> Folder = new(() => Find(DotnetProgram.Path, Environment.Version));

    static SdkCompiler() => AssemblyLoadContext.Default.Resolving += Load;

    /// <summary>There is a compiler to load. Ask before touching anything that uses its types.</summary>
    public static bool IsAvailable => Folder.Value is not null;

    /// <summary>The folder with the compiler of the newest SDK beside <paramref name="dotnet"/> that runs on <paramref name="runtime"/>; null without one.</summary>
    /// <param name="runtime">The .NET of who loads it: the compiler of a newer SDK is made for a newer one.</param>
    public static string? Find(string dotnet, Version runtime)
    {
        ArgumentNullException.ThrowIfNull(dotnet);
        ArgumentNullException.ThrowIfNull(runtime);
        try
        {
            var real = File.ResolveLinkTarget(dotnet, returnFinalTarget: true)?.FullName ?? dotnet; // /usr/bin/dotnet is a link
            var sdks = Path.Combine(Path.GetDirectoryName(real) ?? "", "sdk");
            return !Directory.Exists(sdks) ? null : Directory.EnumerateDirectories(sdks)
                .Select(d => (Folder: Path.Combine(d, "Roslyn", "bincore"), Version: Version.TryParse(Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version(0, 0)))
                .Where(d => File.Exists(Path.Combine(d.Folder, Prefix + ".CSharp.dll")) && MadeFor(d.Folder) <= runtime.Major).OrderByDescending(d => d.Version).Select(d => d.Folder).FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The .NET a compiler needs, 10 for net10.0; 0 when it does not say.</summary>
    private static int MadeFor(string folder)
    {
        var file = Path.Combine(folder, "csc.runtimeconfig.json");
        if (!File.Exists(file))
        {
            return 0;
        }

        try
        {
            var tfm = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file)).SelectToken("runtimeOptions.tfm")?.ToString() ?? "";
            return tfm.StartsWith("net", StringComparison.Ordinal) && Version.TryParse(tfm[3..], out var version) ? version.Major : 0;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return 0;
        }
    }

    private static Assembly? Load(AssemblyLoadContext context, AssemblyName name) =>
        name.Name?.StartsWith(Prefix, StringComparison.Ordinal) == true && string.IsNullOrEmpty(name.CultureName) && Folder.Value is { } folder && Path.Combine(folder, name.Name + ".dll") is var file && File.Exists(file)
            ? context.LoadFromAssemblyPath(file)
            : null;
}

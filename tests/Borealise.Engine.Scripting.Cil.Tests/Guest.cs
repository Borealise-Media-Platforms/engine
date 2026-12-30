// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Borealise.Engine.Scripting.Cil.Tests;

/// <summary>Guest programs: C# compiled with Roslyn, then run in the sandbox and, for comparison, by the runtime itself.</summary>
internal static class Guest
{
    private static readonly MetadataReference[] References = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Where(p => Path.GetFileName(p) is "System.Private.CoreLib.dll" or "System.Runtime.dll" or "System.Console.dll" or "System.Threading.Thread.dll" or "System.Collections.dll" or "System.Linq.dll" or "System.Memory.dll")
        .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
        .ToArray();

    public static byte[] Compile(string source, OptimizationLevel optimization = OptimizationLevel.Release, byte[][]? references = null)
    {
        var compilation = CSharpCompilation.Create(
            "Guest" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview))],
            [.. References, .. (references ?? []).Select(r => MetadataReference.CreateFromImage(r))],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: optimization, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        return result.Success
            ? stream.ToArray()
            : throw new InvalidOperationException(string.Join(Environment.NewLine, result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    }

    public static CilModule Load(string source, CilLimits? limits = null, OptimizationLevel optimization = OptimizationLevel.Release) =>
        CilModule.Load(Compile(source, optimization), CilHost.Standard(), limits);

    /// <summary>Runs <c>Program.Run()</c> in the sandbox, as the host type it returns.</summary>
    public static object? Interpret(CilModule module, Type returnType)
    {
        var run = module.FindType("Program")!.FindMethod("Run", 0)!;
        return CilModule.ToHost(module.Invoke(run), returnType);
    }

    /// <summary>Runs <c>Program.Run()</c> compiled by the runtime, under the invariant culture the sandbox formats with.</summary>
    public static (object? Value, Type Type) Native(byte[] image)
    {
        var context = new AssemblyLoadContext("guest", isCollectible: true);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var run = context.LoadFromStream(new MemoryStream(image)).GetType("Program")!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!;
            return (run.Invoke(null, null), run.ReturnType);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            context.Unload();
        }
    }
}

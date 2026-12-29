// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Borealise.Engine.Editor.Services;

/// <summary>A C# file of the project, as saved or as it stands in an open tab.</summary>
public sealed record ScriptText(string Path, string Text);

/// <summary>
/// What a script is compiled with: the project's other scripts and the assemblies. Made on the window's thread, which knows the open tabs;
/// the files are read where it is asked, away from it.
/// </summary>
/// <param name="own">The script itself, left out.</param>
/// <param name="open">The texts of open tabs by their full paths: they go before the files.</param>
public sealed class ScriptSurroundings(Runtime.GameProject project, string own, IReadOnlyDictionary<string, string> open)
{
    /// <exception cref="IOException">A file is just being written.</exception>
    public IReadOnlyList<ScriptText> Others() =>
        [.. ScriptSources.Files(project).Select(Path.GetFullPath).Where(f => !string.Equals(f, own, StringComparison.OrdinalIgnoreCase)).Select(f => new ScriptText(f, open.TryGetValue(f, out var text) ? text : File.ReadAllText(f)))];

    public IReadOnlyList<string> References() => ScriptReferences.For(project);
}

/// <summary>An error in a script: its letters in the text, and its place counted from 1.</summary>
public sealed record CodeError(int From, int Length, int Line, int Column, string Code, string Message);

/// <summary>Where a name in a script is declared.</summary>
/// <param name="File">Null when that is not in the project's scripts.</param>
/// <param name="Offset">Where its name begins in that file's text.</param>
/// <param name="Assembly">What it comes from when <paramref name="File"/> is null.</param>
public sealed record CodeSource(string Name, string? File, int Offset, string Assembly);

/// <summary>
/// The compiler's view of the project's scripts while one is being written: the errors in that one file, and where a name is declared. Only
/// the file is looked at whole, so it takes a moment and not a build. Use it only when <see cref="SdkCompiler.IsAvailable"/>.
/// </summary>
public static class CodeAnalysis
{
    private const int MostErrors = 100;

    /// <summary>What <c>ImplicitUsings</c> of a scripts project gives.</summary>
    private const string Implicit = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Threading; global using System.Threading.Tasks;";

    private static readonly CSharpParseOptions Parsing = new(LanguageVersion.Preview, DocumentationMode.Parse, preprocessorSymbols: ["DEBUG", "TRACE", "NET", "NET10_0", "NET10_0_OR_GREATER"]);
    private static readonly Lock Gate = new();
    private static Dictionary<ScriptText, SyntaxTree> _parsed = []; // the other files are the same from one letter to the next
    private static readonly Dictionary<string, MetadataReference> Read = new(StringComparer.Ordinal); // hundreds of files, a second to read

    /// <summary>Everything the scripts are made of, with <paramref name="text"/> as the file being written.</summary>
    internal static (CSharpCompilation Compilation, SyntaxTree Tree) Compile(string text, string path, IEnumerable<ScriptText> others, IEnumerable<string> references, CancellationToken cancel)
    {
        var tree = CSharpSyntaxTree.ParseText(text, Parsing, path, cancellationToken: cancel);
        List<SyntaxTree> trees = [tree];
        List<MetadataReference> against = [];
        lock (Gate)
        {
            var now = new Dictionary<ScriptText, SyntaxTree>();
            foreach (var other in others.Append(new ScriptText("", Implicit)))
            {
                now[other] = _parsed.TryGetValue(other, out var known) ? known : CSharpSyntaxTree.ParseText(other.Text, Parsing, other.Path, cancellationToken: cancel);
            }

            _parsed = now;
            trees.AddRange(now.Values);
            foreach (var file in references)
            {
                against.Add(Read.TryGetValue(file, out var known) ? known : Read[file] = MetadataReference.CreateFromFile(file));
            }
        }

        return (CSharpCompilation.Create("Scripts", trees, against, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable)), tree);
    }

    /// <summary>The errors in one file, in its order. Warnings are left to the build, which knows what the project wants to hear.</summary>
    /// <param name="text">The script as it stands in the editor.</param>
    public static IReadOnlyList<CodeError> Errors(string text, string path, IEnumerable<ScriptText> others, IEnumerable<string> references, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(references);
        var (compilation, tree) = Compile(text, path, others, references, cancel);
        return
        [
            .. compilation.GetSemanticModel(tree).GetDiagnostics(cancellationToken: cancel).Where(d => d.Severity == DiagnosticSeverity.Error && d.Location.SourceTree == tree)
                .OrderBy(d => d.Location.SourceSpan.Start).Take(MostErrors).Select(d =>
                {
                    var (span, start) = (d.Location.SourceSpan, d.Location.GetLineSpan().StartLinePosition);
                    return new CodeError(span.Start, span.Length, start.Line + 1, start.Character + 1, d.Id, d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
                }),
        ];
    }

    /// <summary>
    /// <paramref name="errors"/> without those that <paramref name="before"/>, a text the build was content with, has as well: then it is this look that
    /// does not know something the project does (a package, a file made by the build), and saying so at every letter would help nobody.
    /// </summary>
    public static IReadOnlyList<CodeError> Without(IReadOnlyList<CodeError> errors, IReadOnlyList<CodeError> before)
    {
        ArgumentNullException.ThrowIfNull(errors);
        ArgumentNullException.ThrowIfNull(before);
        var known = before.Select(e => (e.Code, e.Message)).ToHashSet();
        return known.Count == 0 ? errors : [.. errors.Where(e => !known.Contains((e.Code, e.Message)))];
    }

    /// <summary>Where the name at a place in the text is declared; null when there is no name, or nobody knows it.</summary>
    public static CodeSource? Declaration(string text, int at, string path, IEnumerable<ScriptText> others, IEnumerable<string> references, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(references);
        var (compilation, tree) = Compile(text, path, others, references, cancel);
        var root = tree.GetRoot(cancel);
        at = Math.Clamp(at, 0, text.Length);
        var word = root.FindToken(at);
        if (!IsName(word) || !word.Span.Contains(at))
        {
            word = at > 0 ? root.FindToken(at - 1) : word; // the cursor is behind the name's last letter
        }

        if (!IsName(word) || word.SpanStart > at || word.Span.End < at || word.Parent is not { } node)
        {
            return null;
        }

        var model = compilation.GetSemanticModel(tree);
        var symbol = Of(model, node, cancel);
        if (symbol is IMethodSymbol { ReducedFrom: { } extension })
        {
            symbol = extension;
        }

        symbol = symbol?.OriginalDefinition;
        if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor, IsImplicitlyDeclared: true })
        {
            symbol = symbol.ContainingType;
        }

        if (symbol is null or IErrorTypeSymbol)
        {
            return null;
        }

        var places = symbol.Locations.Where(l => l.IsInSource).ToList();
        var place = places.Find(l => l.SourceTree == tree) ?? places.FirstOrDefault();
        return place is null
            ? new CodeSource(symbol.Name, null, 0, symbol.ContainingAssembly?.Name ?? "")
            : new CodeSource(symbol.Name, place.SourceTree!.FilePath, place.SourceSpan.Start, "");
    }

    private static bool IsName(SyntaxToken token) => token.IsKind(SyntaxKind.IdentifierToken) || token.IsKind(SyntaxKind.ThisKeyword) || token.IsKind(SyntaxKind.BaseKeyword);

    private static ISymbol? Of(SemanticModel model, SyntaxNode node, CancellationToken cancel)
    {
        if (node is VariableDeclaratorSyntax or BaseTypeDeclarationSyntax or MethodDeclarationSyntax or PropertyDeclarationSyntax or ParameterSyntax or EnumMemberDeclarationSyntax
            or DelegateDeclarationSyntax or EventDeclarationSyntax or ConstructorDeclarationSyntax or LocalFunctionStatementSyntax or SingleVariableDesignationSyntax or ForEachStatementSyntax or TypeParameterSyntax)
        {
            return model.GetDeclaredSymbol(node, cancel);
        }

        if (node is ThisExpressionSyntax or BaseExpressionSyntax)
        {
            return model.GetTypeInfo(node, cancel).Type;
        }

        // new Gate(...) is about the constructor when it has one that was written
        if (node.Parent is ObjectCreationExpressionSyntax made && made.Type == node && model.GetSymbolInfo(made, cancel).Symbol is IMethodSymbol { IsImplicitlyDeclared: false } constructor)
        {
            return constructor;
        }

        var info = model.GetSymbolInfo(node, cancel);
        return info.Symbol ?? info.CandidateSymbols.FirstOrDefault() ?? model.GetTypeInfo(node, cancel).Type;
    }
}

/// <summary>The assemblies a project's scripts are compiled against, as far as the editor knows without a build.</summary>
public static class ScriptReferences
{
    /// <summary>Of those the editor runs with: .NET's and the engine's gameplay modules (src/Sdk/GameplayReferences.props).</summary>
    private static readonly Lazy<IReadOnlyList<string>> Engine = new(() =>
    {
        string[] notForGames = ["Editor", "Build", "Runtime", "Platform", "GameHost", "GameAssemblies", "DebugUI", "CrashHandler", "Graphics.Vulkan", "Graphics.OpenGL", "Graphics.WebGL", "Audio.OpenAL", "World2D.Rendering", "World3D.Rendering", "Versioning", "Browser.Host", "Galaxy.Server", "WebHost"];
        const string engine = "Borealise.Engine.";
        return [.. ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(f =>
        {
            var name = Path.GetFileNameWithoutExtension(f);
            return name.StartsWith("System", StringComparison.Ordinal) || name is "netstandard" or "Microsoft.CSharp"
                || (name.StartsWith(engine, StringComparison.Ordinal) && !notForGames.Any(n => name[engine.Length..] == n || name[engine.Length..].StartsWith(n + ".", StringComparison.Ordinal)));
        })];
    });

    /// <summary>The engine and .NET, and the packages the last build of the scripts put beside them.</summary>
    public static IReadOnlyList<string> For(Runtime.GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var built = Path.Combine(project.RootDirectory, "Library", "ScriptAssemblies");
        if (!Directory.Exists(built) || project.Scripts?.Project is not { Length: > 0 } relative)
        {
            return Engine.Value;
        }

        var known = Engine.Value.Select(Path.GetFileNameWithoutExtension).Append(Path.GetFileNameWithoutExtension(relative)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. Engine.Value, .. Directory.EnumerateFiles(built, "*.dll").Where(f => !known.Contains(Path.GetFileNameWithoutExtension(f)) && !Path.GetFileName(f).StartsWith("Borealise.Engine.", StringComparison.Ordinal) && IsManaged(f)).Order(StringComparer.Ordinal)];
    }

    private static bool IsManaged(string file)
    {
        try
        {
            _ = System.Reflection.AssemblyName.GetAssemblyName(file);
            return true;
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return false; // a package's native library
        }
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Collections.Concurrent;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Borealise.Engine.Editor.Services;

/// <summary>Something that can be written at a place in a script.</summary>
/// <param name="Kind">Method, property, field, type, event, keyword...</param>
/// <param name="Sign">How it is declared, for the tooltip.</param>
/// <param name="Id">Its documentation id, to look its description up in the engine's documentation.</param>
/// <param name="Assembly">Where it comes from; empty for the project's own.</param>
/// <param name="Insert">What to write when it is more than the name; <c>|</c> is where the cursor goes.</param>
public sealed record CodeChoice(string Name, string Kind, string Sign, string About, string Id = "", string Assembly = "", string? Insert = null);

/// <summary>What can be written there, and where the word being written begins.</summary>
public sealed record CodeChoices(int From, IReadOnlyList<CodeChoice> Choices);

/// <summary>
/// What can be written at a place in a C# script, from the compiler itself: the members after a dot, names in reach, the Component
/// events after <c>override</c>. Use it only when <see cref="SdkCompiler.IsAvailable"/>.
/// </summary>
public static class CodeCompletion
{
    private const string Component = "Borealise.Engine.Component";

    /// <summary>What <c>ImplicitUsings</c> of a scripts project gives.</summary>
    private const string Implicit = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Threading; global using System.Threading.Tasks;";

    private static readonly string[] Keywords =
    [
        "abstract", "as", "async", "await", "base", "bool", "break", "case", "catch", "class", "const", "continue", "default", "do", "double", "else", "enum", "false", "finally", "float", "for", "foreach",
        "if", "in", "int", "interface", "internal", "is", "long", "namespace", "new", "null", "object", "out", "override", "params", "private", "protected", "public", "readonly", "record", "ref", "return",
        "sealed", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "using", "var", "virtual", "void", "when", "while", "yield",
    ];

    private static readonly SymbolDisplayFormat Short = SymbolDisplayFormat.MinimallyQualifiedFormat
        .WithMemberOptions(SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeType).WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private static readonly CSharpParseOptions Parsing = new(LanguageVersion.Preview, DocumentationMode.Parse);

    private static readonly ConcurrentDictionary<string, MetadataReference> Read = new(StringComparer.Ordinal); // hundreds of files, a second to read

    /// <param name="text">The script as it stands in the editor, with '\n' line endings.</param>
    /// <param name="at">Where the cursor is in it.</param>
    /// <param name="others">The texts of the project's other scripts.</param>
    /// <param name="references">The assemblies scripts are compiled against.</param>
    public static CodeChoices Complete(string text, int at, IEnumerable<string> others, IEnumerable<string> references, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(references);
        at = Math.Clamp(at, 0, text.Length);
        var start = at;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_'))
        {
            start--;
        }

        if (start < at && char.IsDigit(text[start]))
        {
            return new(start, []); // a number
        }

        var tree = CSharpSyntaxTree.ParseText(text, Parsing, cancellationToken: cancel);
        var root = tree.GetRoot(cancel);
        var before = root.FindToken(Math.Max(start - 1, 0));
        if (IsText(root, start, before))
        {
            return new(start, []);
        }

        var compilation = CSharpCompilation.Create("Scripts", [.. others.Append(Implicit).Select(t => CSharpSyntaxTree.ParseText(t, Parsing, cancellationToken: cancel)), tree],
            references.Select(r => Read.GetOrAdd(r, static file => MetadataReference.CreateFromFile(file))), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var model = compilation.GetSemanticModel(tree);
        var typed = before.IsKind(SyntaxKind.OverrideKeyword) ? before : before.GetPreviousToken() is var one && one.IsKind(SyntaxKind.OverrideKeyword) && before.SpanStart < start ? one : default;
        if (typed.IsKind(SyntaxKind.OverrideKeyword))
        {
            return new(before.IsKind(SyntaxKind.OverrideKeyword) ? start : before.SpanStart, Overrides(model, text, typed, cancel));
        }

        if (before.IsKind(SyntaxKind.NumericLiteralToken))
        {
            return new(start, []);
        }

        var afterDot = before.IsKind(SyntaxKind.DotToken) || before.Parent is MemberBindingExpressionSyntax;
        var found = afterDot ? Members(model, before, start, cancel) : model.LookupSymbols(start).Where(InReach);
        var choices = found.Where(s => s is { CanBeReferencedByName: true, IsImplicitlyDeclared: false } && (s.ContainingType?.SpecialType != SpecialType.System_Object || !afterDot))
            .GroupBy(s => s.Name, StringComparer.Ordinal).Select(g => Choice(g.First(), g.Count()));
        if (!afterDot)
        {
            choices = choices.Concat(Keywords.Select(k => new CodeChoice(k, "keyword", "", "")));
        }

        return new(start, [.. choices.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>In a comment or a string nothing is offered.</summary>
    private static bool IsText(SyntaxNode root, int start, SyntaxToken before)
    {
        var trivia = root.FindTrivia(Math.Max(start - 1, 0));
        return (trivia.SpanStart < start && (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)))
            || before.Parent?.FirstAncestorOrSelf<DocumentationCommentTriviaSyntax>() is not null
            || (before.Span.End >= start && (before.IsKind(SyntaxKind.StringLiteralToken) || before.IsKind(SyntaxKind.CharacterLiteralToken) || before.IsKind(SyntaxKind.InterpolatedStringTextToken)) && !(before.Span.End == start && before.Text is [.., '"'] and { Length: > 1 }));
    }

    private static IEnumerable<ISymbol> Members(SemanticModel model, SyntaxToken dot, int at, CancellationToken cancel)
    {
        var of = dot.Parent switch
        {
            MemberAccessExpressionSyntax access => access.Expression,
            QualifiedNameSyntax name => name.Left,
            MemberBindingExpressionSyntax binding => binding.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression,
            _ => null,
        };
        if (of is null)
        {
            return [];
        }

        var symbol = model.GetSymbolInfo(of, cancel) is var info ? info.Symbol ?? info.CandidateSymbols.FirstOrDefault() : null;
        if (symbol is INamespaceSymbol space)
        {
            return space.GetMembers().Where(m => m is INamespaceSymbol || model.IsAccessible(at, m));
        }

        if (symbol is INamedTypeSymbol type)
        {
            return model.LookupSymbols(at, type).Where(s => s.IsStatic || s is INamedTypeSymbol);
        }

        var value = model.GetTypeInfo(of, cancel).Type;
        if (value is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } maybe && dot.Parent is MemberBindingExpressionSyntax)
        {
            value = maybe.TypeArguments[0];
        }

        return value is null or IErrorTypeSymbol ? [] : model.LookupSymbols(at, value, includeReducedExtensionMethods: true).Where(s => s is not INamedTypeSymbol && (!s.IsStatic || s is IMethodSymbol { ReducedFrom: not null }));
    }

    /// <summary>Without a dot: everything but namespaces, and of the types of .NET itself only the public ones a file's usings reach.</summary>
    private static bool InReach(ISymbol symbol) => symbol is not INamespaceSymbol && !(symbol is INamedTypeSymbol type && type.GetAttributes().Any(a => a.AttributeClass?.Name == "ObsoleteAttribute"));

    /// <summary>The virtual methods of the class's bases that it has not overridden yet, written whole. The game events come first.</summary>
    private static IReadOnlyList<CodeChoice> Overrides(SemanticModel model, string text, SyntaxToken word, CancellationToken cancel)
    {
        if (word.Parent?.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } declaration || model.GetDeclaredSymbol(declaration, cancel) is not { } type)
        {
            return [];
        }

        var mine = type.GetMembers().OfType<IMethodSymbol>().Where(m => m.IsOverride).Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        var line = text.LastIndexOf('\n', Math.Max(0, word.SpanStart - 1)) + 1;
        var indent = text[line..(line + text[line..].TakeWhile(c => c is ' ' or '\t').Count())];
        List<CodeChoice> found = [];
        for (var from = type.BaseType; from is not null; from = from.BaseType)
        {
            foreach (var method in from.GetMembers().OfType<IMethodSymbol>().Where(m => m is { MethodKind: MethodKind.Ordinary, IsSealed: false } && (m.IsVirtual || m.IsAbstract) && mine.Add(m.Name)))
            {
                var parameters = string.Join(", ", method.Parameters.Select(p => p.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
                var returns = method.ReturnsVoid ? "void" : method.ReturnType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                var body = method.IsAbstract || method.ReturnsVoid && from.ToDisplayString() == Component ? "|" : $"{(method.ReturnsVoid ? "" : "return ")}base.{method.Name}({string.Join(", ", method.Parameters.Select(p => p.Name))});|";
                found.Add(Choice(method, 1) with { Kind = "event", Insert = $"{returns} {method.Name}({parameters})\n{indent}{{\n{indent}    {body}\n{indent}}}" });
            }
        }

        return [.. found.OrderBy(c => c.Assembly.StartsWith("System", StringComparison.Ordinal)).ThenBy(c => c.Name, StringComparer.Ordinal)];
    }

    private static CodeChoice Choice(ISymbol symbol, int overloads)
    {
        var inSource = symbol.Locations.Any(l => l.IsInSource);
        var kind = symbol switch
        {
            INamedTypeSymbol type => type.TypeKind.ToString().ToLowerInvariant(),
            ILocalSymbol or IParameterSymbol => "variable",
            _ => symbol.Kind.ToString().ToLowerInvariant(),
        };
        return new(symbol.Name, kind, symbol.ToDisplayString(Short) + (overloads > 1 ? $"  (+{overloads - 1} more)" : ""), inSource ? Written(symbol) : "", symbol.GetDocumentationCommentId() ?? "", inSource ? "" : symbol.ContainingAssembly?.Name ?? "");
    }

    /// <summary>What the author wrote over it with <c>///</c>, when it is XML.</summary>
    private static string Written(ISymbol symbol)
    {
        try
        {
            return symbol.GetDocumentationCommentXml() is { Length: > 0 } xml && XElement.Parse(xml).DescendantsAndSelf("summary").FirstOrDefault() is { } summary
                ? string.Join(' ', summary.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                : "";
        }
        catch (System.Xml.XmlException)
        {
            return ""; // somebody is still writing it
        }
    }
}

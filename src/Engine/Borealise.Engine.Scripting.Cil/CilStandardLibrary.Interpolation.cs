// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Text;

namespace Borealise.Engine.Scripting.Cil;

/// <summary>
/// Interpolated strings (<c>$"{score:F1} points"</c>), which the compiler builds with a DefaultInterpolatedStringHandler.
/// Values format with the invariant culture, as everywhere in the sandbox, and the text counts against the budget.
/// </summary>
internal static partial class CilStandardLibrary
{
    private const string Handler = "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler";

    private static void AddInterpolation(CilHost host)
    {
        host.Type(Handler, typeof(StringBuilder))
            .Method($"{Handler}::.ctor({I},{I})", _ => CilValue.Ref(new StringBuilder()))
            .Method($"{Handler}::AppendLiteral({S})", c => Append(c, c.String(1)))
            .Method($"{Handler}::AppendFormatted({S})", c => Append(c, c.String(1)))
            .Method($"{Handler}::AppendFormatted``1(!!0)", c => Append(c, Format(c, c[1], null)))
            .Method($"{Handler}::AppendFormatted``1(!!0,{S})", c => Append(c, Format(c, c[1], c.String(2))))
            .Method($"{Handler}::AppendFormatted``1(!!0,{I})", c => Append(c, Format(c, c[1], null), c.Int32(2)))
            .Method($"{Handler}::AppendFormatted``1(!!0,{I},{S})", c => Append(c, Format(c, c[1], c.String(3)), c.Int32(2)))
            .Method($"{S}::Join``1({S},System.Collections.Generic.IEnumerable`1<!!0>)", Join)
            .Method($"{S}::Join({S},System.Collections.Generic.IEnumerable`1<{S}>)", Join)
            .Method($"{Handler}::ToStringAndClear()", c =>
            {
                var builder = Builder(c);
                var text = builder.ToString();
                builder.Clear();
                return c.Return(text);
            });
    }

    private static CilValue Join(CilCall call)
    {
        var parts = new List<string?>();
        foreach (var value in CilSequences.Open(new CilRun(call.Execution), call.Object(1)))
        {
            parts.Add(call.MethodArguments.Count == 0 ? value.Reference as string : Format(call, value, null));
        }

        return call.Return(string.Join(call.String(0), parts));
    }

    private static StringBuilder Builder(CilCall call) => call.Object(0) as StringBuilder ?? throw CilFault.InvalidCast(call.Object(0), Handler);

    /// <summary>A value as interpolation shows it: formatted when it is a formattable primitive, else its ToString.</summary>
    private static string? Format(CilCall call, CilValue value, string? format)
    {
        CheckFormat(format);
        var type = call.MethodArguments[0];
        if (type.IsPrimitive)
        {
            var boxed = type.Box(value);
            return boxed is IFormattable formattable ? formattable.ToString(format, Invariant) : boxed.ToString(); // bool and char are not formattable
        }

        return call.Display(type.IsPrimitive ? value : CilValue.Ref(CilSlot.Reference(value)));
    }

    /// <summary><c>D999999999</c> would make a string of a billion digits before any budget sees it.</summary>
    private static void CheckFormat(string? format)
    {
        var digits = 0;
        foreach (var c in format ?? "")
        {
            digits = char.IsAsciiDigit(c) && (c != '0' || digits > 0) ? digits + 1 : 0;
            if (digits > 2)
            {
                throw new FormatException("Format specifier was invalid.");
            }
        }
    }

    /// <summary>Appends, padded to the alignment (right-aligned when positive), within the longest string allowed.</summary>
    private static CilValue Append(CilCall call, string? text, int alignment = 0)
    {
        text ??= "";
        var width = Math.Abs(alignment);
        if (text.Length < width)
        {
            text = alignment > 0 ? text.PadLeft(width) : text.PadRight(width);
        }

        var builder = Builder(call);
        call.Return(text); // counts the piece against the budget
        if (builder.Length + text.Length > call.Execution.MaxStringLength)
        {
            throw CilFault.Budget($"A string longer than {call.Execution.MaxStringLength} characters.");
        }

        builder.Append(text);
        return default;
    }
}

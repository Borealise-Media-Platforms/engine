// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;

namespace Borealise.Engine.Editor.Services;

/// <summary>What is typed into a number field: a number, or a sum such as <c>1920/2</c> or <c>5*3+1</c>. Both decimal marks are read.</summary>
public static class Sums
{
    private const int Longest = 200; // also ends brackets within brackets

    /// <summary>The value of <paramref name="text"/>; null when it is not a finite number.</summary>
    public static double? Read(string? text)
    {
        var typed = text?.Trim().Replace(',', '.') ?? "";
        if (Plain(typed) is { } number)
        {
            return number;
        }

        if (typed.Length is 0 or > Longest)
        {
            return null;
        }

        var at = 0;
        return Sum(typed, ref at) is { } value && Next(typed, ref at) == '\0' && double.IsFinite(value) ? value : null;
    }

    /// <summary>The result of a sum, to show in its place; null when the text is a plain number or nothing that can be read.</summary>
    public static string? Result(string? text) =>
        Plain(text?.Trim().Replace(',', '.') ?? "") is null && Read(text) is { } value ? value.ToString("0.########", CultureInfo.InvariantCulture) : null;

    private static double? Plain(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

    private static double? Sum(string text, ref int at)
    {
        var value = Product(text, ref at);
        while (value is not null && Next(text, ref at) is var sign and ('+' or '-'))
        {
            at++;
            var other = Product(text, ref at);
            value = sign == '+' ? value + other : value - other;
        }

        return value;
    }

    private static double? Product(string text, ref int at)
    {
        var value = One(text, ref at);
        while (value is not null && Next(text, ref at) is var sign and ('*' or '/' or '%'))
        {
            at++;
            var other = One(text, ref at);
            value = sign switch { '*' => value * other, '/' => value / other, _ => value % other };
        }

        return value;
    }

    /// <summary>A number, something in brackets, or either with a sign before it.</summary>
    private static double? One(string text, ref int at)
    {
        switch (Next(text, ref at))
        {
            case '-':
                at++;
                return -One(text, ref at);
            case '+':
                at++;
                return One(text, ref at);
            case '(':
                at++;
                var inside = Sum(text, ref at);
                if (Next(text, ref at) != ')')
                {
                    return null;
                }

                at++;
                return inside;
        }

        var from = at;
        while (at < text.Length && (char.IsAsciiDigit(text[at]) || text[at] == '.'))
        {
            at++;
        }

        // 2e3 is a number, but 2e is not and neither is e3
        if (at > from && at < text.Length && text[at] is 'e' or 'E')
        {
            var digits = at + 1 < text.Length && text[at + 1] is '+' or '-' ? at + 2 : at + 1;
            if (digits < text.Length && char.IsAsciiDigit(text[digits]))
            {
                at = digits;
                while (at < text.Length && char.IsAsciiDigit(text[at]))
                {
                    at++;
                }
            }
        }

        return Plain(text[from..at]);
    }

    private static char Next(string text, ref int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at]))
        {
            at++;
        }

        return at < text.Length ? text[at] : '\0';
    }
}

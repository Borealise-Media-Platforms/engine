// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Buffers;
using System.Text;

namespace Borealise.Engine.Graphics.Text;

/// <summary>
/// The plain character a styled one stands for, for <see cref="Font.Resolve"/> when no font has the styled one: the
/// mathematical letters and digits people use as bold or "typewriter" text in names and titles (𝙳𝚓𝚛𝚞𝚖), fullwidth
/// forms (ｆｕｌｌｗｉｄｔｈ), and any other character whose Unicode compatibility form (NFKC) is one character. The
/// first two are mapped here, because a browser build runs with invariant globalization, where NFKC is not available.
/// </summary>
internal static class PlainLetters
{
    private const int MathLetters = 0x1D400, MathLettersEnd = 0x1D6A3; // 13 alphabets of A-Z a-z
    private const int MathDigits = 0x1D7CE, MathDigitsEnd = 0x1D7FF;   // 5 sets of 0-9
    private const int Fullwidth = 0xFF01, FullwidthEnd = 0xFF5E;       // ! to ~
    private const int IdeographicSpace = 0x3000;

    private static readonly bool Invariant = AppContext.TryGetSwitch("System.Globalization.Invariant", out var on) && on;

    /// <summary>The plain character, or null when <paramref name="codePoint"/> is plain already or stands for several.</summary>
    public static int? Of(int codePoint)
    {
        switch (codePoint)
        {
            case >= MathLetters and <= MathLettersEnd:
                var letter = (codePoint - MathLetters) % 52;
                return letter < 26 ? 'A' + letter : 'a' + letter - 26;
            case >= MathDigits and <= MathDigitsEnd:
                return '0' + ((codePoint - MathDigits) % 10);
            case >= Fullwidth and <= FullwidthEnd:
                return codePoint - Fullwidth + '!';
            case IdeographicSpace:
                return ' ';
        }

        if (Invariant || !Rune.IsValid(codePoint))
        {
            return null;
        }

        var plain = new Rune(codePoint).ToString().Normalize(NormalizationForm.FormKC);
        return Rune.DecodeFromUtf16(plain, out var rune, out var used) == OperationStatus.Done && used == plain.Length && rune.Value != codePoint
            ? rune.Value
            : null;
    }
}

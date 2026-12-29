// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Text.RegularExpressions;

namespace Borealise.Engine.Editor.Services;

/// <summary>What compiles and still does not do in a game what one expects.</summary>
public static partial class ScriptHints
{
    /// <summary>Lines and columns count from 1.</summary>
    public static IEnumerable<(int Line, int Column, string Message)> Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.Contains("Task.Delay", StringComparison.Ordinal) || !ComponentClass().IsMatch(text))
        {
            yield break;
        }

        var number = 0;
        foreach (var line in text.Split('\n'))
        {
            number++;
            var at = line.IndexOf("Task.Delay(", StringComparison.Ordinal);
            if (at >= 0 && !line[..at].Contains("//", StringComparison.Ordinal))
            {
                yield return (number, at + 1, "Task.Delay goes on in a pause and after the object is gone. Use Wait.Seconds(this, seconds).");
            }
        }
    }

    [GeneratedRegex(@"\bclass\s+\w+[^{]*:\s*[^{]*\bComponent\b")]
    private static partial Regex ComponentClass();
}

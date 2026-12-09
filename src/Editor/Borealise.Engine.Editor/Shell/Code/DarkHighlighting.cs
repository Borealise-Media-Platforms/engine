// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia.Media;
using AvaloniaEdit.Highlighting;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>
/// AvaloniaEdit's highlightings are coloured for a white page (navy keywords, dark blue numbers), unreadable on the
/// shell's dark one. Each definition is adjusted once, in place: a dark colour keeps its hue at a light enough level.
/// </summary>
internal static class DarkHighlighting
{
    private const double MinimumLightness = 0.62;
    private static readonly HashSet<IHighlightingDefinition> Adjusted = [];

    public static IHighlightingDefinition? For(IHighlightingDefinition? definition)
    {
        if (definition is not null && Adjusted.Add(definition))
        {
            Adjust(definition.MainRuleSet, []);
        }

        return definition;
    }

    /// <summary>The colour with its lightness raised to at least <see cref="MinimumLightness"/>.</summary>
    public static Color Lighten(Color color)
    {
        var hsl = color.ToHsl();
        return hsl.L >= MinimumLightness ? color : new HslColor(hsl.A, hsl.H, Math.Min(1, hsl.S + 0.1), MinimumLightness).ToRgb();
    }

    private static void Adjust(HighlightingRuleSet? rules, HashSet<HighlightingRuleSet> seen)
    {
        if (rules is null || !seen.Add(rules))
        {
            return;
        }

        foreach (var rule in rules.Rules)
        {
            rule.Color = Adjust(rule.Color);
        }

        foreach (var span in rules.Spans)
        {
            (span.SpanColor, span.StartColor, span.EndColor) = (Adjust(span.SpanColor), Adjust(span.StartColor), Adjust(span.EndColor));
            Adjust(span.RuleSet, seen);
        }
    }

    private static HighlightingColor? Adjust(HighlightingColor? color)
    {
        if (color?.Foreground?.GetColor(null) is not { } foreground)
        {
            return color;
        }

        var copy = color.Clone();
        copy.Foreground = new SimpleHighlightingBrush(Lighten(foreground));
        return copy;
    }
}

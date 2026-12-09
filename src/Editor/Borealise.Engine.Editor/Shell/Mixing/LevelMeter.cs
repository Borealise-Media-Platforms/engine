// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Borealise.Engine.Audio;
using Borealise.Engine.DebugUI.Panels;

namespace Borealise.Engine.Editor.Shell.Mixing;

/// <summary>
/// A channel's stereo meter, as the ImGui mixer draws it: per side the peak (light, falling 26 dB a second) over the RMS
/// (solid), green to -6 dB, yellow to 0 dB, red above, on a scale from -60 to +6 dB with marks at 6, 0, -6, -12, -24, -48.
/// </summary>
internal sealed class LevelMeter : Control
{
    public const float MinDb = -60f, MaxDb = 6f;
    private const float FallDbPerSecond = 26f, BarWidth = 8f;
    private static readonly (float From, float To, Color Color)[] Zones = [(MinDb, -6f, Color.FromRgb(92, 217, 89)), (-6f, 0f, Color.FromRgb(242, 204, 51)), (0f, MaxDb, Color.FromRgb(242, 64, 51))];
    private static readonly float[] Marks = [6f, 0f, -6f, -12f, -24f, -48f];
    private static readonly IPen MarkPen = new Pen(new SolidColorBrush(Color.FromArgb(31, 255, 255, 255)), 1);
    private static readonly Typeface Face = new(ShellTheme.CodeFont);
    private (float Left, float Right) _peak = (MinDb, MinDb);
    private (float Left, float Right) _rms = (float.NegativeInfinity, float.NegativeInfinity);

    /// <summary>Takes the device's reading (null: no device, the bars fall away) after <paramref name="seconds"/>.</summary>
    public void Update(AudioMeter? meter, float seconds)
    {
        seconds = Math.Clamp(seconds, 0f, 0.1f);
        _peak = (Falling(_peak.Left, meter?.PeakLeft ?? 0f, seconds), Falling(_peak.Right, meter?.PeakRight ?? 0f, seconds));
        _rms = meter is { } m ? (AudioMixerView.ToDb(m.RmsLeft), AudioMixerView.ToDb(m.RmsRight)) : (float.NegativeInfinity, float.NegativeInfinity);
        InvalidateVisual();
    }

    /// <summary>The shown peak: the new one if louder, else the old one fallen by the time passed, never under -60 dB.</summary>
    public static float Falling(float shownDb, float peak, float seconds)
    {
        var db = AudioMixerView.ToDb(peak);
        return Math.Max(float.IsNegativeInfinity(db) ? MinDb : db, Math.Max(shownDb - (FallDbPerSecond * seconds), MinDb));
    }

    /// <summary>Where <paramref name="db"/> sits on the scale, 0 at -60 dB to 1 at +6 dB.</summary>
    public static float Fraction(float db) => Math.Clamp((db - MinDb) / (MaxDb - MinDb), 0f, 1f);

    public override void Render(DrawingContext context)
    {
        var height = (float)Bounds.Height;
        float[] peaks = [_peak.Left, _peak.Right], rms = [_rms.Left, _rms.Right];
        for (var channel = 0; channel < 2; channel++)
        {
            var x = channel * (BarWidth + 3f);
            context.FillRectangle(ShellTheme.ChromeDark, new Rect(x, 0, BarWidth, height));
            Bar(context, x, height, peaks[channel], 0.45);
            Bar(context, x, height, rms[channel], 1);
        }

        var labelX = (2 * (BarWidth + 3f)) + 2f;
        foreach (var mark in Marks)
        {
            var y = height * (1f - Fraction(mark));
            context.DrawLine(MarkPen, new Point(0, y), new Point(labelX - 2, y));
            var text = new FormattedText(mark.ToString("0", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10, ShellTheme.Muted);
            context.DrawText(text, new Point(labelX, y - (text.Height / 2)));
        }
    }

    private static void Bar(DrawingContext context, float x, float height, float db, double opacity)
    {
        if (float.IsNegativeInfinity(db) || db <= MinDb)
        {
            return;
        }

        var level = height - (height * Fraction(db));
        foreach (var (from, to, color) in Zones)
        {
            var bottom = height - (height * Fraction(from));
            var top = Math.Max(level, height - (height * Fraction(to)));
            if (top < bottom)
            {
                context.FillRectangle(new SolidColorBrush(color, opacity), new Rect(x, top, BarWidth, bottom - top));
            }
        }
    }
}

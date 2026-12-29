// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Shell.Logs;

/// <summary>A line of the Console: the message in its level's color and, once it came again, how often. The details are put together when they are looked at.</summary>
internal sealed class ConsoleRow : Grid
{
    private readonly ConsoleLine _line;
    private readonly TextBlock _text = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _count = new() { FontSize = 11, Foreground = ShellTheme.Text, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _badge;

    public ConsoleRow(ConsoleLine line)
    {
        _line = line;
        Background = Brushes.Transparent; // the whole line has the tooltip
        ColumnDefinitions = new ColumnDefinitions("20,*,Auto");
        _badge = new Border { Child = _count, Background = ShellTheme.Line, CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0), Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        SetColumn(_text, 1);
        SetColumn(_badge, 2);
        var icon = new TextBlock { Text = IconOf(line.Entry.Level), FontFamily = ShellTheme.IconFont, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Children.AddRange([icon, _text, _badge]);
        _text.Foreground = line.Entry.Level switch
        {
            <= LogLevel.Debug => ShellTheme.Muted,
            < LogLevel.Warning => ShellTheme.Text,
            LogLevel.Warning => ShellTheme.Warning,
            _ => ShellTheme.Error,
        };
        icon.Foreground = _text.Foreground;
        ToolTip.SetTip(this, "");
        ToolTip.AddToolTipOpeningHandler(this, (_, _) => ToolTip.SetTip(this, ConsoleView.Details(_line.Entry)));
        Fill();
    }

    /// <summary>The sign of a message's level, here and in the status line: not everybody tells the colours apart.</summary>
    public static string IconOf(LogLevel level) => level switch
    {
        >= LogLevel.Error => Icons.CircleAlert,
        LogLevel.Warning => Icons.TriangleAlert,
        _ => Icons.Info,
    };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _line.Changed += Fill;
        Fill();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _line.Changed -= Fill;
        base.OnDetachedFromVisualTree(e);
    }

    private void Fill()
    {
        _text.Text = ConsoleView.Shown(_line.Entry);
        _badge.IsVisible = _line.Count > 1;
        _count.Text = _line.Count.ToString(CultureInfo.InvariantCulture);
    }
}

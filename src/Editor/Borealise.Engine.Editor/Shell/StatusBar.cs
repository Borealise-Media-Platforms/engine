// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Shell;

/// <summary>The line along the window's bottom: the open scene, and the editor's last message (its level in color; the whole message on hover).</summary>
internal sealed class StatusBar : Border
{
    private readonly TextBlock _scene = new() { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _icon = new() { FontFamily = ShellTheme.IconFont, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _message = new() { FontSize = 12, Foreground = ShellTheme.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private Core.Logging.LogEntry? _shown;

    public StatusBar()
    {
        var last = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        last.Children.Add(new TextBlock { Text = "Last message", FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        last.Children.Add(_icon);
        last.Children.Add(_message);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        row.Children.Add(_scene);
        Grid.SetColumn(last, 1);
        row.Children.Add(last);
        (Child, Background, Height, Padding, BorderBrush, BorderThickness) = (row, ShellTheme.ChromeDark, 24, new Thickness(10, 0), ShellTheme.Line, new Thickness(0, 1, 0, 0));
    }

    public void Show(ShellState state)
    {
        _scene.Text = state.SceneName;
        if (ReferenceEquals(state.LastLog, _shown) || state.LastLog is not { } entry)
        {
            return;
        }

        _shown = entry;
        var firstLine = entry.Message.Split('\n', 2)[0];
        _message.Text = firstLine;
        ToolTip.SetTip(_message, entry.Exception is { } ex ? $"{entry.Message}\n{ex.Message}" : entry.Message);
        (_icon.Text, _icon.Foreground) = entry.Level switch
        {
            >= LogLevel.Error => (Icons.CircleAlert, ShellTheme.Error),
            LogLevel.Warning => (Icons.TriangleAlert, ShellTheme.Warning),
            _ => (Icons.Info, ShellTheme.Muted),
        };
    }
}

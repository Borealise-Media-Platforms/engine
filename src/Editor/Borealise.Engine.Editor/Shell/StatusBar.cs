// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor.Shell;

/// <summary>The line along the window's bottom: the open scene, and the editor's last message, cut where the window ends (its level as an icon in color; the whole message on hover).</summary>
internal sealed class StatusBar : Border
{
    private readonly TextBlock _scene = new() { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 300, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private readonly TextBlock _icon = new() { FontFamily = ShellTheme.IconFont, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBlock _message = new() { FontSize = 12, Foreground = ShellTheme.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private Core.Logging.LogEntry? _shown;

    public StatusBar()
    {
        // The message gets what the scene's name leaves, and no more: in a stack it had all the width it wanted and pushed itself out of the window.
        var last = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(_message, 1);
        last.Children.AddRange([_icon, _message]);
        _scene.Margin = new Thickness(0, 0, 16, 0);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(last, 1);
        row.Children.AddRange([_scene, last]);
        (Child, Background, Height, Padding, BorderBrush, BorderThickness) = (row, ShellTheme.ChromeDark, 24, new Thickness(10, 0), ShellTheme.Line, new Thickness(0, 1, 0, 0));
    }

    public void Show(ShellState state)
    {
        _scene.Text = state.SceneName;
        ToolTip.SetTip(_scene, state.SceneName);
        if (ReferenceEquals(state.LastLog, _shown) || state.LastLog is not { } entry)
        {
            return;
        }

        _shown = entry;
        var firstLine = entry.Message.Split('\n', 2)[0];
        _message.Text = firstLine;
        ToolTip.SetTip(_message, entry.Exception is { } ex ? $"{entry.Message}\n{ex.Message}" : entry.Message);
        _icon.Text = Logs.ConsoleRow.IconOf(entry.Level);
        _icon.Foreground = entry.Level switch
        {
            >= LogLevel.Error => ShellTheme.Error,
            LogLevel.Warning => ShellTheme.Warning,
            _ => ShellTheme.Muted,
        };
    }
}

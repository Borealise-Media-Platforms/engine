// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Logs;

/// <summary>
/// The engine and game log, as the ImGui Console had it: clear, Info / Warnings / Errors with their counts, a filter
/// over message, logger and call site, and the levels per logger (<see cref="ConsoleLevels"/>). Each line shows its time,
/// level, the class and method that logged it and the message; hover for logger, namespace, file:line and the exception.
/// New lines are followed while the list is scrolled to the bottom.
/// </summary>
internal sealed class ConsoleView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly ToggleButton _info = Level("Info"), _warnings = Level("Warnings"), _errors = Level("Errors");
    private readonly TextBox _filter = new() { PlaceholderText = "Filter (text, namespace, class...)", Width = 260, FontSize = 12, MinHeight = 24 };
    private readonly ListBox _lines = new() { Background = ShellTheme.ChromeDark, FontFamily = ShellTheme.CodeFont, FontSize = 12, SelectionMode = SelectionMode.Multiple };
    private LogEntry? _last;
    private int _count = -1;
    private string _filtered = "";
    private (bool, bool, bool) _levels;

    public ConsoleView(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(6, 4) };
        var levels = ShellTheme.IconButton(Icons.Filter, "Log levels per category", () => { }, 26);
        levels.Flyout = new Flyout { Content = new ConsoleLevels(editor), Placement = PlacementMode.BottomEdgeAlignedLeft };
        bar.Children.AddRange([ShellTheme.IconButton(Icons.Trash2, "Clear the console", () => Context.Logs.Clear(), 26), _info, _warnings, _errors, _filter, levels]);
        SetDock(bar, Avalonia.Controls.Dock.Top);
        _lines.Styles.Add(ShellTheme.CompactItems());
        _lines.ItemTemplate = new FuncDataTemplate<LogEntry?>((entry, _) => entry is null ? new TextBlock() : Line(entry)); // null while a container is recycled
        _lines.KeyDown += (_, e) =>
        {
            if (e is { Key: Avalonia.Input.Key.C, KeyModifiers: Avalonia.Input.KeyModifiers.Control })
            {
                Copy(selected: true);
                e.Handled = true; // the lines, not the selected object
            }
        };
        var copy = Item("Copy", () => Copy(selected: true));
        copy.InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.C, Avalonia.Input.KeyModifiers.Control);
        _lines.ContextMenu = new ContextMenu { Items = { copy, Item("Copy All", () => Copy(selected: false)), new Separator(), Item("Clear", () => Context.Logs.Clear()) } };
        Children.AddRange([bar, _lines]);
    }

    public override string Title => "Console";

    private EditorContext Context => _editor.ShellContext;

    public override string Icon => Icons.Terminal;

    public override void Show()
    {
        var entries = Context.Logs.Snapshot();
        var last = entries.Count > 0 ? entries[^1] : null;
        var levels = (_info.IsChecked == true, _warnings.IsChecked == true, _errors.IsChecked == true);
        var filter = _filter.Text?.Trim() ?? "";
        if (ReferenceEquals(last, _last) && entries.Count == _count && levels == _levels && filter == _filtered)
        {
            return;
        }

        (_last, _count, _levels, _filtered) = (last, entries.Count, levels, filter);
        _info.Content = $"Info ({entries.Count(e => e.Level < LogLevel.Warning)})";
        _warnings.Content = $"Warnings ({entries.Count(e => e.Level == LogLevel.Warning)})";
        _errors.Content = $"Errors ({entries.Count(e => e.Level > LogLevel.Warning)})";
        var follow = _lines.Scroll is not { } scroll || scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 4;
        var shown = entries.Where(e => Shows(e, levels) && Matches(e, filter)).ToArray();
        var selected = _lines.SelectedItems?.OfType<LogEntry>().ToHashSet(ReferenceEqualityComparer.Instance) ?? [];
        _lines.ItemsSource = shown;
        foreach (var entry in shown.Where(selected.Contains)) // a new line must not take the selection away
        {
            _lines.SelectedItems?.Add(entry);
        }

        if (follow && shown.Length > 0)
        {
            _lines.ScrollIntoView(shown.Length - 1);
        }
    }

    /// <summary>Whether a line passes the level switches (Info covers Trace and Debug too).</summary>
    public static bool Shows(LogEntry entry, (bool Info, bool Warnings, bool Errors) levels)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Level switch
        {
            < LogLevel.Warning => levels.Info,
            LogLevel.Warning => levels.Warnings,
            _ => levels.Errors,
        };
    }

    /// <summary>Whether a line matches the filter: in its message, logger or call site, ignoring case.</summary>
    public static bool Matches(LogEntry entry, string filter)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return filter.Length == 0
            || entry.Message.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || entry.Category.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || (entry.Source?.ToString().Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private void Copy(bool selected)
    {
        var lines = _lines.Items.OfType<LogEntry>().Where(e => !selected || _lines.SelectedItems?.Contains(e) == true).Select(Text).ToArray();
        if (lines.Length > 0)
        {
            Context.Window.ClipboardText = string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>A line as it is copied: what the list shows, then the exception, which the list only has in its tooltip.</summary>
    public static string Text(LogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Shown(entry) + (entry.Exception is { } exception ? Environment.NewLine + exception : "");
    }

    private static string Shown(LogEntry entry)
    {
        var source = entry.Source is { } site ? $"{site.Class}.{site.Method}" : entry.Category;
        return string.Create(CultureInfo.InvariantCulture, $"[{entry.Timestamp.ToLocalTime():HH:mm:ss}] {LogFormat.Level(entry.Level)} {source}: {entry.Message}");
    }

    private static MenuItem Item(string header, Action run)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => run();
        return item;
    }

    private static TextBlock Line(LogEntry entry)
    {
        var line = new TextBlock
        {
            Text = Shown(entry),
            Foreground = entry.Level switch
            {
                <= LogLevel.Debug => ShellTheme.Muted,
                < LogLevel.Warning => ShellTheme.Text,
                LogLevel.Warning => ShellTheme.Warning,
                _ => ShellTheme.Error,
            },
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(line, Details(entry));
        return line;
    }

    private static string Details(LogEntry entry)
    {
        var lines = new List<string> { $"Logger: {entry.Category}" };
        if (entry.Source is { } site)
        {
            lines.Add($"Namespace: {(site.Namespace.Length == 0 ? "(global)" : site.Namespace)}");
            lines.Add($"Class: {site.Class}");
            lines.Add($"Method: {site.Method}");
            if (site.File is { Length: > 0 } file)
            {
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"At: {file}:{site.Line}"));
            }
        }

        if (entry.EventId.Id != 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Event: {entry.EventId.Id}"));
        }

        lines.Add(entry.Message);
        if (entry.Exception is { } exception)
        {
            lines.Add(exception.ToString());
        }

        return string.Join('\n', lines);
    }

    private static ToggleButton Level(string name) => new() { Content = name, IsChecked = true, FontSize = 12, MinHeight = 24, Padding = new Thickness(8, 2), Focusable = false };
}

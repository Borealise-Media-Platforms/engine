// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Logs;

/// <summary>
/// The engine and game log, as the ImGui Console had it: clear, Info / Warnings / Errors with their counts, a filter
/// over message, logger and call site, and the levels per logger (<see cref="ConsoleLevels"/>). Each line shows its time,
/// level, the class and method that logged it and the message; hover for logger, namespace, file:line and the exception.
/// New lines are followed while the list is scrolled to the bottom. A message that repeats stays on one line with a count, and a double click
/// opens the script it is about. The lines are <see cref="ConsoleLog"/>'s: only what is new goes into the list, however much a game logs.
/// </summary>
internal sealed class ConsoleView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly ToggleButton _info = Level("Info"), _warnings = Level("Warnings"), _errors = Level("Errors");
    private readonly TextBox _filter = new() { PlaceholderText = "Filter (text, namespace, class...)", HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 0, FontSize = 12, MinHeight = 24 };
    private readonly ListBox _lines = new() { Background = ShellTheme.ChromeDark, FontFamily = ShellTheme.CodeFont, FontSize = 12, SelectionMode = SelectionMode.Multiple };
    private readonly ToggleButton _collapse, _clearOnPlay, _pauseOnError;
    private readonly AvaloniaList<ConsoleLine> _shown = [];
    private readonly TextBlock _hint = new() { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly EmptyState _none; // every message is hidden by what the bar filters
    private ConsoleLog? _log;
    private bool _follows = true; // until the user scrolls up
    private (int, int, int) _counted = (-1, -1, -1);
    private DateTime _hintUntil;

    public ConsoleView(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        var levels = ShellTheme.IconButton(Icons.Filter, "Log levels per category", () => { }, 26);
        levels.Flyout = new Flyout { Content = new ConsoleLevels(editor), Placement = PlacementMode.BottomEdgeAlignedLeft };
        _collapse = ShellTheme.Toggle(Icons.ListCollapse, "Collapse: a message that repeats stays on one line, with a count", () => Set(p => p.Console.Collapse = !p.Console.Collapse), 26);
        _clearOnPlay = ShellTheme.Toggle(Icons.BrushCleaning, "Clear on Play: the console starts empty with every Play", () => Set(p => p.ClearConsoleOnPlay = !p.ClearConsoleOnPlay), 26);
        _pauseOnError = ShellTheme.Toggle(Icons.OctagonPause, "Pause on error: the game waits when an error is logged (off: it goes on)", () => Set(p => p.PauseOnError = !p.PauseOnError), 26);
        _info.Click += (_, _) => Set(p => p.Console.Info = !p.Console.Info);
        _warnings.Click += (_, _) => Set(p => p.Console.Warnings = !p.Console.Warnings);
        _errors.Click += (_, _) => Set(p => p.Console.Errors = !p.Console.Errors);
        var bar = new ToolBar(6) { Margin = new Thickness(0, 4, 6, 4) }
            .Add(ShellTheme.IconButton(Icons.Trash2, "Clear the console", () => Context.Logs.Clear(), 26), ToolFit.Always)
            .Add(_clearOnPlay, rank: 1).Add(_pauseOnError, rank: 1).Add(_collapse, rank: 2)
            .Add(_info, rank: 4).Add(_warnings, rank: 5).Add(_errors, rank: 6)
            .Add(_filter, ToolFit.Always, full: 260, least: 110)
            .Add(levels, rank: 3)
            .Add(_hint, rank: 7, least: 60);
        SetDock(bar, Avalonia.Controls.Dock.Top);
        _lines.Styles.Add(ShellTheme.CompactItems());
        _lines.ItemsSource = _shown;
        _lines.ItemTemplate = new FuncDataTemplate<ConsoleLine?>((line, _) => line is null ? new TextBlock() : new ConsoleRow(line)); // null while a container is recycled
        _lines.AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) => _follows = e.OffsetDelta.Y == 0 || e.ExtentDelta.Y != 0 ? _follows : AtEnd);
        _lines.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is ConsoleLine line)
            {
                Open(line);
            }
        };
        _lines.KeyDown += (_, e) =>
        {
            if (e is { Key: Avalonia.Input.Key.C, KeyModifiers: Avalonia.Input.KeyModifiers.Control })
            {
                Copy(selected: true);
                e.Handled = true; // the lines, not the selected object
            }
            else if (e is { Key: Avalonia.Input.Key.Enter, KeyModifiers: Avalonia.Input.KeyModifiers.None } && _lines.SelectedItem is ConsoleLine line)
            {
                Open(line);
                e.Handled = true;
            }
        };
        var copy = Item("Copy", () => Copy(selected: true));
        copy.InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.C, Avalonia.Input.KeyModifiers.Control);
        var open = new MenuItem { Header = "Open" };
        _lines.ContextMenu = new ContextMenu { Items = { open, new Separator(), copy, Item("Copy All", () => Copy(selected: false)), new Separator(), Item("Clear", () => Context.Logs.Clear()) } };
        _lines.ContextMenu.Opening += (_, _) => OfferPlaces(open);
        _none = new EmptyState(Icons.Filter, "") { IsVisible = false }.With("Show all", () =>
        {
            _filter.Text = "";
            Set(p => (p.Console.Info, p.Console.Warnings, p.Console.Errors) = (true, true, true));
        });
        Children.AddRange([bar, new Grid { Children = { _lines, _none } }]);
    }

    public override string Title => "Console";

    private EditorContext Context => _editor.ShellContext;

    public override string Icon => Icons.Terminal;

    public override void Show()
    {
        _log ??= new ConsoleLog(Context.Logs);
        var preferences = Context.Preferences;
        _collapse.Show(preferences.Console.Collapse);
        _clearOnPlay.Show(preferences.ClearConsoleOnPlay);
        _pauseOnError.Show(preferences.PauseOnError);
        _info.Show(preferences.Console.Info);
        _warnings.Show(preferences.Console.Warnings);
        _errors.Show(preferences.Console.Errors);
        var news = _log.Update(new ConsoleFilter(preferences.Console.Info, preferences.Console.Warnings, preferences.Console.Errors, _filter.Text?.Trim() ?? "", preferences.Console.Collapse));
        if ((_log.Infos, _log.Warnings, _log.Errors) is var counts && counts != _counted)
        {
            _counted = counts;
            _info.Content = $"Info ({counts.Infos})";
            _warnings.Content = $"Warnings ({counts.Warnings})";
            _errors.Content = $"Errors ({counts.Errors})";
        }

        if (_hint.Text is { Length: > 0 } && DateTime.UtcNow > _hintUntil)
        {
            _hint.Text = "";
        }

        if (news is { All: false, Gone: 0, Added.Count: 0 })
        {
            ShowNone();
            Follow();
            return;
        }

        if (news.All)
        {
            _shown.Clear();
        }
        else if (news.Gone > 0)
        {
            _shown.RemoveRange(0, news.Gone);
        }

        _shown.AddRange(news.Added);
        ShowNone();
        Follow();
    }

    private void ShowNone()
    {
        var hidden = _shown.Count > 0 || _log is null ? 0 : _log.Infos + _log.Warnings + _log.Errors;
        _none.Show(hidden > 0);
        _none.Words = $"{Words.Count(hidden, "message")} hidden by the filter.";
    }

    private bool AtEnd => _lines.Scroll is not { } scroll || scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 4;

    /// <summary>Also without anything new: lines that came while the tab was hidden have no height until it is shown.</summary>
    private void Follow()
    {
        if (_follows && _shown.Count > 0 && !AtEnd)
        {
            _lines.ScrollIntoView(_shown.Count - 1);
        }
    }

    private void Set(Action<EditorPreferences> change)
    {
        change(Context.Preferences);
        _editor.ShellSavePreferences();
        Show();
    }

    private IReadOnlyList<LogPlace> PlacesOf(ConsoleLine line) => LogPlaces.Of(line.Entry, Context.Session.Project.RootDirectory, asset => Context.Session.Assets.Get(asset) is { } record ? Path.Combine(Context.Session.Assets.AssetsDirectory, record.Path) : null);

    private void Open(ConsoleLine line)
    {
        if (PlacesOf(line) is [var place, ..])
        {
            _editor.ShellOpenPlace(place);
        }
        else
        {
            _hint.Text = "This message has no file here to open.";
            _hintUntil = DateTime.UtcNow.AddSeconds(4);
        }
    }

    /// <summary>The menu's Open: the file and line, or a list of them when the message has a call stack.</summary>
    private void OfferPlaces(MenuItem open)
    {
        var places = _lines.SelectedItem is ConsoleLine line ? PlacesOf(line) : [];
        open.Items.Clear();
        open.IsEnabled = places.Count > 0;
        foreach (var place in places.Take(12))
        {
            open.Items.Add(Item(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(place.File).Replace("_", "__", StringComparison.Ordinal)}, line {place.Line}"), () => _editor.ShellOpenPlace(place)));
        }
    }

    /// <summary>Whether a line passes the level switches (Info covers Trace and Debug too).</summary>
    public static bool Shows(LogEntry entry, (bool Info, bool Warnings, bool Errors) levels)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new ConsoleFilter(levels.Info, levels.Warnings, levels.Errors, "", false).Shows(entry);
    }

    /// <summary>Whether a line matches the filter: in its message, logger or call site, ignoring case.</summary>
    public static bool Matches(LogEntry entry, string filter)
    {
        return ConsoleFilter.Matches(entry, filter);
    }

    private void Copy(bool selected)
    {
        var lines = _shown.Where(l => !selected || _lines.SelectedItems?.Contains(l) == true).Select(l => Text(l.Entry)).ToArray();
        if (lines.Length > 0)
        {
            Context.Window.ClipboardText = string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>A line as it is copied: what the list shows, then the whole exception, of which the list only has the message.</summary>
    public static string Text(LogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Shown(entry) + (entry.Exception is { } exception ? Environment.NewLine + exception : "");
    }

    internal static string Shown(LogEntry entry)
    {
        var source = entry.Source is { } site ? $"{site.Class}.{site.Method}" : entry.Category;
        return string.Create(CultureInfo.InvariantCulture, $"[{entry.Timestamp.ToLocalTime():HH:mm:ss}] {LogFormat.Level(entry.Level)} {source}: {entry.Message}{(entry.Exception is { } e ? $" ({e.GetType().Name}: {e.Message.Split('\n')[0].TrimEnd()})" : "")}");
    }

    private static MenuItem Item(string header, Action run)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => run();
        return item;
    }

    internal static string Details(LogEntry entry)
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

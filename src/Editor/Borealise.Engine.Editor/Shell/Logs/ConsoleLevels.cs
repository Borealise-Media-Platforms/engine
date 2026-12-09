// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Shell.Logs;

/// <summary>
/// The Console's log levels: the default level, call sites on or off, a rule per logger (a rule covers every logger
/// below that name; the longest name wins), adding a rule for a known logger or namespace or a typed name, and saving
/// them to <c>Settings/logging.json</c>. Rebuilt each time it opens, from the hub's current rules.
/// </summary>
internal sealed class ConsoleLevels : StackPanel
{
    private static readonly string[] LevelNames = [.. Enum.GetNames<LogLevel>()];
    private readonly EditorApp _editor;

    public ConsoleLevels(EditorApp editor)
    {
        _editor = editor;
        Spacing = 6;
        Width = 420;
        AttachedToVisualTree += (_, _) => Rebuild();
    }

    private EditorContext Context => _editor.ShellContext;

    /// <summary>Every known logger and each of its namespace prefixes, so a whole namespace can get one rule.</summary>
    public static IEnumerable<string> Candidates(IEnumerable<string> loggers, IReadOnlyDictionary<string, LogLevel> rules) =>
        loggers.SelectMany(name =>
            {
                var parts = name.Split('.');
                return parts.Select((_, i) => string.Join('.', parts.Take(i + 1)));
            })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => !rules.ContainsKey(name))
            .Order(StringComparer.OrdinalIgnoreCase);

    private void Rebuild()
    {
        var hub = Context.LogHub;
        var levels = hub.Levels;
        Children.Clear();
        Children.Add(new TextBlock { Text = "A rule applies to the logger and every logger below it; the longest name wins.", TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 12 });
        Children.Add(Row("Default", Choose(levels.Default, level => levels.Default = level)));
        var callSites = new CheckBox { Content = "Record class/method for every message (stack walk)", IsChecked = hub.CaptureCallSites, FontSize = 12 };
        callSites.Click += (_, _) => hub.CaptureCallSites = callSites.IsChecked == true;
        Children.Add(callSites);
        Children.Add(new TextBlock { Text = "Rules", FontWeight = Avalonia.Media.FontWeight.SemiBold, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });
        foreach (var (name, level) in levels.Rules.OrderBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
        {
            var remove = ShellTheme.IconButton(Icons.X, "Remove the rule", () =>
            {
                levels.Remove(name);
                Rebuild();
            }, 24);
            var row = Row(name, Choose(level, chosen => levels.Set(name, chosen)));
            row.Children.Add(remove);
            Children.Add(row);
        }

        var known = new ComboBox { PlaceholderText = "Add rule for a logger...", ItemsSource = Candidates(hub.Names, levels.Rules).ToArray(), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch };
        known.SelectionChanged += (_, _) =>
        {
            if (known.SelectedItem is string name)
            {
                levels.Set(name, LogLevel.Debug);
                Rebuild();
            }
        };
        var typed = new TextBox { PlaceholderText = "or type a name (Game.Player)", FontSize = 12, Width = 300 };
        var add = new Button { Content = "Add", FontSize = 12 };
        add.Click += (_, _) =>
        {
            if (typed.Text?.Trim() is { Length: > 0 } name)
            {
                levels.Set(name, LogLevel.Debug);
                Rebuild();
            }
        };
        var typedRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        typedRow.Children.AddRange([typed, add]);
        var status = new TextBlock { FontSize = 12, Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var save = new Button { Content = "Save to Settings/logging.json", FontSize = 12 };
        save.Click += (_, _) =>
        {
            try
            {
                LoggingSettings.From(hub).Save(LoggingSettings.PathFor(Context.Session.Project));
                status.Text = "";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                status.Text = ex.Message;
            }
        };
        Children.AddRange([known, typedRow, save, status]);
    }

    private static ComboBox Choose(LogLevel current, Action<LogLevel> set)
    {
        var combo = new ComboBox { ItemsSource = LevelNames, SelectedItem = current.ToString(), FontSize = 12, Width = 130 };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string name)
            {
                set(Enum.Parse<LogLevel>(name));
            }
        };
        return combo;
    }

    private static StackPanel Row(string label, Control editor)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.AddRange([editor, new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }]);
        return row;
    }
}

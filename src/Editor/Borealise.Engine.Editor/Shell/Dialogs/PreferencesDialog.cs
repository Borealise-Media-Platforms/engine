// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia.Controls;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Edit > Preferences: the external script editor and where the tools open (saved for the user, not the project), as the ImGui window had it.</summary>
internal sealed class PreferencesDialog : ShellDialog
{
    private static readonly string Code = OperatingSystem.IsWindows() ? "Code.exe" : "The program code";
    private readonly EditorContext _context;
    private readonly ComboBox _kind = new() { ItemsSource = new[] { OperatingSystem.IsWindows() ? "System default (the app Windows opens the file type with)" : "System default (the app your desktop opens the file type with)", "Visual Studio Code", "Custom program" }, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
    private readonly StackPanel _details = new() { Spacing = 6 };
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public PreferencesDialog(EditorContext context, Docking.CenterTabs tools)
        : base("Preferences", 620)
    {
        _context = context;
        var preferences = context.Preferences;
        _kind.SelectedIndex = (int)preferences.ExternalEditor;
        _kind.SelectionChanged += (_, _) =>
        {
            preferences.ExternalEditor = (ExternalEditorKind)_kind.SelectedIndex;
            Save();
            ShowDetails();
        };
        var external = new CheckBox { Content = "Double-click opens scripts (C#, .brlss) in the external editor", IsChecked = preferences.OpenScriptsExternally };
        external.IsCheckedChanged += (_, _) =>
        {
            preferences.OpenScriptsExternally = external.IsChecked == true;
            Save();
        };
        ShowDetails();
        Content = Body(
            new TextBlock { Text = "External script editor", FontWeight = Avalonia.Media.FontWeight.SemiBold },
            _kind,
            _details,
            external,
            Note("Off: they open in the Script Editor. Either way, right-click a script for both."),
            new TextBlock { Text = "Tools", FontWeight = Avalonia.Media.FontWeight.SemiBold },
            Places(tools),
            Note("A right-click on a tool's tab does the same."),
            _error);
        _error.Text = context.ExternalEditorError;
    }

    /// <summary>A tab or a window of its own, for each tool.</summary>
    private static Grid Places(Docking.CenterTabs tools)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("200,220"), RowSpacing = 4 };
        foreach (var panel in tools.Panels)
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = new TextBlock { Text = panel.Title, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            var where = new ComboBox { ItemsSource = new[] { "A tab", "Its own window" }, SelectedIndex = tools.HasOwnWindow(panel) ? 1 : 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
            where.SelectionChanged += (_, _) => tools.SetOwnWindow(panel, where.SelectedIndex == 1);
            Grid.SetRow(name, row);
            Grid.SetRow(where, row);
            Grid.SetColumn(where, 1);
            grid.Children.AddRange([name, where]);
        }

        return grid;
    }

    private void ShowDetails()
    {
        var preferences = _context.Preferences;
        _details.Children.Clear();
        switch (preferences.ExternalEditor)
        {
            case ExternalEditorKind.VisualStudioCode:
                var found = ExternalEditor.FindVisualStudioCode();
                _details.Children.Add(Note(found is null ? $"{Code} was not found automatically: set it below." : $"Found: {found}"));
                _details.Children.Add(Field(preferences.VisualStudioCodePath, $"{Code} (empty: found automatically)", v => preferences.VisualStudioCodePath = v.Trim().Trim('"')));
                _details.Children.Add(Note("Opens the project folder with the file at its line: C# gets VS Code's IntelliSense from the scripts project."));
                break;
            case ExternalEditorKind.Custom:
                _details.Children.Add(Field(preferences.CustomEditorPath, OperatingSystem.IsWindows() ? @"Program (e.g. C:\Program Files\Notepad++\notepad++.exe)" : "Program (e.g. /usr/bin/kate)", v => preferences.CustomEditorPath = v.Trim().Trim('"')));
                _details.Children.Add(Field(preferences.CustomEditorArguments, "Arguments", v => preferences.CustomEditorArguments = v));
                _details.Children.Add(Note("{file}, {line}, {column} and {project} are replaced. Quote them: \"{file}\" -n{line}"));
                break;
            default:
                break;
        }
    }

    private TextBox Field(string value, string hint, Action<string> set)
    {
        var box = new TextBox { Text = value, PlaceholderText = hint };
        box.TextChanged += (_, _) =>
        {
            set(box.Text ?? "");
            Save();
        };
        return box;
    }

    private void Save()
    {
        try
        {
            _context.Preferences.Save(EditorPreferences.DefaultFile);
            _error.Text = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _error.Text = $"Preferences not saved: {ex.Message}";
        }
    }
}

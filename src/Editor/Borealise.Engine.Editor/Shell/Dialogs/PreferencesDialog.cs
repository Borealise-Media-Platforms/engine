// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// Edit > Preferences: the user's settings of the editor (not of the project), a page for each part of it. A change works at
/// once and is saved; every page can go back to how it came.
/// </summary>
internal sealed class PreferencesDialog : ShellDialog
{
    private static readonly int[] Rates = [0, 144, 120, 60, 30];
    private static readonly int[] BackgroundRates = [0, 30, 15, 5];
    private static readonly string Code = OperatingSystem.IsWindows() ? "Code.exe" : "The program code";
    private readonly EditorApp _editor;
    private readonly EditorContext _context;
    private readonly Docking.CenterTabs _tools;
    private readonly ContentControl _page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top };
    private readonly StackPanel _details = new() { Spacing = 6 };
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    public PreferencesDialog(EditorApp editor, Docking.CenterTabs tools)
        : base("Preferences", 760)
    {
        (_editor, _context, _tools) = (editor, editor.ShellContext, tools);
        (string Name, Func<Control[]> Build, Action? Reset)[] pages =
        [
            ("General", General, () =>
            {
                var fresh = new EditorPreferences();
                (Now.FrameRate, Now.BackgroundFrameRate, Now.UndoSteps, Now.RecoverySeconds) = (fresh.FrameRate, fresh.BackgroundFrameRate, fresh.UndoSteps, fresh.RecoverySeconds);
            }),
            ("Scene view", Scene, () => Now.Scene = new ScenePreferences()),
            ("Play Mode", Play, () => (Now.ClearConsoleOnPlay, Now.PauseOnError, Now.PauseInBackground) = (false, false, false)),
            ("Scripts", Scripts, () => (Now.CompileOnSave, Now.ReloadInPlay, Now.OpenScriptsExternally, Now.ExternalEditor) = (true, ReloadInPlay.GoOn, false, ExternalEditorKind.SystemDefault)),
            ("Script Editor", CodeEditor, () => Now.Code = new CodePreferences()),
            ("Tool windows", Tools, null),
        ];
        var list = new ListBox { ItemsSource = pages.Select(p => p.Name).ToArray(), Width = 150, Background = ShellTheme.ChromeDark, VerticalAlignment = VerticalAlignment.Stretch };
        list.SelectionChanged += (_, _) => Show(pages[Math.Max(0, list.SelectedIndex)]);
        var right = new DockPanel { Margin = new Thickness(16), Height = 440 };
        DockPanel.SetDock(_error, Dock.Bottom);
        right.Children.AddRange([_error, new ScrollViewer { Content = _page }]);
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(right, 1);
        columns.Children.AddRange([list, right]);
        Content = columns;
        _error.Text = _context.ExternalEditorError;
        list.SelectedIndex = 0;
    }

    private EditorPreferences Now => _context.Preferences;

    private void Show((string Name, Func<Control[]> Build, Action? Reset) page)
    {
        _editor.ShellKeepSceneSettings(); // the scene bar may have changed them
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 12, 0) };
        panel.Children.AddRange(page.Build());
        if (page.Reset is { } reset)
        {
            var defaults = new Button { Content = "Back to defaults", Margin = new Thickness(0, 12, 0, 0) };
            defaults.Click += (_, _) =>
            {
                reset();
                Changed();
                Show(page);
            };
            panel.Children.Add(defaults);
        }

        _page.Content = panel;
    }

    private Control[] General() =>
    [
        SettingsRows.Section("Drawing"),
        Rate("In front", Rates, "As the screen", Now.FrameRate, v => Now.FrameRate = v),
        Rate("In the background", BackgroundRates, "As in front", Now.BackgroundFrameRate, v => Now.BackgroundFrameRate = v),
        Note("Pictures a second. Fewer use less power and keep a laptop cool. In the background: while another program is in front and no game plays."),
        SettingsRows.Section("Your work"),
        SettingsRows.Number("Undo steps", Now.UndoSteps, 10, 1000, Set(v => Now.UndoSteps = (int)v), 10),
        SettingsRows.Number("Copy every (seconds)", Now.RecoverySeconds, 10, 3600, Set(v => Now.RecoverySeconds = (int)v), 10),
        Note("Unsaved work is copied aside. The copy is offered at the next start when the editor or the computer went down. It is also made before every Play."),
    ];

    private Control[] Scene() =>
    [
        SettingsRows.Section("Mouse"),
        SettingsRows.Slider("Zoom speed", Now.Scene.ZoomSpeed, 0.1f, 5, v => SetScene(s => s.ZoomSpeed = v)),
        SettingsRows.Check("Turn the wheel's direction around", Now.Scene.InvertWheel, v => SetScene(s => s.InvertWheel = v)),
        SettingsRows.Slider("Fly speed (3D)", Now.Scene.FlySpeed, 0.1f, 10, v => SetScene(s => s.FlySpeed = v)),
        SettingsRows.Section("Grid steps"),
        SettingsRows.Number("Move", Now.Scene.MoveStep, 0.01, 100, v => SetScene(s => s.MoveStep = (float)v), 0.05),
        SettingsRows.Number("Rotate (degrees)", Now.Scene.RotateStep, 1, 180, v => SetScene(s => s.RotateStep = (float)v)),
        SettingsRows.Number("Scale", Now.Scene.ScaleStep, 0.01, 10, v => SetScene(s => s.ScaleStep = (float)v), 0.01),
        Note("Used while Ctrl is held, or always with the magnet in the toolbar."),
        SettingsRows.Section("Shown"),
        SettingsRows.Check("Snap to the edges and middles of other objects (2D)", Now.Scene.SnapToObjects, v => SetScene(s => s.SnapToObjects = v)),
        SettingsRows.Check("Gizmos", Now.Scene.ShowGizmos, v => SetScene(s => s.ShowGizmos = v)),
        SettingsRows.Check("Grid (3D)", Now.Scene.ShowGrid, v => SetScene(s => s.ShowGrid = v)),
        Note("The bar over the scene changes the same settings, and the editor remembers them."),
    ];

    private Control[] Play() =>
    [
        SettingsRows.Check("Clear the Console when the game starts", Now.ClearConsoleOnPlay, Set<bool>(v => Now.ClearConsoleOnPlay = v)),
        SettingsRows.Check("Pause the game when an error is logged", Now.PauseOnError, Set<bool>(v => Now.PauseOnError = v)),
        SettingsRows.Check("Pause the game while another program is in front", Now.PauseInBackground, Set<bool>(v => Now.PauseInBackground = v)),
    ];

    private Control[] Scripts()
    {
        var kind = new ComboBox { ItemsSource = new[] { OperatingSystem.IsWindows() ? "System default (the app Windows opens the file type with)" : "System default (the app your desktop opens the file type with)", "Visual Studio Code", "Custom program" }, SelectedIndex = (int)Now.ExternalEditor, HorizontalAlignment = HorizontalAlignment.Stretch };
        kind.SelectionChanged += (_, _) =>
        {
            Now.ExternalEditor = (ExternalEditorKind)Math.Max(0, kind.SelectedIndex);
            Changed();
            ShowDetails();
        };
        (_details.Parent as Panel)?.Children.Remove(_details); // from the page as it was before
        ShowDetails();
        return
        [
            SettingsRows.Section("C#"),
            SettingsRows.Check("Compile as soon as a file is saved", Now.CompileOnSave, Set<bool>(v => Now.CompileOnSave = v)),
            Note("Off: at Play, and with Recompile in the menu."),
            SettingsRows.Combo("While the game plays", ["It goes on with the new code", "It starts over", "New code waits for Stop"], (int)Now.ReloadInPlay, Set<int>(i => Now.ReloadInPlay = (ReloadInPlay)i)),
            SettingsRows.Section("External script editor"),
            kind,
            _details,
            SettingsRows.Check("Double-click opens scripts (C#, .brlss) in the external editor", Now.OpenScriptsExternally, Set<bool>(v => Now.OpenScriptsExternally = v)),
            Note("Off: they open in the Script Editor. Either way, right-click a script for both."),
        ];
    }

    private Control[] CodeEditor() =>
    [
        SettingsRows.Number("Letter size", Now.Code.FontSize, 8, 40, Set(v => Now.Code.FontSize = (int)v)),
        SettingsRows.Number("Tab size", Now.Code.TabSize, 1, 16, Set(v => Now.Code.TabSize = (int)v)),
        SettingsRows.Check("Tab writes a tab character, not spaces", Now.Code.KeepTabs, Set<bool>(v => Now.Code.KeepTabs = v)),
        SettingsRows.Check("Line numbers", Now.Code.LineNumbers, Set<bool>(v => Now.Code.LineNumbers = v)),
        SettingsRows.Check("Wrap long lines", Now.Code.WrapLines, Set<bool>(v => Now.Code.WrapLines = v)),
        SettingsRows.Check("Mark the line the cursor is in", Now.Code.HighlightLine, Set<bool>(v => Now.Code.HighlightLine = v)),
    ];

    /// <summary>A tab or a window of its own, for each tool.</summary>
    private Control[] Tools() =>
    [
        .. _tools.Panels.Select(panel => SettingsRows.Combo(panel.Title, ["A tab", "Its own window"], _tools.HasOwnWindow(panel) ? 1 : 0, i => _tools.SetOwnWindow(panel, i == 1))),
        Note("A right-click on a tool's tab does the same."),
    ];

    private Control Rate(string label, int[] rates, string none, int now, Action<int> set)
    {
        int[] choices = rates.Contains(now) ? rates : [.. rates, now]; // one written into the file by hand
        return SettingsRows.Combo(label, [.. choices.Select(r => r == 0 ? none : r.ToString(System.Globalization.CultureInfo.InvariantCulture))], Array.IndexOf(choices, now), Set<int>(i => set(choices[i])));
    }

    private void ShowDetails()
    {
        _details.Children.Clear();
        switch (Now.ExternalEditor)
        {
            case ExternalEditorKind.VisualStudioCode:
                var found = ExternalEditor.FindVisualStudioCode();
                _details.Children.Add(Note(found is null ? $"{Code} was not found automatically: set it below." : $"Found: {found}"));
                _details.Children.Add(Field(Now.VisualStudioCodePath, $"{Code} (empty: found automatically)", v => Now.VisualStudioCodePath = v.Trim().Trim('"')));
                _details.Children.Add(Note("Opens the project folder with the file at its line: C# gets VS Code's IntelliSense from the scripts project."));
                break;
            case ExternalEditorKind.Custom:
                _details.Children.Add(Field(Now.CustomEditorPath, OperatingSystem.IsWindows() ? @"Program (e.g. C:\Program Files\Notepad++\notepad++.exe)" : "Program (e.g. /usr/bin/kate)", v => Now.CustomEditorPath = v.Trim().Trim('"')));
                _details.Children.Add(Field(Now.CustomEditorArguments, "Arguments", v => Now.CustomEditorArguments = v));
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
            Changed();
        };
        return box;
    }

    private Action<double> Set(Action<double> set) => Set<double>(set);

    private Action<T> Set<T>(Action<T> set) => value =>
    {
        _editor.ShellKeepSceneSettings(); // everything is taken anew below: not what the scene bar changed since
        set(value);
        Changed();
    };

    private void SetScene(Action<ScenePreferences> set) => Set<bool>(_ => set(Now.Scene))(true);

    private void Changed()
    {
        _context.TellPreferencesChanged();
        try
        {
            Now.Save(EditorPreferences.DefaultFile);
            _error.Text = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _error.Text = $"Preferences not saved: {ex.Message}";
        }
    }
}

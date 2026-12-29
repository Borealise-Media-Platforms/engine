// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>
/// The Script Editor as a centre tab, as the ImGui panel had it: a tab per open script or text asset, Ctrl+S to save
/// (a .cs file is then recompiled and hot-reloaded), problems that jump to their line, "Open externally", the project's
/// C# files to pick from, and new components and missions from templates.
/// </summary>
internal sealed class ScriptEditorView : ShellPanel
{
    private readonly EditorApp _game;
    private readonly TabControl _tabs = new() { Padding = new Thickness(0) };
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, Margin = new Thickness(6, 2), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _empty = new() { Text = "Double-click a script or text asset in the Project panel, pick a C# script above, or create a new one.", Foreground = ShellTheme.Muted, Margin = new Thickness(8) };
    private readonly TextBox _newName = new() { PlaceholderText = "NewName", Width = 160 };
    private readonly ComboBox _csharp = new() { PlaceholderText = "C# scripts", Width = 200 };
    private bool _front;
    private DateTime _diskCheck;

    public ScriptEditorView(EditorApp game)
    {
        _game = game;
        var toolbar = new WrapPanel { ItemSpacing = 6, LineSpacing = 4, Margin = new Thickness(6, 4) };
        _csharp.DropDownOpened += (_, _) => _csharp.ItemsSource = CSharpFiles().Select(Path.GetFileName).ToList();
        _csharp.SelectionChanged += (_, _) =>
        {
            if (_csharp.SelectedIndex >= 0 && CSharpFiles().ElementAtOrDefault(_csharp.SelectedIndex) is { } file)
            {
                Open(file);
            }

            _csharp.SelectedIndex = -1;
        };
        toolbar.Children.AddRange([
            Button(Icons.Save, "Save (Ctrl+S)", SaveActive),
            Button(Icons.ExternalLink, "Open in the external editor (Edit > Preferences)", OpenExternally),
            _csharp, _newName,
            Button(Icons.Plus, "New C# component", () => Create(() => ScriptTemplates.CreateComponent(Context.Session.Project, _newName.Text?.Trim() ?? ""))),
            Button(Icons.Plus, "New mission", () => Create(() => ScriptTemplates.CreateMission(Context.Session.Project, _newName.Text?.Trim() ?? ""))),
        ]);
        SetDock(toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_error, Avalonia.Controls.Dock.Top);
        var pages = new Grid();
        pages.Children.AddRange([_empty, _tabs]);
        Children.AddRange([toolbar, _error, pages]);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.W && e.KeyModifiers == KeyModifiers.Control && Active is { } active)
            {
                Close(active);
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.S && e.KeyModifiers == KeyModifiers.Control)
            {
                SaveActive();
                e.Handled = true; // the file, not the scene
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Tell(null);
        ShowTabs();
        game.ShellMoved.Add((from, to) =>
        {
            foreach (var tab in _tabs.Items.OfType<ScriptTab>())
            {
                if (tab.Content is CodeDocumentView view && EditorFiles.After(view.Document.FullPath, Path.GetFullPath(from), Path.GetFullPath(to)) is { } now)
                {
                    view.Document.MovedTo(now);
                    ToolTip.SetTip(tab, now);
                    tab.ShowName();
                }
            }
        });
        game.ShellDrafts.Add(() => Views.Where(v => v.Document.IsDirty).Select(v => new Draft(v.Document.Name, () => Save(v), v.Document.FullPath, () => v.Document.TextForDisk)));
    }

    public override string Title => "Script Editor";

    public override bool HasOwnObjects => true;

    public override string Icon => Icons.FileCode;

    // Read when used: the editor creates them after the shell's window.
    private EditorContext Context => _game.ShellContext;

    private IEnumerable<CodeDocumentView> Views => _tabs.Items.OfType<TabItem>().Select(t => t.Content).OfType<CodeDocumentView>();

    private CodeDocumentView? Active => _tabs.SelectedItem is TabItem { Content: CodeDocumentView view } ? view : null;

    /// <summary>Opens a file in a tab (or shows its tab) and brings the editor forward.</summary>
    public void Open(string fullPath)
    {
        var path = Path.GetFullPath(fullPath);
        var tab = _tabs.Items.OfType<TabItem>().FirstOrDefault(t => t.Content is CodeDocumentView v && string.Equals(v.Document.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (tab is null)
        {
            ScriptDocument document;
            try
            {
                document = ScriptDocument.Open(path);
            }
            catch (IOException ex)
            {
                Tell(ex.Message);
                return;
            }

            var view = new CodeDocumentView(document, Problems, () => [.. ScriptSources.Files(Context.Session.Project).Where(f => !string.Equals(Path.GetFullPath(f), path, StringComparison.OrdinalIgnoreCase)).Select(File.ReadAllText)]);
            view.Take(Context.Preferences.Code);
            if (!_followsPreferences)
            {
                _followsPreferences = true;
                Context.PreferencesChanged += () =>
                {
                    foreach (var open in _tabs.Items.OfType<ScriptTab>())
                    {
                        open.View.Take(Context.Preferences.Code);
                    }
                };
            }

            tab = new ScriptTab(view, () => Close(view));
            view.Changed += () => ((ScriptTab)tab).ShowName();
            _tabs.Items.Add(tab);
        }

        _tabs.SelectedItem = tab;
        _front = true;
        ShowTabs();
    }

    private readonly Dictionary<CodeDocumentView, int> _goTo = []; // each when its tab is shown
    private bool _followsPreferences;

    /// <summary>Opens a file with the cursor at a line.</summary>
    public void Open(string fullPath, int line)
    {
        Open(fullPath);
        if (Active is { } view && string.Equals(view.Document.FullPath, Path.GetFullPath(fullPath), StringComparison.OrdinalIgnoreCase)) // it may not have opened
        {
            _goTo[view] = line;
        }
    }

    public override IReadOnlyList<OpenFile> OpenFiles => [.. Views.OrderBy(v => v == Active).Select(v => new OpenFile(v.Document.FullPath, _goTo.GetValueOrDefault(v, v.Line)))];

    public override void Reopen(IReadOnlyList<OpenFile> files)
    {
        foreach (var file in files)
        {
            Open(file.File, Math.Max(1, file.Line));
        }
    }

    public override bool WantsFront()
    {
        var front = _front;
        _front = false;
        return front;
    }

    public override void Show()
    {
        if (Active is { IsEffectivelyVisible: true } shown && _goTo.TryGetValue(shown, out var line) && shown.GoTo(line, 1))
        {
            _goTo.Remove(shown); // not before: a tab not shown yet, or a menu still closing over the window, keeps the keyboard from it
        }

        foreach (var view in Views)
        {
            view.ShowProblems();
        }

        if (DateTime.UtcNow - _diskCheck < TimeSpan.FromSeconds(1))
        {
            return;
        }

        _diskCheck = DateTime.UtcNow;
        foreach (var view in Views)
        {
            if (view.Document.CheckDisk())
            {
                Tell($"{view.Document.Name} changed on disk while it has unsaved edits here; saving overwrites the other change.");
            }
            else
            {
                view.Reload();
            }
        }
    }

    private IEnumerable<CodeProblem> Problems(ScriptDocument document) =>
        _game.ShellScripts.Diagnostics
            .Where(d => d.File is { } file && string.Equals(Path.GetFullPath(file), document.FullPath, StringComparison.OrdinalIgnoreCase))
            .Select(d => new CodeProblem(d.Line, d.Column, d.Severity == GameAssemblies.ScriptDiagnosticSeverity.Error, $"{d.Code}: {d.Message}"));

    private void SaveActive()
    {
        if (Active is { } view)
        {
            Save(view);
        }
    }

    private bool Save(CodeDocumentView view)
    {
        try
        {
            view.Save();
            Tell(null);
            _tabs.Items.OfType<ScriptTab>().First(t => t.Content == view).ShowName();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Tell(ex.Message);
            return false;
        }
    }

    private void Tell(string? problem) => (_error.Text, _error.IsVisible) = (problem, !string.IsNullOrEmpty(problem));

    private void OpenExternally()
    {
        if (Active is { } view)
        {
            Context.OpenExternally(view.Document.FullPath, view.Line, view.Column);
            Tell(Context.ExternalEditorError);
        }
    }

    private void Create(Func<string> create)
    {
        try
        {
            Open(create());
            _newName.Text = "";
            Tell(null);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Tell(ex.Message);
        }
    }

    private void Close(CodeDocumentView view)
    {
        void Remove()
        {
            _goTo.Remove(view);
            _tabs.Items.Remove(_tabs.Items.OfType<TabItem>().First(t => t.Content == view));
            ShowTabs();
        }

        _game.GuardDrafts(view.Document.IsDirty ? [new Draft(view.Document.Name, () => Save(view), view.Document.FullPath, () => view.Document.TextForDisk)] : [], Remove);
    }

    private void ShowTabs()
    {
        _empty.IsVisible = _tabs.ItemCount == 0;
        _tabs.IsVisible = _tabs.ItemCount > 0;
    }

    private List<string> CSharpFiles()
    {
        var project = Context.Session.Project;
        if (project.Scripts?.Project is not { Length: > 0 } relative)
        {
            return [];
        }

        var folder = Path.GetDirectoryName(project.ResolveProjectFile(relative))!;
        var sep = Path.DirectorySeparatorChar;
        return [.. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.OrdinalIgnoreCase) && !f.Contains($"{sep}bin{sep}", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    private static Button Button(string icon, string tip, Action click)
    {
        var button = new Button { Content = new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont, FontSize = 14 }, Padding = new Thickness(6, 3) };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }
}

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
/// (a .cs file is then recompiled and hot-reloaded), problems that jump to their line, going to a declaration in another file and back, "Open externally", the project's
/// C# files to pick from, and new components and missions from templates (New).
/// </summary>
internal sealed class ScriptEditorView : ShellPanel
{
    private readonly EditorApp _game;
    private readonly TabControl _tabs = new() { Padding = new Thickness(0) };
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, Margin = new Thickness(6, 2), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _empty = new() { Text = "Double-click a script or text asset in the Project panel, pick a C# script above, or create a new one.", Foreground = ShellTheme.Muted, Margin = new Thickness(8), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBox _newName = new() { Width = 220 };
    private readonly ComboBox _csharp = new() { PlaceholderText = "C# scripts", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
    private readonly Button _new = new() { Content = "New", FontSize = 12, Padding = new Thickness(8, 4), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private bool _front;
    private DateTime _diskCheck;

    public ScriptEditorView(EditorApp game)
    {
        _game = game;
        _csharp.DropDownOpened += (_, _) => _csharp.ItemsSource = CSharpFiles().Select(Path.GetFileName).ToList();
        _csharp.SelectionChanged += (_, _) =>
        {
            if (_csharp.SelectedIndex >= 0 && CSharpFiles().ElementAtOrDefault(_csharp.SelectedIndex) is { } file)
            {
                Open(file);
            }

            _csharp.SelectedIndex = -1;
        };
        ToolTip.SetTip(_new, "A new script from a template");
        _new.Click += (_, _) => ShellMenu.Open(_new, NewEntries(), action => action());
        var toolbar = new ToolBar(6) { Margin = new Thickness(0, 4, 6, 4) }
            .Add(Button(Icons.Save, "Save (Ctrl+S)", SaveActive), ToolFit.Always)
            .Add(Button(Icons.ExternalLink, "Open in the external editor (Edit > Preferences)", OpenExternally), rank: 1)
            .Add(_csharp, rank: 2, full: 200, least: 100, word: "C# scripts", menu: () => [.. CSharpFiles().Select(f => new MenuEntry(Path.GetFileName(f), Action: () => Open(f)))])
            .Add(_new, ToolFit.Always);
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
            else if (e.Key == Avalonia.Input.Key.Left && e.KeyModifiers == KeyModifiers.Alt)
            {
                GoBack();
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _newName.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                e.Handled = true;
                _makeNew?.Invoke();
            }
        };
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
        game.ShellDrafts.Add(() => Drafts);
    }

    public override IReadOnlyList<Draft> Drafts => [.. Views.Where(v => v.Document.IsDirty).Select(v => new Draft(v.Document.Name, () => Save(v), v.Document.FullPath, () => v.Document.TextForDisk))];

    public override void CloseFiles()
    {
        _goTo.Clear();
        _tabs.Items.Clear();
        ShowTabs();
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

            CodeDocumentView view = null!;
            view = new CodeDocumentView(document, Build, () => new ScriptSurroundings(Context.Session.Project, document.FullPath, Views.Where(v => v != view).ToDictionary(v => v.Document.FullPath, v => v.Document.Text, StringComparer.OrdinalIgnoreCase)));
            view.SourceFound += source => GoTo(view, source);
            view.Saved += _game.ShellScriptSaved;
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
        if (Active is { } active)
        {
            _goTo.TryAdd(active, (() => active.GoTo(active.Offset), null)); // typing goes to the script, not to the panel it was opened from
        }

        ShowTabs();
    }

    private readonly Dictionary<CodeDocumentView, (Func<bool> Go, int? Line)> _goTo = []; // each when its tab is shown
    private readonly Stack<(string File, int Offset)> _cameFrom = []; // before each jump to a declaration
    private bool _followsPreferences;

    /// <summary>Opens a file with the cursor at a line.</summary>
    public void Open(string fullPath, int line)
    {
        Open(fullPath);
        if (Shown(fullPath) is { } view)
        {
            _goTo[view] = (() => view.GoTo(line, 1), line);
        }
    }

    /// <summary>The file's tab when it is in front; null when the file could not be opened.</summary>
    private CodeDocumentView? Shown(string fullPath) =>
        Active is { } view && string.Equals(view.Document.FullPath, Path.GetFullPath(fullPath), StringComparison.OrdinalIgnoreCase) ? view : null;

    public override IReadOnlyList<OpenFile> OpenFiles => [.. Views.OrderBy(v => v == Active).Select(v => new OpenFile(v.Document.FullPath, _goTo.TryGetValue(v, out var place) && place.Line is { } line ? line : v.Line))];

    public override void Reopen(IReadOnlyList<OpenFile> files)
    {
        foreach (var file in files)
        {
            Open(file.File, Math.Max(1, file.Line));
        }
    }

    /// <summary>Goes to where a name is declared; Alt+Left comes back.</summary>
    private void GoTo(CodeDocumentView from, CodeSource source)
    {
        var place = (from.Document.FullPath, from.Offset);
        if (OpenAt(source.File!, source.Offset))
        {
            _cameFrom.Push(place);
        }
    }

    private void GoBack()
    {
        if (_cameFrom.TryPop(out var place) && File.Exists(place.File))
        {
            OpenAt(place.File, place.Offset);
        }
    }

    private bool OpenAt(string fullPath, int offset)
    {
        Open(fullPath);
        if (Shown(fullPath) is not { } view)
        {
            return false;
        }

        _goTo[view] = (() => view.GoTo(offset), null);
        return true;
    }

    public override bool WantsFront()
    {
        var front = _front;
        _front = false;
        return front;
    }

    public override void Show()
    {
        if (Active is { IsEffectivelyVisible: true } shown && _goTo.TryGetValue(shown, out var place) && place.Go())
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

    private ScriptBuild Build(ScriptDocument document)
    {
        var scripts = _game.ShellScripts;
        return new ScriptBuild(scripts.IsBusy, scripts is { State: ScriptState.Ready, IsBusy: false, CompilesOnSave: true },
        [
            .. scripts.Diagnostics
                .Where(d => d.File is { } file && string.Equals(Path.GetFullPath(file), document.FullPath, StringComparison.OrdinalIgnoreCase))
                .Select(d => new CodeProblem(d.Line, d.Column, d.Severity == GameAssemblies.ScriptDiagnosticSeverity.Error, $"{d.Code}: {d.Message}")),
        ]);
    }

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

    private MenuEntry[] NewEntries() =>
    [
        new("C# component", Action: () => AskName("Name of the component", name => ScriptTemplates.CreateComponent(Context.Session.Project, name))),
        new("Mission", Action: () => AskName("Name of the mission", name => ScriptTemplates.CreateMission(Context.Session.Project, name))),
    ];

    /// <summary>Asks for the new script's name under the New button; Enter makes it.</summary>
    private void AskName(string what, Func<string, string> create)
    {
        var make = new Button { Content = "Create", Classes = { "accent" } };
        (_newName.Parent as Panel)?.Children.Remove(_newName);
        (_newName.Text, _newName.PlaceholderText) = ("", what);
        var flyout = new Flyout { Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6, Children = { _newName, make } }, Placement = PlacementMode.BottomEdgeAlignedLeft };
        void Make()
        {
            var name = _newName.Text?.Trim() ?? "";
            flyout.Hide();
            Create(() => create(name));
        }

        make.Click += (_, _) => Make();
        flyout.Opened += (_, _) => _newName.Focus();
        _makeNew = Make;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => flyout.ShowAt(_new)); // after the menu has closed
    }

    private Action? _makeNew;

    private void Create(Func<string> create)
    {
        try
        {
            Open(create());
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

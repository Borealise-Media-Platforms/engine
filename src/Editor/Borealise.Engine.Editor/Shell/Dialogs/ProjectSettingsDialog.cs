// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Assets;
using Borealise.Engine.IO.Packages;
using Borealise.Engine.Modules;
using Borealise.Engine.Runtime;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// Edit > Project Settings: what the project file (<c>.brlsproj</c>) says about the game, a page for each part of it. Unlike Preferences
/// it is saved with a button, since the team shares the file: wrong values are told and never written, and a file that changed on the
/// disk meanwhile is read again first (<see cref="ProjectSettingsDocument"/>).
/// </summary>
internal sealed class ProjectSettingsDialog : ShellDialog
{
    private static readonly string[] YesNo = ["Automatic", "Yes", "No"];
    private readonly EditorApp _editor;
    private readonly ProjectSettingsDocument _document;
    private readonly ContentControl _page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top };
    private readonly ListBox _list;
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap };
    private readonly Border _changed;
    private readonly Button _save;
    private readonly Button _revert;
    private readonly (string Name, Func<Control[]> Build)[] _pages;
    private readonly List<Action> _refreshes = [];
    private readonly Func<IEnumerable<Draft>> _drafts;
    private string? _failed;
    private int _profile;
    private bool _mayClose;

    private ProjectSettingsDialog(EditorApp editor, ProjectSettingsDocument document)
        : base("Project Settings", 780)
    {
        (_editor, _document) = (editor, document);
        _pages = [("Game", Game), ("Window", WindowPage), ("Splash screen", Splash), ("Loading screen", Loading), ("Drawing layers", SortingPage), ("Physics", PhysicsPage), ("Builds", Builds), ("Advanced", Advanced)];
        _list = new ListBox { ItemsSource = _pages.Select(p => p.Name).ToArray(), Width = 150, Background = ShellTheme.ChromeDark, VerticalAlignment = VerticalAlignment.Stretch };
        _list.SelectionChanged += (_, _) => ShowPage();
        _save = new Button { Content = "Save", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        _save.Classes.Add("accent");
        _save.Click += (_, _) => Save();
        _revert = new Button { Content = "Revert", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        ToolTip.SetTip(_revert, "Back to what the file says");
        _revert.Click += (_, _) => Read(_document.Revert);

        var again = new Button { Content = "Read again" };
        again.Click += (_, _) => Read(_document.ReadAgain);
        DockPanel.SetDock(again, Dock.Right);
        _changed = new Border
        {
            IsVisible = false,
            BorderBrush = ShellTheme.Warning,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(8, 4),
            Margin = new Thickness(0, 0, 0, 8),
            Child = new DockPanel { Children = { again, new TextBlock { Text = "The project file changed on the disk. Read it again before saving; your changes here are kept.", Foreground = ShellTheme.Warning, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center } } },
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { _revert, _save } };
        var right = new DockPanel { Margin = new Thickness(16), Height = 480 };
        DockPanel.SetDock(_changed, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(_error, Dock.Bottom);
        right.Children.AddRange([_changed, buttons, _error, new ScrollViewer { Content = _page }]);
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(right, 1);
        columns.Children.AddRange([_list, right]);
        Content = columns;
        _list.SelectedIndex = 0;

        // While it is open its changes count as unsaved work: Play, a build and closing the editor ask about them.
        _drafts = () => _document.IsDirty ? [new Draft("Project Settings", Save, _document.File, () => _document.Text)] : [];
        editor.ShellDrafts.Add(_drafts);
        Closed += (_, _) => editor.ShellDrafts.Remove(_drafts);
        Activated += (_, _) => LookAtDisk();
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.S && e.KeyModifiers == Avalonia.Input.KeyModifiers.Control)
            {
                e.Handled = true;
                Save();
            }
        };
        ShowState();
    }

    /// <summary>The window, or why the project file cannot be read.</summary>
    public static ShellDialog For(EditorApp editor)
    {
        try
        {
            return new ProjectSettingsDialog(editor, new ProjectSettingsDocument(editor.ShellContext.Session.Project));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new ShellDialog("Project Settings", 520) { Content = new TextBlock { Text = $"The project file cannot be read: {ex.Message}", Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) } };
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        // With the main window the editor has asked already.
        if (!_mayClose && _document.IsDirty && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            _ = AskAsync();
        }
    }

    private async Task AskAsync()
    {
        var question = new CloseQuestion();
        await question.ShowDialog(this).ConfigureAwait(true);
        if (question.Save is { } save && (!save || Save()))
        {
            _mayClose = true;
            Close();
        }
    }

    private bool Save()
    {
        if (!_document.IsDirty)
        {
            return true;
        }

        _save.Focus(); // a field being typed in is taken when it loses the keyboard
        try
        {
            _failed = null;
            var saved = _document.Save();
            _changed.IsVisible = saved == ProjectSaved.ChangedOutside;
            if (saved == ProjectSaved.Saved)
            {
                _editor.ShellProjectSaved();
            }

            return saved == ProjectSaved.Saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SerializationException)
        {
            _failed = $"Not saved: {ex.Message}";
            return false;
        }
        finally
        {
            ShowState();
        }
    }

    private void Read(Action read)
    {
        try
        {
            read();
            (_failed, _changed.IsVisible) = (null, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _failed = $"The project file cannot be read: {ex.Message}";
        }

        ShowPage();
        ShowState();
    }

    /// <summary>Another program, Git or the Build window may have written the file.</summary>
    private void LookAtDisk()
    {
        try
        {
            if (!_document.ChangedOutside)
            {
                _changed.IsVisible = false;
            }
            else if (_document.IsDirty)
            {
                _changed.IsVisible = true;
            }
            else
            {
                Read(_document.Revert); // nothing to lose here
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _failed = $"The project file cannot be read: {ex.Message}";
            ShowState();
        }
    }

    private void ShowState()
    {
        var problems = _document.Problems;
        _save.IsEnabled = _document.IsDirty && problems.Count == 0;
        _revert.IsEnabled = _document.IsDirty;
        Title = _document.IsDirty ? "Project Settings *" : "Project Settings";
        _error.Text = _failed ?? (problems.Count == 0 ? null : string.Join('\n', problems.Take(3).Select(p => $"{PageOf(p.Path)}{p.Message}")));
    }

    /// <summary>The page to look at for a problem, when it is not the open one.</summary>
    private string PageOf(string path)
    {
        var page = path.StartsWith("window", StringComparison.Ordinal) ? "Window" : path.StartsWith("splashScreen", StringComparison.Ordinal) ? "Splash screen" : path.StartsWith("loadingScreen", StringComparison.Ordinal) ? "Loading screen"
            : path.StartsWith("sorting", StringComparison.Ordinal) ? "Drawing layers" : path.StartsWith("physics", StringComparison.Ordinal) ? "Physics" : path.StartsWith("buildProfiles", StringComparison.Ordinal) ? "Builds" : path is "name" or "version" or "startupScene" ? "Game" : "Advanced";
        return page == _pages[Math.Max(0, _list.SelectedIndex)].Name ? "" : page + ": ";
    }

    private void ShowPage()
    {
        _refreshes.Clear();
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 12, 0) };
        panel.Children.AddRange(_pages[Math.Max(0, _list.SelectedIndex)].Build());
        _page.Content = panel;
        _refreshes.ForEach(r => r());
        ShowState();
    }

    private void Set(string path, object? value)
    {
        _document.Set(path, value);
        _failed = null;
        _refreshes.ForEach(r => r());
        ShowState();
    }

    private Control[] Game() =>
    [
        Text("Name", "name", "", "Players see it, and it names the folder with their saved games."),
        Note("After a release keep the name: under another one players do not find their saved games."),
        Text("Version", "version", "1.0.0", "One to three numbers, such as 1.2.0. Android needs a higher one for every update; scripts read it as Application.GameVersion."),
        Asset("Icon", "window.icon", AssetTypes.Texture, "None"),
        Asset("Start scene", "startupScene", AssetTypes.Scene, null),
        SettingsRows.Labelled("Kind", new TextBlock { Text = _document.Get<ProjectProfile?>("profile") switch { ProjectProfile.TwoD => "2D game", ProjectProfile.ThreeD => "3D game", ProjectProfile.App => "App", _ => "Not chosen" }, VerticalAlignment = VerticalAlignment.Center }),
        Note("The kind is chosen when a project is made. The app id and the signing key for Android are in Build > Build Settings."),
    ];

    private Control[] WindowPage()
    {
        var place = new StackPanel { Spacing = 8, IsVisible = _document.Get<int?>("window.x") is not null };
        place.Children.AddRange([Whole("From the left", "window.x", -20000, 20000), Whole("From the top", "window.y", -20000, 20000)]);
        return
        [
            Text("Title", "window.title", _document.Get<string>("name") ?? "", "Empty: the game's name"),
            Whole("Width", "window.width", 0, 16384),
            Whole("Height", "window.height", 0, 16384),
            Choice("Shown as", "window.mode", [("A window", WindowMode.Windowed), ("A window without a border", WindowMode.Borderless), ("Full screen", WindowMode.Fullscreen), ("Full screen without a border", WindowMode.BorderlessFullscreen)]),
            Note("Full screen may change the screen's mode; without a border it covers the screen and switches at once."),
            Check("The player may change the window's size", "window.resizable"),
            Check("Wait for the screen (VSync)", "window.vSync"),
            Check("Always over other windows", "window.topMost"),
            Maybe("Draw on changes", "window.drawOnDemand"),
            Note("Automatic: apps draw only when something changes, games all the time."),
            SettingsRows.Section("Smallest and largest size"),
            Whole("Smallest width", "window.minWidth", 0, 16384),
            Whole("Smallest height", "window.minHeight", 0, 16384),
            Whole("Largest width", "window.maxWidth", 0, 16384),
            Whole("Largest height", "window.maxHeight", 0, 16384),
            Note("0: no limit."),
            SettingsRows.Section("Place"),
            SettingsRows.Check("Opens at a place of its own, not in the middle", place.IsVisible, on =>
            {
                Set("window.x", on ? 100 : null);
                Set("window.y", on ? 100 : null);
                ShowPage();
            }),
            place,
        ];
    }

    private Control[] Splash() =>
    [
        Check("Show a splash screen when the game starts", "splashScreen.enabled"),
        Asset("Logo", "splashScreen.logo", AssetTypes.Texture, "None"),
        Asset("Background picture", "splashScreen.backgroundImage", AssetTypes.Texture, "None"),
        Text("Title", "splashScreen.title", ""),
        Text("Second line", "splashScreen.subtitle", ""),
        Color("Background", "splashScreen.background"),
        Color("Letters", "splashScreen.foreground"),
        Number("At least (seconds)", "splashScreen.minimumDuration", 0, 60, 0.1),
        Number("Fades in (seconds)", "splashScreen.fadeIn", 0, 10, 0.1),
        Number("Fades out (seconds)", "splashScreen.fadeOut", 0, 10, 0.1),
        Check("A key or a click skips it", "splashScreen.skippable"),
        Check("Show a progress bar", "splashScreen.showProgress"),
    ];

    private Control[] Loading()
    {
        var tips = new TextBox { Text = string.Join('\n', _document.Get<List<string>>("loadingScreen.tips") ?? []), AcceptsReturn = true, MinHeight = 80, Width = 400, TextWrapping = TextWrapping.Wrap };
        tips.TextChanged += (_, _) => Set("loadingScreen.tips", (tips.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return
        [
            Check("Show it while a scene loads", "loadingScreen.enabled"),
            Note("Off: the scene before stays on the screen until the next one is there."),
            Text("Title", "loadingScreen.title", "", emptyIsNull: false),
            Asset("Logo", "loadingScreen.logo", AssetTypes.Texture, "None"),
            Asset("Font", "loadingScreen.font", AssetTypes.Font, "The engine's"),
            Color("Background", "loadingScreen.background"),
            Color("Letters", "loadingScreen.foreground"),
            Color("Bar", "loadingScreen.accent"),
            Check("Show a progress bar", "loadingScreen.showProgress"),
            Check("Show percent", "loadingScreen.showPercentage"),
            SettingsRows.Labelled("Tips, one a line", tips),
            Number("Next tip after (s)", "loadingScreen.tipSeconds", 0, 120, 0.5),
            Text("Made by", "loadingScreen.credits", "", "The people who made the game, over the engine's credits", emptyIsNull: false),
        ];
    }

    /// <summary>The layers 2D things are drawn on, in their order.</summary>
    private Control[] SortingPage()
    {
        var layers = _document.SortingLayers;
        var entries = new StackPanel { Spacing = 4 };
        var held = new Properties.EntryDrag(entries, (from, to) => Change(all => ListEdits.Move(all, from, to), again: true));
        for (var i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            var box = new TextBox { Text = layer.Name, Width = 200 };
            box.TextChanged += (_, _) => Alter(layer.Id, l => l with { Name = (box.Text ?? "").Trim() });
            var byY = SettingsRows.Check("Sort by Y", layer.SortByY, on => Alter(layer.Id, l => l with { SortByY = on }));
            ToolTip.SetTip(byY, "Of things with the same order, what stands lower is drawn over what stands higher: for games seen from above");
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { box, byY } };
            if (layer.Id != 0)
            {
                row.Children.Add(ShellTheme.IconButton(Icons.X, "Take the layer away. What is on it counts as on Default.", () => _ = RemoveSortingAsync(layer), 24));
            }

            var line = new DockPanel();
            line.Children.AddRange([held.Grip(i, line), row]);
            entries.Children.Add(line);
        }

        var add = Button("Add a layer", () => Change(all => all.Add(new SortingLayer(_document.NewSortingLayerId(), FreeLayerName([.. all.Select(l => l.Name)]))), again: true));
        (add.IsEnabled, add.HorizontalAlignment) = (layers.Count < SortingLayers.Most, HorizontalAlignment.Left);
        return
        [
            Note("What sprites, tilemaps and 2D particles are drawn on: the first in the list is the farthest away, the last lies over all others. The layer decides before the Sorting Order. Drag a layer by its grip; it may be renamed at any time."),
            held,
            add,
        ];

        void Alter(int id, Func<SortingLayer, SortingLayer> alter) => Change(all =>
        {
            if (all.FindIndex(l => l.Id == id) is var at and >= 0)
            {
                all[at] = alter(all[at]);
            }
        }, again: false);

        void Change(Action<List<SortingLayer>> change, bool again)
        {
            _document.ChangeSortingLayers(change);
            _failed = null;
            if (again)
            {
                ShowPage();
            }
            else
            {
                ShowState();
            }
        }
    }

    private async Task RemoveSortingAsync(SortingLayer layer)
    {
        IReadOnlyList<(string File, int Count)> uses = [];
        try
        {
            uses = SortingLayerUses.Find(_editor.ShellContext.Session, layer.Id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _failed = $"Where the layer is used cannot be read: {ex.Message}";
            ShowState();
            return;
        }

        if (uses.Count == 0 || await new LayerInUseDialog(layer.Name, uses).AskAsync(this).ConfigureAwait(true))
        {
            _document.ChangeSortingLayers(all => all.RemoveAll(l => l.Id == layer.Id));
            _failed = null;
            ShowPage();
        }
    }

    /// <summary>The names of the collision layers, and a table of which of them collide.</summary>
    private Control[] PhysicsPage()
    {
        var layers = _document.Physics.ToLayers().Names;
        int[] used = [.. Enumerable.Range(0, layers.Count).Where(i => layers[i].Length > 0)];
        var names = new StackPanel { Spacing = 4 };
        foreach (var layer in used)
        {
            var box = new TextBox { Text = layers[layer], Width = 200 };
            box.TextChanged += (_, _) => Change(() => _document.NameLayer(layer, box.Text ?? ""));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.AddRange([new TextBlock { Text = $"{layer}", Width = 24, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center }, box]);
            if (layer > 0)
            {
                row.Children.Add(ShellTheme.IconButton(Icons.X, "Take the layer away. What is on it stays on its number and collides with everything.", () => Change(() => _document.RemoveLayer(layer), again: true), 24));
            }

            names.Children.Add(row);
        }

        var free = Enumerable.Range(1, layers.Count - 1).FirstOrDefault(i => layers[i].Length == 0);
        var add = Button("Add a layer", () => Change(() => _document.NameLayer(free, FreeLayerName(layers)), again: true));
        add.IsEnabled = free > 0;
        add.HorizontalAlignment = HorizontalAlignment.Left;
        return
        [
            Note("Every collider is on a layer. Name the ones you need, such as Ground, Player and Bullets, and say below which of them collide. Scenes keep the number, so a layer may be renamed at any time."),
            names,
            add,
            SettingsRows.Section("Which collide"),
            Table(used, Change),
            Note("Without a tick they pass through each other, triggers too. The same table is for 2D and 3D."),
        ];

        void Change(Action change, bool again = false)
        {
            change();
            _failed = null;
            if (again)
            {
                ShowPage();
                return;
            }

            _refreshes.ForEach(r => r());
            ShowState();
        }
    }

    private static string FreeLayerName(IReadOnlyList<string> names) => Enumerable.Range(1, PhysicsLayers.Count).Select(i => $"Layer {i}").First(n => !names.Contains(n));

    /// <summary>A row for each layer, a column for each up to itself: every pair is there once.</summary>
    private ScrollViewer Table(int[] used, Action<Action, bool> change)
    {
        var physics = _document.Physics.ToLayers();
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var row = 0; row < used.Length; row++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Put(Label(used[row], HorizontalAlignment.Right), row + 1, 0);
            Put(Label(used[row], HorizontalAlignment.Center), 0, row + 1);
            for (var column = 0; column <= row; column++)
            {
                var (a, b) = (used[row], used[column]);
                var box = new CheckBox { IsChecked = physics.Collide(a, b), MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Center };
                _refreshes.Add(() => ToolTip.SetTip(box, a == b ? $"{Name(a)} with each other" : $"{Name(a)} with {Name(b)}"));
                box.IsCheckedChanged += (_, _) =>
                    change(() => _document.LetCollide(a, b, box.IsChecked == true), false);
                Put(box, row + 1, column + 1);
            }
        }

        return new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

        string Name(int layer) => _document.Physics.ToLayers().Names[layer] is { Length: > 0 } name ? name : $"{layer}";

        TextBlock Label(int layer, HorizontalAlignment side)
        {
            var label = new TextBlock { FontSize = 12, MaxWidth = 110, Margin = new Thickness(6, 2), TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center };
            _refreshes.Add(() => label.Text = Name(layer));
            return label;
        }

        void Put(Control control, int row, int column)
        {
            Grid.SetRow(control, row);
            Grid.SetColumn(control, column);
            grid.Children.Add(control);
        }
    }

    private Control[] Builds()
    {
        var profiles = _document.Profiles;
        _profile = Math.Clamp(_profile, 0, profiles.Count - 1);
        var profile = profiles[_profile];
        void Change(Action<BuildProfile> change)
        {
            _document.ChangeProfiles(all => change(all[_profile]));
            _failed = null;
            ShowState();
        }

        void Add(string name, BuildProfile made)
        {
            made.Name = _document.FreeProfileName(name);
            _document.ChangeProfiles(all => all.Add(made));
            _profile = _document.Profiles.Count - 1;
            ShowPage();
        }

        var chosen = new ComboBox { ItemsSource = profiles.Select(p => p.Name).ToArray(), SelectedIndex = _profile, Width = 200 };
        chosen.SelectionChanged += (_, _) =>
        {
            if (chosen.SelectedIndex >= 0 && chosen.SelectedIndex != _profile)
            {
                _profile = chosen.SelectedIndex;
                ShowPage();
            }
        };
        var remove = Button("Remove", () =>
        {
            _document.ChangeProfiles(all => all.RemoveAt(_profile));
            ShowPage();
        });
        remove.IsEnabled = profiles.Count > 1;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.AddRange([chosen, Button("New", () => Add("new", new BuildProfile { Target = BuildProfile.Defaults[1].Target })), Button("Copy", () => Add(profile.Name, profile.Clone())), remove]);

        Control Combo<T>(string label, IReadOnlyList<(string Name, T Value)> choices, T now, Action<BuildProfile, T> set) =>
            SettingsRows.Combo(label, [.. choices.Select(c => c.Name)], choices.ToList().FindIndex(c => Equals(c.Value, now)), i => Change(p => set(p, choices[i].Value)));
        Control Line(string label, string? now, string hint, Action<BuildProfile, string?> set)
        {
            var box = new TextBox { Text = now, PlaceholderText = hint, Width = 260 };
            box.TextChanged += (_, _) => Change(p => set(p, string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim()));
            return SettingsRows.Labelled(label, box);
        }

        Control Switch(string label, bool now, Action<BuildProfile, bool> set, string about)
        {
            var box = SettingsRows.Check(label, now, v => Change(p => set(p, v)));
            ToolTip.SetTip(box, about);
            return box;
        }

        return
        [
            row,
            Note(_document.HasOwnProfiles ? "Build > Build Settings chooses one of these." : "The project has no profiles of its own yet and builds with these. They are written into the project file once you change one."),
            Line("Name", profile.Name, "", (p, v) => p.Name = v ?? ""),
            Combo("For", BuildProfile.SupportedTargets.Select(t => (Target(t), t)).ToList(), profile.Target, (p, v) => p.Target = v),
            Combo("Configuration", BuildProfile.Configurations.Select(c => (c, c)).ToList(), profile.Configuration, (p, v) => p.Configuration = v),
            Note("Debug: easier to look into, slower. Release: what players get."),
            Combo("Scripting backend", [("JIT (.NET inside)", "jit"), ("AOT (one program)", "aot")], profile.ScriptingBackend, (p, v) => p.ScriptingBackend = v),
            Line("Output folder", profile.OutputDirectory, $"Builds/{profile.Name}", (p, v) => p.OutputDirectory = v),
            Line("Program name", profile.ExecutableName, GamePackage.ExecutableNameFor(_document.Get<string>("name") is { Length: > 0 } name ? name : "Game"), (p, v) => p.ExecutableName = v),
            Combo("Console window", [(YesNo[0], (bool?)null), (YesNo[1], true), (YesNo[2], false)], profile.Console, (p, v) => p.Console = v),
            Combo("Files are packed", [("Not at all", PackageCompression.None), ("Fast", PackageCompression.Fast), ("Balanced", PackageCompression.Balanced), ("Small (slow to build)", PackageCompression.Small)], profile.Compression, (p, v) => p.Compression = v),
            Switch("Encrypt the game's files", profile.Encrypt, (p, v) => p.Encrypt = v, "Off: other tools can look into a build. The files are signed and checked either way."),
            Switch("Leave out parts of .NET the game does not use", profile.PruneFramework, (p, v) => p.PruneFramework = v, "Turn it off for a game that loads .NET assemblies by name while it runs."),
            Switch("Start faster (native code beside the IL)", profile.ReadyToRun, (p, v) => p.ReadyToRun = v, "Release builds for a desktop. About a fifth more on the disk."),
            .. profile.CompressionByExtension.Count > 0 ? [Note($"Packed in their own way: {string.Join(", ", profile.CompressionByExtension.Select(c => $"{c.Key} ({c.Value})"))}. These are set in the project file.")] : Array.Empty<Control>(),
        ];
    }

    private Control[] Advanced() =>
    [
        SettingsRows.Section("Physics and fixed updates"),
        SettingsRows.Number("Times a second", Math.Round(1.0 / Math.Max(0.001, _document.Get<float>("fixedTimestep"))), 1, 1000, v => Set("fixedTimestep", (float)(1.0 / v))),
        Note("60 is right for most games. More is more exact, and more work for the computer."),
        SettingsRows.Section("Large pictures"),
        Check("Exported games load large pictures in the background", "streaming.textures"),
        Whole("Memory (MB)", "streaming.textureBudgetMB", 0, 1 << 20),
        Number("Let go after (s)", "streaming.unusedSeconds", 0, 3600, 1),
        Note("Memory 0: no limit until the graphics card runs short."),
        SettingsRows.Section("More content"),
        Check("Exported games open DLC packages", "content.dlc"),
        Check("Exported games open mods", "content.mods"),
        Note("Modules, scripts and crash reports have their own places in the project file; nothing here changes them."),
    ];

    private static string Target(string target) => target switch
    {
        "win-x64" => "Windows",
        "linux-x64" => "Linux",
        "android" => "Android",
        "browser-wasm" => "Browser",
        _ => target,
    };

    private Control Text(string label, string path, string hint, string? about = null, bool emptyIsNull = true)
    {
        var box = new TextBox { Text = _document.Get<string>(path), PlaceholderText = hint, Width = 260 };
        box.TextChanged += (_, _) => Set(path, path == "name" || !emptyIsNull ? box.Text ?? "" : string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim());
        ToolTip.SetTip(box, about);
        return SettingsRows.Labelled(label, box);
    }

    private CheckBox Check(string label, string path) => SettingsRows.Check(label, _document.Get<bool>(path), v => Set(path, v));

    private Control Whole(string label, string path, int from, int to) => SettingsRows.Number(label, _document.Get<int?>(path) ?? 0, from, to, v => Set(path, (int)v));

    private Control Number(string label, string path, double from, double to, double step) => SettingsRows.Number(label, Math.Round(_document.Get<float>(path), 3), from, to, v => Set(path, (float)v), step);

    private Control Choice<T>(string label, string path, (string Name, T Value)[] choices) =>
        SettingsRows.Combo(label, [.. choices.Select(c => c.Name)], Array.FindIndex(choices, c => Equals(c.Value, _document.Get<T>(path))), i => Set(path, choices[i].Value));

    private Control Maybe(string label, string path) =>
        SettingsRows.Combo(label, YesNo, _document.Get<bool?>(path) switch { null => 0, true => 1, false => 2 }, i => Set(path, i == 0 ? null : i == 1));

    private Control Asset(string label, string path, string type, string? none)
    {
        var field = AssetField.OfPath(_editor, AssetWish.Of(type, none), () => _document.Get<string>(path), v => Set(path, v));
        field.Width = 260;
        _refreshes.Add(field.Refresh);
        return SettingsRows.Labelled(label, field);
    }

    private Control Color(string label, string path)
    {
        var (editor, refresh) = Properties.PropertyEditors.ColorField(() => _document.Get<Mathematics.Color>(path), v => Set(path, v));
        editor.Width = 260;
        _refreshes.Add(refresh);
        return SettingsRows.Labelled(label, editor);
    }

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Closing with changes that are not saved.</summary>
    private sealed class CloseQuestion : ShellDialog
    {
        public CloseQuestion()
            : base("Save the project settings?", 420)
        {
            void Answer(bool save)
            {
                Save = save;
                Close();
            }

            Content = Body(new TextBlock { Text = "The changes are not in the project file yet.", TextWrapping = TextWrapping.Wrap }, Buttons(this, ("Save", () => Answer(true)), ("Do not save", () => Answer(false))));
        }

        /// <summary>Null: go on editing.</summary>
        public bool? Save { get; private set; }
    }
}

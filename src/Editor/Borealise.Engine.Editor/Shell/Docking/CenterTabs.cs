// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// The middle of the window: the engine's surface under one tab per thing it can show (Scene in the ImGui workspace,
/// Game filling it), then the shell's editors (Script Editor, ...). The engine's surface is only hidden while another
/// tab shows, never taken out of the tree: that would destroy its native window and stop the engine. A tool has a tab while a file is
/// open in it or once it was chosen (<see cref="HasTab"/>); the others wait under the + after the tabs. Each editor can live in a
/// window of its own instead (<see cref="SetOwnWindow"/>); its tab then brings that window forward.
/// </summary>
internal sealed class CenterTabs : DockPanel
{
    private readonly TabStrip _strip = new() { Background = ShellTheme.Chrome };
    private readonly Grid _pages = new();
    private readonly Control _engine;
    private readonly List<ShellPanel> _panels = [];
    private readonly IReadOnlyList<(string Icon, string Title, ShellSurface Surface)> _surfaces;
    private readonly Action<ShellSurface> _show;
    private readonly Control? _sceneBar, _gameBar;
    private bool _surfacesOnly;
    private int? _beforePlay;
    private int _back; // the tab shown last, for when one is chosen that is a window
    private readonly Dictionary<ShellPanel, PanelWindow> _windows = [];
    private readonly HashSet<ShellPanel> _chosen = []; // with a tab though no file is open in them
    private readonly Button _add;

    public CenterTabs(Control engine, IReadOnlyList<(string Icon, string Title, ShellSurface Surface)> surfaces, Action<ShellSurface> show, Control? sceneBar = null, Control? gameBar = null)
    {
        (_engine, _surfaces, _show, _sceneBar, _gameBar) = (engine, surfaces, show, sceneBar, gameBar);
        foreach (var (icon, title, _) in surfaces)
        {
            _strip.Items.Add(Header(icon, title));
        }

        _strip.SelectedIndex = 0;
        _strip.SelectionChanged += (_, _) => ShowSelected();
        Button add = null!;
        _add = add = ShellTheme.IconButton(Icons.Plus, "Open a tool", () => ShellMenu.Open(add, Tools(all: false), action => action()), 24);
        _add.VerticalAlignment = VerticalAlignment.Center;
        var row = new TabRow(_strip, _add);
        row.Chosen += index => _strip.SelectedIndex = index;
        SetDock(row, Avalonia.Controls.Dock.Top);
        _pages.Children.Add(engine);
        Children.Add(row);
        foreach (var bar in new[] { sceneBar, gameBar }.OfType<Control>())
        {
            SetDock(bar, Avalonia.Controls.Dock.Top);
            Children.Add(bar);
        }

        Children.Add(_pages);
    }

    public IReadOnlyList<ShellPanel> Panels => _panels;

    /// <summary>The user's settings, once the editor has read them.</summary>
    public Func<EditorPreferences?> Preferences { get; init; } = () => null;

    /// <summary>Runs the menu entry of a key pressed in a tool's own window.</summary>
    public Func<KeyEventArgs, bool> Shortcut { get; init; } = _ => false;

    /// <summary>Asks about unsaved changes before a tab closes; runs the action when it may.</summary>
    public Action<IReadOnlyList<Draft>, Action> Guard { get; init; } = (_, close) => close();

    /// <summary>Whether a tool has a tab: with a file open in it, chosen from the + or a menu, or in front.</summary>
    public static bool HasTab(bool files, bool chosen, bool front, bool surfacesOnly) => !surfacesOnly && (files || chosen || front);

    /// <summary>What a tool's tab says: its name, and the file open in it, or how many.</summary>
    public static string TabName(string title, IReadOnlyList<OpenFile> files) => files switch
    {
        [] => title,
        [var one] => $"{title}: {Words.ShortFile(Path.GetFileNameWithoutExtension(one.File), 24)}",
        _ => $"{title} ({files.Count})",
    };

    /// <summary>The tools of the middle, those that have a tab ticked; without <paramref name="all"/> only the others.</summary>
    public IReadOnlyList<MenuEntry> Tools(bool all) =>
        [.. _panels.Select((p, i) => (Panel: p, Shown: TabOf(i).IsVisible)).Where(p => all || !p.Shown).Select(p => new MenuEntry(p.Panel.Title, Action: () => Focus(p.Panel.Title), Checked: p.Shown))];

    /// <summary>The tools that have a tab because the user chose them.</summary>
    public IEnumerable<string> Chosen
    {
        get => _chosen.Select(p => p.Title);
        set => _chosen.UnionWith(_panels.Where(p => value.Contains(p.Title)));
    }

    private TabStripItem TabOf(int panel) => (TabStripItem)_strip.Items[panel + _surfaces.Count]!;

    /// <summary>Gives each tool that should have one a tab, with its files' names, and takes the others' away.</summary>
    private void ShowTabs()
    {
        for (var i = 0; i < _panels.Count; i++)
        {
            var (panel, tab, files) = (_panels[i], TabOf(i), _panels[i].OpenFiles);
            tab.IsVisible = HasTab(files.Count > 0, _chosen.Contains(panel), _strip.SelectedIndex == i + _surfaces.Count || _beforePlay == i + _surfaces.Count, _surfacesOnly);
            var name = TabName(panel.Title, files);
            if (tab.Tag as string != name)
            {
                tab.Tag = name;
                ((TextBlock)((StackPanel)tab.Content!).Children[1]).Text = name;
                ToolTip.SetTip(tab, files.Count == 0 ? panel.Title : string.Join('\n', files.Select(f => f.File)));
            }
        }

        _add.IsVisible = !_surfacesOnly && Enumerable.Range(0, _panels.Count).Any(i => !TabOf(i).IsVisible);
    }

    /// <summary>Closes a tool's tab and what is open in it, after asking about what is not saved.</summary>
    private void CloseTab(ShellPanel panel) => Guard(panel.Drafts, () =>
    {
        panel.CloseFiles();
        _chosen.Remove(panel);
        if (_windows.GetValueOrDefault(panel) is { IsVisible: true } window)
        {
            window.Close(); // only hides it
        }

        var index = _panels.IndexOf(panel) + _surfaces.Count;
        if (_strip.SelectedIndex == index)
        {
            _strip.SelectedIndex = Enumerable.Range(0, index).Last(i => ((Control)_strip.Items[i]!).IsVisible); // the one to the left
        }

        ShowTabs();
    });

    public bool HasOwnWindow(ShellPanel panel) => Preferences()?.Tool(panel.Title).OwnWindow == true;

    /// <summary>Takes a tool out into a window of its own, or back to a tab, and remembers that.</summary>
    public void SetOwnWindow(ShellPanel panel, bool own)
    {
        if (Preferences() is not { } preferences || preferences.Tool(panel.Title).OwnWindow == own)
        {
            return;
        }

        preferences.Tool(panel.Title).OwnWindow = own;
        SavePreferences();
        if (own)
        {
            Open(panel);
        }
        else if (_windows.Remove(panel, out var window))
        {
            window.Release();
            _pages.Children.Add(panel);
        }

        _strip.SelectedIndex = own ? (_back == _panels.IndexOf(panel) + _surfaces.Count ? 0 : _back) : _panels.IndexOf(panel) + _surfaces.Count;
        ShowSelected();
    }

    /// <summary>The tool's own window, before the others.</summary>
    private void Open(ShellPanel panel)
    {
        if (!_windows.TryGetValue(panel, out var window))
        {
            _pages.Children.Remove(panel);
            _windows[panel] = window = new PanelWindow(panel, Preferences()!.Tool(panel.Title), SavePreferences, Shortcut, () => SetOwnWindow(panel, false));
        }

        window.Front();
        panel.Show();
    }

    private void SavePreferences()
    {
        try
        {
            Preferences()?.Save(EditorPreferences.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It stays as chosen until the editor closes; Preferences says why it cannot be saved.
        }
    }

    /// <summary>The test layout: only the engine's surfaces (Scene, Game) have tabs; the editors' are hidden.</summary>
    public bool SurfacesOnly
    {
        get => _surfacesOnly;
        set
        {
            _surfacesOnly = value;
            if (value && _strip.SelectedIndex >= _surfaces.Count)
            {
                _strip.SelectedIndex = 0;
            }

            ShowTabs();
        }
    }

    public void Add(ShellPanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        _panels.Add(panel);
        var header = Header(panel.Icon, panel.Title);
        header.ContextFlyout = OwnWindowMenu(panel);
        header.IsVisible = false;
        var close = ShellTheme.IconButton(Icons.X, "Close", () => CloseTab(panel), 18);
        ((StackPanel)header.Content!).Children.Add(close);
        _strip.Items.Add(header);
        panel.IsVisible = false;
        _pages.Children.Add(panel);
    }

    private MenuFlyout OwnWindowMenu(ShellPanel panel)
    {
        var item = new MenuItem();
        item.Click += (_, _) => SetOwnWindow(panel, !HasOwnWindow(panel));
        var menu = new MenuFlyout { Items = { item } };
        menu.Opening += (_, _) => item.Header = HasOwnWindow(panel) ? "Show as a tab" : "Open in its own window";
        return menu;
    }

    /// <summary>Shows <paramref name="name"/>'s tab, or its window; false when there is no such panel here.</summary>
    public bool Focus(string name)
    {
        var index = _panels.FindIndex(p => p.Title == name);
        if (index >= 0)
        {
            _chosen.Add(_panels[index]);
            _strip.SelectedIndex = index + _surfaces.Count;
        }

        return index >= 0;
    }

    /// <summary>Shows the engine's surface with <paramref name="surface"/> (Play brings the Game tab forward).</summary>
    public void Focus(ShellSurface surface)
    {
        var index = _surfaces.ToList().FindIndex(s => s.Surface == surface);
        if (index >= 0)
        {
            _strip.SelectedIndex = index;
        }
    }

    /// <summary>Play brings the Game tab forward; <see cref="PlayEnded"/> goes back to the tab that was open.</summary>
    public void PlayStarted()
    {
        _beforePlay ??= _strip.SelectedIndex;
        Focus(ShellSurface.Game);
    }

    /// <summary>After Stop: the tab Play was started from, unless another one was chosen meanwhile.</summary>
    public void PlayEnded()
    {
        if (_beforePlay is not { } before)
        {
            return;
        }

        _beforePlay = null;
        if (_strip.SelectedIndex >= 0 && _strip.SelectedIndex < _surfaces.Count && _surfaces[_strip.SelectedIndex].Surface == ShellSurface.Game)
        {
            _strip.SelectedIndex = _surfacesOnly && before >= _surfaces.Count ? 0 : before;
        }
    }

    /// <summary>While the files of the last time open, the tools that open them do not come forward.</summary>
    public bool Quiet { get; set; }

    /// <summary>The title of the tab to be in front the next time: while playing the one Stop goes back to.</summary>
    public string? Front => (_beforePlay ?? _strip.SelectedIndex) switch
    {
        < 0 => null,
        var at when at < _surfaces.Count => _surfaces[at].Title,
        var at => _panels[at - _surfaces.Count].Title,
    };

    /// <summary>The tools open in windows of their own.</summary>
    public IEnumerable<string> OpenWindows => _windows.Where(w => w.Value.IsVisible).Select(w => w.Key.Title);

    /// <summary>Opens a tool's own window again, if it still has one.</summary>
    public void OpenWindow(string name)
    {
        if (_panels.Find(p => p.Title == name) is { } panel && HasOwnWindow(panel))
        {
            Open(panel);
        }
    }

    /// <summary>Shows the tab with this title, the Scene and the Game too.</summary>
    public void BringBack(string name)
    {
        var surface = _surfaces.ToList().FindIndex(s => s.Title == name);
        if (surface >= 0)
        {
            _strip.SelectedIndex = surface;
        }
        else if (_panels.FindIndex(p => p.Title == name) is >= 0 and var index && !HasOwnWindow(_panels[index]))
        {
            _strip.SelectedIndex = index + _surfaces.Count;
        }
    }

    /// <summary>Brings forward an editor that asks to be (a script opened), then refreshes those shown.</summary>
    public void Refresh()
    {
        foreach (var (panel, index) in _panels.Select((p, i) => (p, i)))
        {
            if (!panel.WantsFront() || Quiet)
            {
                continue;
            }

            if (HasOwnWindow(panel))
            {
                Open(panel);
            }
            else if (!_surfacesOnly)
            {
                _strip.SelectedIndex = index + _surfaces.Count;
            }
        }

        ShowSelected();
        foreach (var window in _windows.Values.Where(w => w.IsVisible))
        {
            window.Panel.Show();
            KeepKeyboard(window.Panel);
        }

        if (_strip.SelectedIndex - _surfaces.Count is var selected and >= 0 && selected < _panels.Count && !HasOwnWindow(_panels[selected]))
        {
            KeepKeyboard(_panels[selected]);
        }
    }

    /// <summary>
    /// A button that was pressed and is gone since takes the keyboard with it. Then the keys are the shown tool's, or Ctrl+S would
    /// save the scene in place of its file.
    /// </summary>
    private static void KeepKeyboard(ShellPanel panel)
    {
        if (panel.HasOwnObjects && TopLevel.GetTopLevel(panel) is Window { IsActive: true, FocusManager: { } focus } && focus.GetFocusedElement() is null)
        {
            panel.Focusable = true;
            panel.Focus();
        }
    }

    /// <summary>The frame's update of the shell editors shown (the UI Editor's preview).</summary>
    public void FrameSelected()
    {
        if (_strip.SelectedIndex - _surfaces.Count is var selected and >= 0 && selected < _panels.Count)
        {
            _panels[selected].Frame();
        }

        foreach (var window in _windows.Values.Where(w => w.IsVisible))
        {
            window.Panel.Frame();
        }
    }

    /// <summary>Whether the editor shown has settings of its own beside it (<see cref="ShellPanel.HasOwnProperties"/>).</summary>
    public bool HasOwnProperties => _strip.SelectedIndex - _surfaces.Count is var selected and >= 0 && selected < _panels.Count && _panels[selected].HasOwnProperties;

    /// <summary>Refreshes the shell editor shown, if one is.</summary>
    public void ShowSelected()
    {
        if (_strip.SelectedIndex < 0)
        {
            return; // for a moment, between two tabs
        }

        var selected = _strip.SelectedIndex - _surfaces.Count;
        if (selected >= 0 && HasOwnWindow(_panels[selected]))
        {
            Open(_panels[selected]);
            _strip.SelectedIndex = _back == _strip.SelectedIndex ? 0 : _back;
            return;
        }

        ShowTabs();
        _back = _strip.SelectedIndex;
        _engine.IsVisible = selected < 0;
        if (selected < 0)
        {
            _show(_surfaces[_strip.SelectedIndex].Surface);
        }

        if (_sceneBar is not null)
        {
            _sceneBar.IsVisible = selected < 0 && _surfaces[_strip.SelectedIndex].Surface == ShellSurface.Scene;
        }

        if (_gameBar is not null)
        {
            _gameBar.IsVisible = selected < 0 && _surfaces[_strip.SelectedIndex].Surface == ShellSurface.Game;
        }

        for (var i = 0; i < _panels.Count; i++)
        {
            _panels[i].IsVisible = i == selected || _windows.ContainsKey(_panels[i]);
        }

        if (selected >= 0)
        {
            _panels[selected].Show();
        }
    }

    internal static TabStripItem Header(string icon, string title)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.AddRange([
            new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont, FontSize = 13, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
        ]);
        return new TabStripItem { Content = header, Padding = new Thickness(10, 4), MinHeight = 0 };
    }
}

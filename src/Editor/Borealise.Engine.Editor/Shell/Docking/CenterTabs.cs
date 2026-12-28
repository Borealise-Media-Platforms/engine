// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// The middle of the window: the engine's surface under one tab per thing it can show (Scene in the ImGui workspace,
/// Game filling it), then the shell's editors (Script Editor, ...). The engine's surface is only hidden while another
/// tab shows, never taken out of the tree: that would destroy its native window and stop the engine.
/// </summary>
internal sealed class CenterTabs : DockPanel
{
    private readonly TabStrip _strip = new() { Background = ShellTheme.Chrome };
    private readonly Grid _pages = new();
    private readonly Control _engine;
    private readonly List<ShellPanel> _panels = [];
    private readonly IReadOnlyList<(string Icon, string Title, ShellSurface Surface)> _surfaces;
    private readonly Action<ShellSurface> _show;
    private readonly Control? _sceneBar;
    private bool _surfacesOnly;
    private int? _beforePlay;

    public CenterTabs(Control engine, IReadOnlyList<(string Icon, string Title, ShellSurface Surface)> surfaces, Action<ShellSurface> show, Control? sceneBar = null)
    {
        (_engine, _surfaces, _show, _sceneBar) = (engine, surfaces, show, sceneBar);
        foreach (var (icon, title, _) in surfaces)
        {
            _strip.Items.Add(Header(icon, title));
        }

        _strip.SelectedIndex = 0;
        _strip.SelectionChanged += (_, _) => ShowSelected();
        var row = new TabRow(_strip);
        SetDock(row, Avalonia.Controls.Dock.Top);
        _pages.Children.Add(engine);
        Children.Add(row);
        if (sceneBar is not null)
        {
            SetDock(sceneBar, Avalonia.Controls.Dock.Top);
            Children.Add(sceneBar);
        }

        Children.Add(_pages);
    }

    public IReadOnlyList<ShellPanel> Panels => _panels;

    /// <summary>The test layout: only the engine's surfaces (Scene, Game) have tabs; the editors' are hidden.</summary>
    public bool SurfacesOnly
    {
        get => _surfacesOnly;
        set
        {
            _surfacesOnly = value;
            for (var i = _surfaces.Count; i < _strip.Items.Count; i++)
            {
                ((Control)_strip.Items[i]!).IsVisible = !value;
            }

            if (value && _strip.SelectedIndex >= _surfaces.Count)
            {
                _strip.SelectedIndex = 0;
            }
        }
    }

    public void Add(ShellPanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        _panels.Add(panel);
        _strip.Items.Add(Header(panel.Icon, panel.Title));
        panel.IsVisible = false;
        _pages.Children.Add(panel);
    }

    /// <summary>Shows <paramref name="name"/>'s tab; false when there is no such panel here.</summary>
    public bool Focus(string name)
    {
        var index = _panels.FindIndex(p => p.Title == name);
        if (index >= 0)
        {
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

    /// <summary>Brings forward an editor that asks to be (a script opened), then refreshes the one shown.</summary>
    public void Refresh()
    {
        if (_panels.FindIndex(p => p.WantsFront()) is var front and >= 0 && !_surfacesOnly)
        {
            _strip.SelectedIndex = front + _surfaces.Count;
        }

        ShowSelected();
    }

    /// <summary>The frame's update of the shell editor shown, if one is (the UI Editor's preview).</summary>
    public void FrameSelected()
    {
        if (_strip.SelectedIndex - _surfaces.Count is var selected and >= 0 && selected < _panels.Count)
        {
            _panels[selected].Frame();
        }
    }

    /// <summary>Whether the editor shown has settings of its own beside it (<see cref="ShellPanel.HasOwnProperties"/>).</summary>
    public bool HasOwnProperties => _strip.SelectedIndex - _surfaces.Count is var selected and >= 0 && selected < _panels.Count && _panels[selected].HasOwnProperties;

    /// <summary>Refreshes the shell editor shown, if one is.</summary>
    public void ShowSelected()
    {
        var selected = _strip.SelectedIndex - _surfaces.Count;
        _engine.IsVisible = selected < 0;
        if (selected < 0 && _strip.SelectedIndex >= 0)
        {
            _show(_surfaces[_strip.SelectedIndex].Surface);
        }

        if (_sceneBar is not null)
        {
            _sceneBar.IsVisible = selected < 0 && _strip.SelectedIndex >= 0 && _surfaces[_strip.SelectedIndex].Surface == ShellSurface.Scene;
        }

        for (var i = 0; i < _panels.Count; i++)
        {
            _panels[i].IsVisible = i == selected;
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

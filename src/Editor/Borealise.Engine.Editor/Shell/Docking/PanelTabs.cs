// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>A dock of the shell: its panels as tabs, an icon and a title each; only the shown one follows the editor.</summary>
internal sealed class PanelTabs : DockPanel
{
    private readonly TabStrip _strip = new() { Background = ShellTheme.Chrome };
    private readonly Grid _pages = new();
    private readonly List<ShellPanel> _panels = [];

    public PanelTabs()
    {
        Background = ShellTheme.Chrome;
        var row = new TabRow(_strip);
        SetDock(row, Avalonia.Controls.Dock.Top);
        Children.AddRange([row, _pages]);
        _strip.SelectionChanged += (_, _) => ShowPage();
    }

    public IReadOnlyList<ShellPanel> Panels => _panels;

    public void Add(ShellPanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        _panels.Add(panel);
        _pages.Children.Add(panel);
        _strip.Items.Add(CenterTabs.Header(panel.Icon, panel.Title));
        _strip.SelectedIndex = Math.Max(0, _strip.SelectedIndex);
        ShowPage();
    }

    /// <summary>Brings <paramref name="name"/>'s tab to the front; false when this dock has no such panel.</summary>
    public bool Focus(string name)
    {
        var index = _panels.FindIndex(p => p.Title == name);
        if (index >= 0)
        {
            _strip.SelectedIndex = index;
        }

        return index >= 0;
    }

    /// <summary>The title of the tab shown.</summary>
    public string? Front => Selected?.Title;

    /// <summary>The frame's update of the panel shown.</summary>
    public void FrameSelected() => Selected?.Frame();

    /// <summary>Refreshes the panel shown.</summary>
    public void ShowSelected()
    {
        var wanting = _panels.FindIndex(p => p.WantsFront());
        if (wanting >= 0)
        {
            _strip.SelectedIndex = wanting;
        }

        Selected?.Show();
    }

    private ShellPanel? Selected => _strip.SelectedIndex >= 0 && _strip.SelectedIndex < _panels.Count ? _panels[_strip.SelectedIndex] : null;

    private void ShowPage()
    {
        foreach (var panel in _panels)
        {
            panel.IsVisible = panel == Selected;
        }
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace MNVTEngine.Editor.Shell.Docking;

/// <summary>
/// The middle of the window: the engine's view (Scene and Game, drawn by ImGui) first, then the shell's editors (Script
/// Editor, ...). The engine's view is only hidden while another tab shows, never taken out of the tree: that would
/// destroy its native window and stop the engine.
/// </summary>
internal sealed class CenterTabs : DockPanel
{
    private readonly TabStrip _strip = new() { Background = ShellTheme.Chrome };
    private readonly Grid _pages = new();
    private readonly Control _engine;
    private readonly List<ShellPanel> _panels = [];

    public CenterTabs(Control engine, string engineTitle)
    {
        _engine = engine;
        _strip.Items.Add(Header(Icons.Gamepad2, engineTitle));
        _strip.SelectedIndex = 0;
        _strip.SelectionChanged += (_, _) => ShowSelected();
        SetDock(_strip, Avalonia.Controls.Dock.Top);
        _pages.Children.Add(engine);
        Children.AddRange([_strip, _pages]);
    }

    public IReadOnlyList<ShellPanel> Panels => _panels;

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
            _strip.SelectedIndex = index + 1;
        }

        return index >= 0;
    }

    /// <summary>Brings forward an editor that asks to be (a script opened), then refreshes the one shown.</summary>
    public void Refresh()
    {
        if (_panels.FindIndex(p => p.WantsFront()) is var front and >= 0)
        {
            _strip.SelectedIndex = front + 1;
        }

        ShowSelected();
    }

    /// <summary>Refreshes the shell editor shown, if one is.</summary>
    public void ShowSelected()
    {
        var selected = _strip.SelectedIndex - 1;
        _engine.IsVisible = selected < 0;
        for (var i = 0; i < _panels.Count; i++)
        {
            _panels[i].IsVisible = i == selected;
        }

        if (selected >= 0)
        {
            _panels[selected].Show();
        }
    }

    private static TabStripItem Header(string icon, string title)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.AddRange([
            new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont, FontSize = 13, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
        ]);
        return new TabStripItem { Content = header, Padding = new Thickness(10, 4), MinHeight = 0 };
    }
}

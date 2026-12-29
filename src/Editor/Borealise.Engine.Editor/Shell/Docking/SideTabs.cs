// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// The window's left dock: its panels (Structure, Extensions, Profiler) as tabs down the left edge, their names turned
/// on their side, and the chosen one beside them. Only the shown panel follows the editor; one that asks
/// (<see cref="ShellPanel.WantsFront"/>) is brought forward.
/// </summary>
internal sealed class SideTabs : DockPanel
{
    private readonly StackPanel _strip = new() { Orientation = Orientation.Vertical };
    private readonly Border _page = new() { Width = 280 };
    private readonly List<(ShellPanel Panel, Border Tab)> _panels = [];
    private readonly SideGrip _grip;
    private int _selected = -1;

    public SideTabs()
    {
        var strip = new Border { Child = _strip, Background = ShellTheme.ChromeDark, Width = 30, BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(0, 0, 1, 0) };
        SetDock(strip, Dock.Left);
        _grip = new SideGrip(_page, Dock.Right);
        SetDock(_grip, Dock.Right);
        Children.AddRange([strip, _grip, _page]);
    }

    /// <summary>The width the window would give it.</summary>
    public void Fit(double width) => _grip.Fit(width);

    /// <summary>The width chosen by hand, if one was.</summary>
    public double? Chosen
    {
        get => _grip.Chosen;
        set => _grip.Chosen = value;
    }

    /// <summary>The title of the tab shown.</summary>
    public string? Front => _selected >= 0 ? _panels[_selected].Panel.Title : null;

    public IEnumerable<ShellPanel> Panels => _panels.Select(p => p.Panel);

    public void Add(ShellPanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        // The name alone, as the turned text's only child: an icon's taller line pushed it out of the strip.
        var tab = new Border
        {
            Cursor = new Cursor(StandardCursorType.Hand),
            Padding = new Thickness(0, 4),
            Margin = new Thickness(0, 0, 0, 2),
            Child = new LayoutTransformControl { LayoutTransform = new RotateTransform(-90), Child = new TextBlock { Text = panel.Title, FontSize = 12, Margin = new Thickness(12, 0) } },
        };
        ToolTip.SetTip(tab, panel.Title);
        var index = _panels.Count;
        tab.PointerPressed += (_, e) =>
        {
            Select(index);
            e.Handled = true;
        };
        _panels.Add((panel, tab));
        _strip.Children.Add(tab);
        if (_selected < 0)
        {
            Select(0);
        }
        else
        {
            Light(tab, false);
        }
    }

    /// <summary>Shows <paramref name="name"/>'s tab; false when this dock has no such panel.</summary>
    public bool Focus(string name)
    {
        var index = _panels.FindIndex(p => p.Panel.Title == name);
        if (index >= 0)
        {
            Select(index);
        }

        return index >= 0;
    }

    public void FrameSelected()
    {
        if (_selected >= 0)
        {
            _panels[_selected].Panel.Frame();
        }
    }

    public void ShowSelected()
    {
        var wanting = _panels.FindIndex(p => p.Panel.WantsFront());
        if (wanting >= 0)
        {
            Select(wanting);
        }

        if (_selected >= 0)
        {
            _panels[_selected].Panel.Show();
        }
    }

    private void Select(int index)
    {
        _selected = index;
        _page.Child = _panels[index].Panel;
        for (var i = 0; i < _panels.Count; i++)
        {
            Light(_panels[i].Tab, i == index);
        }
    }

    private static void Light(Border tab, bool lit)
    {
        tab.Background = lit ? ShellTheme.Accent : Brushes.Transparent;
        ((TextBlock)((LayoutTransformControl)tab.Child!).Child!).Foreground = lit ? Brushes.White : ShellTheme.Muted;
    }
}

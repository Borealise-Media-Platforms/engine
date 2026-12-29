// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// A dock of the shell: its panels as tabs, an icon and a title each; only the shown one follows the editor. Folded, it is only its tabs:
/// a click on the front tab, or a double click beside the tabs, folds and opens it.
/// </summary>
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
        row.Chosen += index =>
        {
            _strip.SelectedIndex = index;
            Open();
        };
        row.DoubleTapped += (_, e) =>
        {
            if (e.Source is Avalonia.Visual at && at.FindAncestorOfType<TabStripItem>(includeSelf: true) is null && at.FindAncestorOfType<Button>(includeSelf: true) is null)
            {
                FoldAsked?.Invoke(!Folded);
            }
        };
        _strip.SelectionChanged += (_, _) => ShowPage();
    }

    public IReadOnlyList<ShellPanel> Panels => _panels;

    public void Add(ShellPanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        _panels.Add(panel);
        _pages.Children.Add(panel);
        var (tab, index) = (CenterTabs.Header(panel.Icon, panel.Title), _panels.Count - 1);
        ToolTip.SetTip(tab, $"{panel.Title} (click again to fold)");
        // Before the strip selects it: a tab that is in front already changes nothing there.
        tab.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.ClickCount == 1 && e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed)
            {
                if (!Folded && _strip.SelectedIndex == index)
                {
                    FoldAsked?.Invoke(true);
                }
                else
                {
                    Open();
                }
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _strip.Items.Add(tab);
        _strip.SelectedIndex = Math.Max(0, _strip.SelectedIndex);
        ShowPage();
    }

    /// <summary>Only the tabs show.</summary>
    public bool Folded
    {
        get;
        set
        {
            field = value;
            _pages.IsVisible = !value;
            ShowPage();
        }
    }

    /// <summary>It should fold (true) or open: its front tab was clicked, or a panel in it has something to show.</summary>
    public event Action<bool>? FoldAsked;

    private void Open()
    {
        if (Folded)
        {
            FoldAsked?.Invoke(false);
        }
    }

    /// <summary>Brings <paramref name="name"/>'s tab to the front, also in a folded dock; false when this dock has no such panel.</summary>
    public bool Focus(string name)
    {
        if (!BringBack(name))
        {
            return false;
        }

        Open();
        return true;
    }

    /// <summary>Puts <paramref name="name"/>'s tab in front and leaves the dock folded if it is.</summary>
    public bool BringBack(string name)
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
    public void FrameSelected() => Shown?.Frame();

    /// <summary>Refreshes the panel shown.</summary>
    public void ShowSelected()
    {
        var wanting = _panels.FindIndex(p => p.WantsFront());
        if (wanting >= 0)
        {
            _strip.SelectedIndex = wanting;
            Open();
        }

        Shown?.Show();
    }

    private ShellPanel? Shown => Folded ? null : Selected;

    private ShellPanel? Selected => _strip.SelectedIndex >= 0 && _strip.SelectedIndex < _panels.Count ? _panels[_strip.SelectedIndex] : null;

    private void ShowPage()
    {
        foreach (var panel in _panels)
        {
            panel.IsVisible = panel == Shown;
        }
    }
}

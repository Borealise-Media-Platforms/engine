// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>A dock of the shell: its panels as tabs, an icon and a title each; only the shown one follows the editor.</summary>
internal sealed class PanelTabs : TabControl
{
    private readonly List<ShellPanel> _panels = [];

    public PanelTabs()
    {
        Background = ShellTheme.Chrome;
        Padding = new Thickness(0);
        TabStripPlacement = Avalonia.Controls.Dock.Top;
    }

    public IReadOnlyList<ShellPanel> Panels => _panels;

    /// <summary>Fluent's theme for tab controls: a subclass would otherwise get none and show nothing.</summary>
    protected override Type StyleKeyOverride => typeof(TabControl);

    public void Add(ShellPanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        _panels.Add(panel);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.AddRange([
            new TextBlock { Text = panel.Icon, FontFamily = ShellTheme.IconFont, FontSize = 13, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = panel.Title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
        ]);
        Items.Add(new TabItem { Header = header, Content = panel, Padding = new Thickness(10, 4), MinHeight = 0, FontSize = 12 });
        SelectedIndex = SelectedIndex < 0 ? 0 : SelectedIndex;
    }

    /// <summary>Brings <paramref name="name"/>'s tab to the front; false when this dock has no such panel.</summary>
    public bool Focus(string name)
    {
        var index = _panels.FindIndex(p => p.Title == name);
        if (index >= 0)
        {
            SelectedIndex = index;
            Loaded += (_, _) => SelectedIndex = index; // a tab control not yet shown selects its first tab when it is
        }

        return index >= 0;
    }

    /// <summary>The frame's update of the panel shown.</summary>
    public void FrameSelected()
    {
        if (SelectedIndex >= 0 && SelectedIndex < _panels.Count)
        {
            _panels[SelectedIndex].Frame();
        }
    }

    /// <summary>Refreshes the panel shown.</summary>
    public void ShowSelected()
    {
        var wanting = _panels.FindIndex(p => p.WantsFront());
        if (wanting >= 0)
        {
            SelectedIndex = wanting;
        }

        if (SelectedIndex >= 0 && SelectedIndex < _panels.Count)
        {
            _panels[SelectedIndex].Show();
        }
    }
}

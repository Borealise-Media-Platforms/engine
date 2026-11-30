// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace MNVTEngine.Editor.Shell;

/// <summary>
/// The workspace layouts as tabs down the window's left edge, their names turned on their side: the built-in ones, then
/// the project's saved ones. A click switches the panels to that arrangement; the chosen tab is lit in the accent.
/// </summary>
internal sealed class LayoutTabs : Border
{
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Vertical };
    private readonly Action<string> _choose;
    private IReadOnlyList<string> _names = [];
    private string _current = "";

    public LayoutTabs(Action<string> choose)
    {
        _choose = choose;
        (Child, Background, Width, BorderBrush, BorderThickness) = (_tabs, ShellTheme.ChromeDark, 26, ShellTheme.Line, new Thickness(0, 0, 1, 0));
    }

    /// <summary>Shows <paramref name="names"/> (rebuilt only when they changed) with <paramref name="current"/> lit.</summary>
    public void Show(IReadOnlyList<string> names, string current)
    {
        if (!names.SequenceEqual(_names))
        {
            _names = names;
            _tabs.Children.Clear();
            foreach (var name in names)
            {
                _tabs.Children.Add(Tab(name));
            }
        }

        if (current != _current)
        {
            _current = current;
            foreach (var tab in _tabs.Children.OfType<Border>())
            {
                var lit = Equals(tab.Tag, current);
                tab.Background = lit ? ShellTheme.Accent : Brushes.Transparent;
                ((TextBlock)((LayoutTransformControl)tab.Child!).Child!).Foreground = lit ? Brushes.White : ShellTheme.Muted;
            }
        }
    }

    private Border Tab(string name)
    {
        var text = new TextBlock { Text = name, FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(12, 0) };
        var tab = new Border
        {
            Tag = name,
            Cursor = new Cursor(StandardCursorType.Hand),
            Padding = new Thickness(0, 4),
            Margin = new Thickness(0, 0, 0, 2),
            Child = new LayoutTransformControl { LayoutTransform = new RotateTransform(-90), Child = text },
        };
        ToolTip.SetTip(tab, $"Layout: {name}");
        tab.PointerPressed += (_, e) =>
        {
            _choose(name);
            Show(_names, name);
            e.Handled = true;
        };
        return tab;
    }
}

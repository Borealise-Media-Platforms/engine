// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>While a game plays: the sign that changes go back at Stop, and the button on each component that keeps them.</summary>
internal sealed partial class PropertiesPanel
{
    private readonly List<(ToggleButton Button, Component Component)> _keeps = [];

    private readonly Border _playing = new()
    {
        Background = ShellTheme.PlayingSoft,
        BorderBrush = ShellTheme.Playing,
        BorderThickness = new Thickness(0, 0, 0, 1),
        Padding = new Thickness(8, 5),
        IsVisible = false,
        Child = new TextBlock { Text = "The game is playing: changes go back at Stop. Press Keep on a component to keep it as it is.", FontSize = 11, Foreground = ShellTheme.Warning, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
    };

    private ToggleButton KeepButton(Component component)
    {
        var button = new ToggleButton { FontSize = 11, Padding = new Thickness(6, 1), MinHeight = 0, Focusable = false, IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) };
        button.Click += (_, e) =>
        {
            _editor.ShellKeep(component, button.IsChecked == true);
            e.Handled = true; // not the foldout as well
        };
        DockPanel.SetDock(button, Dock.Right);
        _keeps.Add((button, component));
        return button;
    }

    private void RefreshKeeps()
    {
        var play = _editor.ShellContext.PlayMode;
        foreach (var (button, component) in _keeps)
        {
            button.IsVisible = play.IsPlaying;
            if (!play.IsPlaying || component.IsDestroyed)
            {
                continue;
            }

            var (made, kept) = (_editor.ShellKept.IsMade(component.GameObject), _editor.ShellKept.IsKept(component));
            button.IsEnabled = play.CanKeep(component.GameObject);
            button.IsChecked = kept;
            button.Content = kept ? "Kept" : "Keep";
            ToolTip.SetTip(button, !button.IsEnabled ? "This object is not in the scene being edited: the game went on to another one"
                : made ? "This object was made while playing. Keep puts it into the scene at Stop, whole and with what is under it"
                : "Keep this component as it is now after Stop; what you change on it later is kept as well");
        }
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>
/// A tool window of the shell (About, Preferences, ...): owned by the main window, sized to its content, in the
/// shell's colours. Rows of a label and a value are laid out with <see cref="Rows"/>.
/// </summary>
internal class ShellDialog : Window
{
    public ShellDialog(string title, double width)
    {
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ShellTheme.Chrome;
        Focusable = true;
        Opened += (_, _) =>
        {
            Activate(); // some window managers on Linux leave the keyboard with the window before
            Focus(); // Escape works at once; a dialog with a field gives it the focus afterwards
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape)
            {
                Close();
            }
        };
    }

    /// <summary>The dialog's answers in a row, and Cancel, which only closes it.</summary>
    protected static StackPanel Buttons(Window dialog, params (string Text, Action Run)[] answers)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (text, run) in answers.Append(("Cancel", dialog.Close)))
        {
            var button = new Button { Content = text, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = row.Children.Count == 0 }; // Enter: the first answer
            if (button.IsDefault)
            {
                button.Classes.Add("accent");
            }

            button.Click += (_, _) => run();
            row.Children.Add(button);
        }

        return row;
    }

    /// <summary>Muted names beside their values, selectable for copying.</summary>
    public static Grid Rows(IEnumerable<(string Name, string Value)> rows)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        foreach (var (name, value) in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = name, Foreground = ShellTheme.Muted, Margin = new Thickness(0, 2, 16, 2) };
            var text = new SelectableTextBlock { Text = value, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 2) };
            Grid.SetRow(label, grid.RowDefinitions.Count - 1);
            Grid.SetRow(text, grid.RowDefinitions.Count - 1);
            Grid.SetColumn(text, 1);
            grid.Children.AddRange([label, text]);
        }

        return grid;
    }

    /// <summary>Muted help text under a control.</summary>
    public static TextBlock Note(string text) => new() { Text = text, Foreground = ShellTheme.Muted, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    protected static StackPanel Body(params Control[] children)
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Stretch };
        panel.Children.AddRange(children);
        return panel;
    }
}

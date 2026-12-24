// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>The controls of a settings window, each told its value and how to set it: what ImGui's widgets were there.</summary>
internal static class SettingsRows
{
    public static TextBlock Section(string title) =>
        new() { Text = title, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };

    public static CheckBox Check(string label, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = label, IsChecked = value, MinHeight = 0, Padding = new Thickness(6, 0, 0, 0) };
        box.IsCheckedChanged += (_, _) => set(box.IsChecked == true);
        return box;
    }

    /// <summary>A number box; the value is kept within <paramref name="minimum"/>..<paramref name="maximum"/>.</summary>
    public static Control Number(string label, double value, double minimum, double maximum, Action<double> set, double step = 1)
    {
        var box = new NumericUpDown { Value = (decimal)value, Minimum = (decimal)minimum, Maximum = (decimal)maximum, Increment = (decimal)step, Width = 150, FormatString = step < 1 ? "0.##" : "0" };
        box.ValueChanged += (_, e) => set((double)(e.NewValue ?? (decimal)minimum));
        return Labelled(label, box);
    }

    public static Control Slider(string label, float value, float minimum, float maximum, Action<float> set)
    {
        var slider = new Avalonia.Controls.Slider { Minimum = minimum, Maximum = maximum, Value = value, Width = 200 };
        slider.ValueChanged += (_, e) => set((float)e.NewValue);
        return Labelled(label, slider);
    }

    public static Control Combo(string label, IReadOnlyList<string> items, int index, Action<int> set)
    {
        var combo = new ComboBox { ItemsSource = items, SelectedIndex = index, Width = 200 };
        combo.SelectionChanged += (_, _) => set(Math.Max(0, combo.SelectedIndex));
        return Labelled(label, combo);
    }

    public static Control Text(string label, string value, Action<string> set, double width = 260)
    {
        var box = new TextBox { Text = value, Width = width };
        box.TextChanged += (_, _) => set(box.Text ?? "");
        return Labelled(label, box);
    }

    /// <summary>A control with its name before it, the names lined up.</summary>
    public static Control Labelled(string label, Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        // The control may be narrower than it wants where there is no room for it, as in Properties.
        var row = new Grid { ColumnDefinitions = [new ColumnDefinition(1, GridUnitType.Star) { MaxWidth = 150 }, new ColumnDefinition(1.6, GridUnitType.Star) { MaxWidth = double.IsNaN(control.Width) ? double.PositiveInfinity : control.Width }] };
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        (control.Width, control.MinWidth, control.HorizontalAlignment) = (double.NaN, 0, HorizontalAlignment.Stretch);
        Grid.SetColumn(control, 1);
        row.Children.AddRange([text, control]);
        return row;
    }
}

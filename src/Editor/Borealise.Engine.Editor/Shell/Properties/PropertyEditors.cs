// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// The Properties grid's editors, each a <see cref="PropertyRow"/>: numbers (typed, or scrubbed by dragging the name),
/// vectors with red, green and blue X, Y and Z, text, switches, choices, colors as a swatch and hex, and read-only
/// values. A value is applied when typing ends (Enter, or leaving the field) through the setter, which queues the edit.
/// </summary>
internal static class PropertyEditors
{
    private static readonly IBrush[] AxisBrushes = [new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xC8, 0x3C, 0x3C)), new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x3C, 0xA0, 0x46)), new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x32, 0x6E, 0xD2)), new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x80, 0x80, 0x88))];
    private static readonly string[] AxisNames = ["X", "Y", "Z", "W"];

    public static PropertyRow Number(string label, Func<double> get, Action<double> set, double step, bool integer = false)
    {
        var box = Field();
        Commit(box, text =>
        {
            if (Parse(text) is not { } value)
            {
                return null;
            }

            set(integer ? Math.Round(value) : value);
            return true;
        });
        return new PropertyRow(label, box, () => Show(box, Format(get())), dx => set(integer ? Math.Round(get() + Math.Round(dx)) : get() + (dx * step)));
    }

    public static PropertyRow Vector(string label, int count, Func<double[]> get, Action<double[]> set, double step, string[]? names = null)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", count))) };
        var boxes = new TextBox[count];
        for (var i = 0; i < count; i++)
        {
            var axis = i;
            boxes[i] = Field();
            Commit(boxes[i], text =>
            {
                if (Parse(text) is not { } value)
                {
                    return null;
                }

                var values = get();
                values[axis] = value;
                set(values);
                return true;
            });
            var cell = new DockPanel { Margin = new Thickness(0, 0, i < count - 1 ? 3 : 0, 0) };
            var badge = new Border { Background = AxisBrushes[i], Width = 16, Child = new TextBlock { Text = (names ?? AxisNames)[i], FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            DockPanel.SetDock(badge, Dock.Left);
            cell.Children.AddRange([badge, boxes[i]]);
            Grid.SetColumn(cell, i);
            row.Children.Add(cell);
        }

        return new PropertyRow(label, row, () =>
        {
            var values = get();
            for (var i = 0; i < count; i++)
            {
                Show(boxes[i], Format(values[i]));
            }
        });
    }

    public static PropertyRow Text(string label, Func<string> get, Action<string> set)
    {
        var box = Field();
        Commit(box, text =>
        {
            set(text);
            return true;
        });
        return new PropertyRow(label, box, () => Show(box, get()));
    }

    public static PropertyRow Switch(string label, Func<bool> get, Action<bool> set)
    {
        var check = new CheckBox { Focusable = false, MinHeight = 0, Padding = new Thickness(0) };
        check.Click += (_, _) => set(check.IsChecked == true);
        return new PropertyRow(label, check, () => check.IsChecked = get());
    }

    public static PropertyRow Choice(string label, IReadOnlyList<string> names, Func<string> get, Action<string> set)
    {
        var combo = new ComboBox { ItemsSource = names, FontSize = 12, MinHeight = 22, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 0) };
        var showing = false;
        combo.SelectionChanged += (_, _) =>
        {
            if (!showing && combo.SelectedItem is string name)
            {
                set(name);
            }
        };
        return new PropertyRow(label, combo, () =>
        {
            showing = true;
            combo.SelectedItem = get();
            showing = false;
        });
    }

    /// <summary>
    /// A reference: shows the current value's name, and lists the candidates (scene objects, assets) only when it opens,
    /// since they change while the row stays.
    /// </summary>
    /// <param name="fromObject">What an object dragged here from Structure gives; null when it does not fit.</param>
    public static PropertyRow Pick(string label, Func<IReadOnlyList<(string Name, object? Value)>> candidates, Func<string> get, Action<object?> set, Func<GameObject, object?>? fromObject = null)
    {
        var combo = new ComboBox { FontSize = 12, MinHeight = 22, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 0) };
        IReadOnlyList<(string Name, object? Value)> listed = [];
        string? shown = null;
        var showing = false;
        void Show(IReadOnlyList<string> names, int index)
        {
            showing = true;
            combo.ItemsSource = names;
            combo.SelectedIndex = index;
            showing = false;
        }

        combo.DropDownOpened += (_, _) =>
        {
            listed = candidates();
            shown = null; // the next refresh puts the current value back
            Show([.. listed.Select(c => c.Name)], -1);
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (!showing && combo.SelectedIndex is var index && index >= 0 && index < listed.Count)
            {
                set(listed[index].Value);
            }
        };
        if (fromObject is not null)
        {
            ObjectDrop.Allow(combo, o => fromObject(o) is not null, o => set(fromObject(o)));
            ToolTip.SetTip(combo, "Choose one, or drag an object here from Structure");
        }

        return new PropertyRow(label, combo, () =>
        {
            if (!combo.IsDropDownOpen && get() is var text && text != shown)
            {
                shown = text;
                Show([text], 0);
            }
        });
    }

    /// <summary>A color: a swatch, which opens a picker, and its hex (#RRGGBBAA), typed.</summary>
    public static PropertyRow Color(string label, Func<Mathematics.Color> get, Action<Mathematics.Color> set)
    {
        var (cell, refresh) = ColorField(get, set);
        return new PropertyRow(label, cell, refresh);
    }

    /// <summary>The same without its row, and how to show the color it has now.</summary>
    public static (Control Field, Action Refresh) ColorField(Func<Mathematics.Color> get, Action<Mathematics.Color> set)
    {
        var swatch = new Border { Width = 22, Margin = new Thickness(0, 0, 4, 0), BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(1), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
        ToolTip.SetTip(swatch, "Pick a color");
        swatch.PointerPressed += (_, e) =>
        {
            var picker = new ColorPicker(set);
            picker.Show(get());
            new Flyout { Content = picker, Placement = PlacementMode.LeftEdgeAlignedTop }.ShowAt(swatch);
            e.Handled = true;
        };
        var box = Field();
        Commit(box, text =>
        {
            if (TryHex(text) is not { } color)
            {
                return null;
            }

            set(color);
            return true;
        });
        var cell = new DockPanel();
        DockPanel.SetDock(swatch, Dock.Left);
        cell.Children.AddRange([swatch, box]);
        return (cell, () =>
        {
            var c = get();
            swatch.Background = new SolidColorBrush(Avalonia.Media.Color.FromArgb(Byte(c.A), Byte(c.R), Byte(c.G), Byte(c.B)));
            Show(box, Hex(c));
        });
    }

    public static PropertyRow ReadOnly(string label, Func<string> get, string tooltip)
    {
        var text = new TextBlock { FontSize = 12, Foreground = ShellTheme.Muted, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(text, tooltip);
        return new PropertyRow(label, text, () => text.Text = get());
    }

    public static string Format(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static double? Parse(string? text) =>
        double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

    public static string Hex(Mathematics.Color c) => $"#{Byte(c.R):X2}{Byte(c.G):X2}{Byte(c.B):X2}{Byte(c.A):X2}";

    public static Mathematics.Color? TryHex(string? text)
    {
        var hex = text?.Trim().TrimStart('#') ?? "";
        if (hex.Length is not (6 or 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
        {
            return null;
        }

        v = hex.Length == 6 ? (v << 8) | 0xFF : v;
        return new Mathematics.Color(((v >> 24) & 0xFF) / 255f, ((v >> 16) & 0xFF) / 255f, ((v >> 8) & 0xFF) / 255f, (v & 0xFF) / 255f);
    }

    private static byte Byte(float channel) => (byte)Math.Clamp(MathF.Round(channel * 255f), 0f, 255f);

    private static TextBox Field() => new() { FontSize = 12, MinHeight = 22, MinWidth = 0, Padding = new Thickness(5, 2), VerticalContentAlignment = VerticalAlignment.Center, Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0) };

    /// <summary>Applies the text on Enter or when the field loses focus; a text the setter refuses (null) is put back.</summary>
    private static void Commit(TextBox box, Func<string, bool?> apply)
    {
        var field = new FieldText();
        void Apply()
        {
            if (!field.Take(box.Text ?? "", apply))
            {
                box.Text = field.Shown;
            }
        }

        box.Tag = field;
        box.LostFocus += (_, _) => Apply();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Apply();
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.Escape)
            {
                box.Text = field.Shown;
                e.Handled = true;
            }
        };
    }

    /// <summary>Shows <paramref name="text"/> unless the field is being typed in.</summary>
    private static void Show(TextBox box, string text)
    {
        if (box.Tag is FieldText field ? field.Show(text, box.IsFocused) && box.Text != text : !box.IsFocused && box.Text != text)
        {
            box.Text = text;
        }
    }
}

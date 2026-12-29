// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// The Properties grid's editors, each a <see cref="PropertyRow"/>: numbers (typed, or scrubbed by dragging the name),
/// vectors with red, green and blue X, Y and Z, text, switches, choices, colors as a swatch and hex, and read-only
/// values. A value is applied when typing ends (Enter, or leaving the field) through the setter, which queues the edit. A number can be typed
/// as a sum (<see cref="Sums"/>). With several objects selected an editor is told by <c>differs</c> that their values are not the same (of a
/// vector: which of its numbers) and shows <see cref="Various"/>; what is typed then goes to all of them.
/// </summary>
internal static class PropertyEditors
{
    /// <summary>Stands for values that are not the same on all the selected objects.</summary>
    public const string Various = "\u2014";

    private const string VariousTip = "The selected objects have different values here";

    /// <summary>Behind the white X, Y, Z and W.</summary>
    internal static readonly IBrush[] AxisBrushes = [new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0xC8, 0x3C, 0x3C)), new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x2E, 0x80, 0x38)), new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x32, 0x6E, 0xD2)), new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0x6C, 0x6C, 0x74))];
    private static readonly string[] AxisNames = ["X", "Y", "Z", "W"];

    /// <param name="empty">What an empty field means, such as no limit; that value shows as an empty field.</param>
    public static PropertyRow Number(string label, Func<double> get, Action<double> set, double step, bool integer = false, Func<int, bool>? differs = null, double? empty = null)
    {
        var box = Field();
        Commit(box, text =>
        {
            if (Parse(text, empty) is not { } value)
            {
                return null;
            }

            set(integer ? Math.Round(value) : value);
            return true;
        }, Sums.Result);
        return new PropertyRow(label, box, () => Show(box, differs?.Invoke(0) == true ? Various : Format(get(), empty)), dx => set(integer ? Math.Round(get() + Math.Round(dx)) : get() + (dx * step)));
    }

    /// <summary>A number between two others: a slider, and a field for the exact value.</summary>
    public static PropertyRow Slider(string label, Func<double> get, Action<double> set, double min, double max, bool integer = false, Func<int, bool>? differs = null)
    {
        var digits = max > min ? (int)Math.Clamp(Math.Ceiling(3 - Math.Log10(max - min)), 0, 6) : 3; // a thousandth of the way is close enough for a drag
        void Take(double value) => set(Math.Clamp(integer ? Math.Round(value) : value, min, max));
        var box = Field();
        box.Width = 58;
        Commit(box, text =>
        {
            if (Parse(text) is not { } value)
            {
                return null;
            }

            Take(value);
            return true;
        }, Sums.Result);
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = integer ? 1 : (max - min) / 100, LargeChange = integer ? 1 : (max - min) / 10, MinHeight = 0, Margin = new Thickness(2, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var margin in new[] { "SliderPreContentMargin", "SliderPostContentMargin" })
        {
            slider.Resources[margin] = new GridLength(0); // Fluent leaves room for ticks, and a row is lower than that
        }

        (slider.Resources["SliderHorizontalThumbWidth"], slider.Resources["SliderHorizontalThumbHeight"], slider.Resources["SliderHorizontalHeight"]) = (14d, 14d, 16d);
        var (showing, dragging) = (false, false);
        void Drag(bool on) => PropertyRow.Scrubbing = dragging = on; // the whole drag is one undo step
        slider.AddHandler(InputElement.PointerPressedEvent, (_, _) => Drag(true), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        slider.AddHandler(InputElement.PointerReleasedEvent, (_, _) => Drag(false), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        slider.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => Drag(false), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        slider.DetachedFromVisualTree += (_, _) =>
        {
            if (dragging)
            {
                Drag(false);
            }
        };
        slider.PropertyChanged += (_, e) =>
        {
            if (!showing && e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty)
            {
                Take(Math.Round(slider.Value, digits));
            }
        };
        var cell = new DockPanel();
        DockPanel.SetDock(box, Dock.Right);
        cell.Children.AddRange([box, slider]);
        return new PropertyRow(label, cell, () =>
        {
            var various = differs?.Invoke(0) == true;
            Show(box, various ? Various : Format(get()));
            slider.Opacity = various ? 0.5 : 1;
            if (!dragging)
            {
                showing = true;
                slider.Value = Math.Clamp(get(), min, max);
                showing = false;
            }
        }, dx => Take(integer ? Math.Round(get() + Math.Round(dx)) : get() + (dx * (max - min) / 300)));
    }

    public static PropertyRow Vector(string label, int count, Func<double[]> get, Action<double[]> set, double step, string[]? names = null, Func<int, bool>? differs = null) =>
        Vector(label, count, get, (values, _) => set(values), step, names, differs);

    /// <param name="set">Takes all the numbers, and which of them was typed.</param>
    public static PropertyRow Vector(string label, int count, Func<double[]> get, Action<double[], int> set, double step, string[]? names = null, Func<int, bool>? differs = null)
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
                set(values, axis);
                return true;
            }, Sums.Result);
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
                Show(boxes[i], differs?.Invoke(i) == true ? Various : Format(values[i]));
            }
        });
    }

    /// <param name="lines">More than one: a box of this height below the name, where Enter begins a new line and Ctrl+Enter applies.</param>
    public static PropertyRow Text(string label, Func<string> get, Action<string> set, int lines = 1, Func<int, bool>? differs = null)
    {
        var box = Field();
        if (lines > 1)
        {
            (box.AcceptsReturn, box.NewLine, box.TextWrapping, box.VerticalContentAlignment) = (true, "\n", TextWrapping.Wrap, VerticalAlignment.Top);
            (box.Height, box.Margin) = ((lines * 16) + 8, new Thickness(18, 1, 6, 3));
        }

        Commit(box, text =>
        {
            set(text);
            return true;
        });
        void Refresh() => Show(box, differs?.Invoke(0) == true ? Various : get());
        return lines > 1 ? new PropertyRow(label, new Border { MinHeight = 22 }, Refresh).Below(box) : new PropertyRow(label, box, Refresh);
    }

    public static PropertyRow Switch(string label, Func<bool> get, Action<bool> set, Func<int, bool>? differs = null)
    {
        var check = new CheckBox { MinHeight = 0, Padding = new Thickness(0) };
        var various = false;
        check.Click += (_, _) => set(various || check.IsChecked == true); // some on and some off: a click turns all on
        return new PropertyRow(label, check, () =>
        {
            various = differs?.Invoke(0) == true;
            check.IsChecked = various ? null : get();
            ToolTip.SetTip(check, various ? VariousTip : null);
        });
    }

    public static PropertyRow Choice(string label, IReadOnlyList<string> names, Func<string> get, Action<string> set, Func<int, bool>? differs = null)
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
            var various = differs?.Invoke(0) == true;
            showing = true;
            combo.PlaceholderText = various ? Various : "";
            combo.SelectedItem = various ? null : get();
            showing = false;
        });
    }

    /// <summary>
    /// A reference: shows the current value's name, and lists the candidates (scene objects, assets) only when it opens,
    /// since they change while the row stays.
    /// </summary>
    /// <param name="fromObject">What an object dragged here from Structure gives; null when it does not fit.</param>
    public static PropertyRow Pick(string label, Func<IReadOnlyList<(string Name, object? Value)>> candidates, Func<string> get, Action<object?> set, Func<GameObject, object?>? fromObject = null, Func<int, bool>? differs = null)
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
            if (!combo.IsDropDownOpen && (differs?.Invoke(0) == true ? Various : get()) is var text && text != shown)
            {
                shown = text;
                Show([text], 0);
            }
        });
    }

    /// <summary>A color: a swatch, which opens a picker, and its hex (#RRGGBBAA), typed.</summary>
    public static PropertyRow Color(string label, Func<Mathematics.Color> get, Action<Mathematics.Color> set, Func<int, bool>? differs = null)
    {
        var (cell, refresh) = ColorField(get, set, differs);
        return new PropertyRow(label, cell, refresh);
    }

    /// <summary>A color that may be left out: then its swatch shows <paramref name="without"/>, what it is instead, and the field is empty.</summary>
    /// <param name="more">Colors the picker offers beside its usual ones, with their names.</param>
    public static PropertyRow ColorOrNone(string label, Func<Mathematics.Color?> get, Action<Mathematics.Color?> set, Func<Mathematics.Color> without, Func<IReadOnlyList<(string Name, Mathematics.Color Color)>>? more = null, Func<int, bool>? differs = null)
    {
        var (cell, refresh) = ColorField(get, set, without, more, differs);
        return new PropertyRow(label, cell, refresh);
    }

    /// <summary>A color's field without its row, and how to show the color it has now.</summary>
    public static (Control Field, Action Refresh) ColorField(Func<Mathematics.Color> get, Action<Mathematics.Color> set, Func<int, bool>? differs = null) =>
        ColorField(() => get(), v => set(v!.Value), null, null, differs);

    private static (Control Field, Action Refresh) ColorField(Func<Mathematics.Color?> get, Action<Mathematics.Color?> set, Func<Mathematics.Color>? without, Func<IReadOnlyList<(string Name, Mathematics.Color Color)>>? more, Func<int, bool>? differs)
    {
        Mathematics.Color Seen() => get() ?? without?.Invoke() ?? Mathematics.Color.White;
        var swatch = new Border { Width = 22, Margin = new Thickness(0, 0, 4, 0), BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(1), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
        ToolTip.SetTip(swatch, without is null ? "Pick a color" : "Pick a color; a pale one is the theme's");
        swatch.PointerPressed += (_, e) =>
        {
            var picker = new ColorPicker(c => set(c), more?.Invoke());
            picker.Show(Seen());
            new Flyout { Content = picker, Placement = PlacementMode.LeftEdgeAlignedTop }.ShowAt(swatch);
            e.Handled = true;
        };
        var box = Field();
        Commit(box, text =>
        {
            var none = without is not null && string.IsNullOrWhiteSpace(text);
            if (!none && TryHex(text) is null)
            {
                return null;
            }

            set(none ? null : TryHex(text));
            return true;
        });
        var cell = new DockPanel();
        DockPanel.SetDock(swatch, Dock.Left);
        var clear = without is null ? null : ShellTheme.IconButton(Icons.X, "No color of its own: the theme's", () => set(null), 20);
        if (clear is not null)
        {
            DockPanel.SetDock(clear, Dock.Right);
            cell.Children.Add(clear);
        }

        cell.Children.AddRange([swatch, box]);
        return (cell, () =>
        {
            var c = Seen();
            var own = get() is not null;
            var various = differs?.Invoke(0) == true;
            swatch.Background = various ? Brushes.Transparent : new SolidColorBrush(Avalonia.Media.Color.FromArgb(Byte(c.A), Byte(c.R), Byte(c.G), Byte(c.B)));
            Show(box, various ? Various : own ? Hex(c) : "");
            if (clear is not null)
            {
                clear.IsVisible = own || various;
                box.PlaceholderText = own || various ? "" : Hex(c);
                swatch.Opacity = own || various ? 1 : 0.6;
            }
        });
    }

    public static PropertyRow ReadOnly(string label, Func<string> get, string tooltip)
    {
        var text = new TextBlock { FontSize = 12, Foreground = ShellTheme.Muted, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(text, tooltip);
        return new PropertyRow(label, text, () => text.Text = get());
    }

    public static string Format(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static string Format(double value, double? empty) => value.Equals(empty) ? "" : Format(value);

    /// <summary>A typed number or sum; null when it is neither.</summary>
    public static double? Parse(string? text) => Sums.Read(text);

    /// <summary>The same where an empty field means something.</summary>
    public static double? Parse(string? text, double? empty) => string.IsNullOrWhiteSpace(text) ? empty : Parse(text);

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
    /// <param name="tidy">What to put in place of the text before that, a sum's result; null leaves it.</param>
    private static void Commit(TextBox box, Func<string, bool?> apply, Func<string?, string?>? tidy = null)
    {
        var field = new FieldText();
        void Apply()
        {
            if (field.Shown == Various && box.Text != Various)
            {
                box.Text = box.Text?.Replace(Various, "", StringComparison.Ordinal); // typed beside the sign
            }

            if (tidy?.Invoke(box.Text) is { } result)
            {
                box.Text = result;
            }

            if (!field.Take(box.Text ?? "", apply))
            {
                box.Text = field.Shown;
            }
        }

        box.Tag = field;
        box.LostFocus += (_, _) => Apply();
        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && (!box.AcceptsReturn || e.KeyModifiers.HasFlag(KeyModifiers.Control)))
            {
                Apply();
                e.Handled = true;
            }
            else if (e.Key == Avalonia.Input.Key.Escape)
            {
                box.Text = field.Shown;
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>Shows <paramref name="text"/> unless the field is being typed in.</summary>
    private static void Show(TextBox box, string text)
    {
        if (box.Tag is FieldText field ? field.Show(text, box.IsFocused) && box.Text != text : !box.IsFocused && box.Text != text)
        {
            box.Text = text;
            ToolTip.SetTip(box, text == Various ? VariousTip : null);
        }
    }
}

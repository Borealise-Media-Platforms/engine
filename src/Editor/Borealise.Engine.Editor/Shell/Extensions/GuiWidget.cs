// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Extensions;

/// <summary>
/// One widget of <see cref="AvaloniaEditorGui"/> and its control, kept from pass to pass. It remembers what the user
/// did since the last pass (clicked, typed, toggled) and hands it to the next call, as ImGui returns it in its frame.
/// </summary>
internal sealed class GuiWidget
{
    private static readonly IBrush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x73, 0x66));
    private static readonly IBrush Green = new SolidColorBrush(Color.FromRgb(0x73, 0xD9, 0x8C));
    private readonly Action _interacted;
    private bool _clicked;
    private string? _typed;
    private bool? _toggled;
    private bool _quiet;

    public GuiWidget(Kind kind, string label, Action interacted)
    {
        (WidgetKind, Key, _interacted) = (kind, KeyOf(kind, label), interacted);
        var shown = Shown(label);
        Control = kind switch
        {
            Kind.Heading => new TextBlock { FontWeight = FontWeight.SemiBold, FontSize = 13, Margin = new Thickness(0, 6, 0, 2) },
            Kind.Text => new TextBlock { FontSize = 12 },
            Kind.Muted => new TextBlock { FontSize = 12, Foreground = ShellTheme.Muted },
            Kind.Error => new TextBlock { FontSize = 12, Foreground = Red, TextWrapping = TextWrapping.Wrap },
            Kind.Success => new TextBlock { FontSize = 12, Foreground = Green, TextWrapping = TextWrapping.Wrap },
            Kind.Paragraph => new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap },
            Kind.Button => Clickable(new Button { Content = shown, FontSize = 12, Padding = new Thickness(8, 2) }),
            Kind.Selectable => Clickable(new ToggleButton { Content = shown, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, Padding = new Thickness(6, 2) }),
            Kind.Section => Toggle(new ToggleButton { IsChecked = null, FontSize = 12, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) }),
            Kind.Checkbox => Toggle(new CheckBox { Content = shown, FontSize = 12, MinHeight = 0 }),
            Kind.TextField => Field(shown),
            Kind.Progress => new Grid { Children = { new ProgressBar { Minimum = 0, Maximum = 1, Height = 18 }, new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } },
            Kind.Separator => new Border { Height = 1, Background = ShellTheme.Line, Margin = new Thickness(0, 4) },
            _ => new Border { Height = 6 },
        };
    }

    public enum Kind
    {
        Heading, Text, Muted, Error, Success, Paragraph, Button, TextField, Checkbox, Selectable, Section, Separator, Space, Progress,
    }

    public Kind WidgetKind { get; }

    /// <summary>What a widget is matched by between passes: its kind, and its label unless it is text.</summary>
    public string Key { get; }

    public Control Control { get; }

    /// <summary>What has the keyboard when the user is in this widget.</summary>
    public Control Focusable => Control is DockPanel row ? row.Children[^1] : Control;

    public static string KeyOf(Kind kind, string label) =>
        HasLabel(kind) ? $"{kind}:{label}" : kind.ToString();

    /// <summary>Whether its label tells it from others of its kind; the texts' change from pass to pass.</summary>
    public static bool HasLabel(Kind kind) =>
        kind is not (Kind.Heading or Kind.Text or Kind.Muted or Kind.Error or Kind.Success or Kind.Paragraph or Kind.Separator or Kind.Space or Kind.Progress);

    /// <summary>The text shown for a label: what comes before "##" (the rest only keeps labels apart).</summary>
    public static string Shown(string label) => label.IndexOf("##", StringComparison.Ordinal) is var cut and >= 0 ? label[..cut] : label;

    public void ShowText(string text)
    {
        if (Control is TextBlock block && block.Text != text)
        {
            block.Text = text;
        }
    }

    public bool Button(bool enabled)
    {
        Control.IsEnabled = enabled;
        return Take(ref _clicked) && enabled;
    }

    public bool Selectable(bool selected)
    {
        Quietly(() => ((ToggleButton)Control).IsChecked = selected);
        return Take(ref _clicked);
    }

    public bool Checkbox(ref bool value)
    {
        var box = (CheckBox)Control;
        if (_toggled is { } toggled)
        {
            (_toggled, value) = (null, toggled);
            return true;
        }

        var shown = value;
        Quietly(() => box.IsChecked = shown);
        return false;
    }

    public bool Section(bool openByDefault)
    {
        var header = (ToggleButton)Control;
        Quietly(() => header.IsChecked ??= openByDefault);
        _toggled = null;
        var open = header.IsChecked == true;
        header.Content = (open ? "▾  " : "▸  ") + Shown(Key[(Key.IndexOf(':', StringComparison.Ordinal) + 1)..]);
        return open;
    }

    public bool TextField(ref string value, bool password, int maxLength)
    {
        var box = (TextBox)((DockPanel)Control).Children[^1];
        (box.PasswordChar, box.MaxLength) = (password ? '•' : default, Math.Clamp(maxLength, 1, 65536));
        if (_typed is { } typed)
        {
            (_typed, value) = (null, typed);
            return true;
        }

        if (!box.IsFocused && box.Text != (value ?? ""))
        {
            box.Text = value ?? "";
        }

        return false;
    }

    public void Progress(float fraction, string? caption)
    {
        var grid = (Grid)Control;
        ((ProgressBar)grid.Children[0]).Value = Math.Clamp(fraction, 0f, 1f);
        ((TextBlock)grid.Children[1]).Text = caption ?? "";
    }

    /// <summary>Shows a value from the extension without taking it for the user's.</summary>
    private void Quietly(Action set)
    {
        _quiet = true;
        set();
        _quiet = false;
    }

    private static bool Take(ref bool flag)
    {
        var value = flag;
        flag = false;
        return value;
    }

    private T Clickable<T>(T button)
        where T : Button
    {
        button.Click += (_, _) =>
        {
            _clicked = true;
            _interacted();
        };
        return button;
    }

    private T Toggle<T>(T toggle)
        where T : ToggleButton
    {
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_quiet)
            {
                return;
            }

            _toggled = toggle.IsChecked == true;
            _interacted();
        };
        return toggle;
    }

    private DockPanel Field(string label)
    {
        var box = new TextBox { FontSize = 12, MinHeight = 22, Padding = new Thickness(4, 1), MinWidth = 120 };
        box.TextChanged += (_, _) =>
        {
            if (box.IsFocused)
            {
                _typed = box.Text ?? "";
                _interacted();
            }
        };
        var cell = new DockPanel();
        if (label.Length > 0)
        {
            var caption = new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(caption, Dock.Left);
            cell.Children.Add(caption);
        }

        cell.Children.Add(box);
        return cell;
    }
}

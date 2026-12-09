// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Audio;

namespace Borealise.Engine.Editor.Shell.Mixing;

/// <summary>
/// One insert effect of a channel strip: its on switch and its name, which opens the effect's parameters (a slider each,
/// logarithmic ones on a log scale), Move up and Remove. <c>edited</c> is told of a value change, <c>reordered</c> of a
/// change to the list (the strip is then rebuilt).
/// </summary>
internal sealed class EffectSlot : DockPanel
{
    public EffectSlot(List<AudioEffectSettings> effects, int index, double width, Action edited, Action reordered)
    {
        var effect = effects[index];
        var definition = AudioEffects.Find(effect.Type);
        Width = width;
        var on = new CheckBox { IsChecked = effect.Enabled, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), Focusable = false };
        on.Click += (_, _) =>
        {
            effect.Enabled = on.IsChecked == true;
            edited();
        };
        SetDock(on, Avalonia.Controls.Dock.Left);
        var name = new Button { Content = definition?.DisplayName ?? effect.Type + " (unknown)", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(4, 2), Focusable = false };
        name.Flyout = new Flyout { Content = Editor(effects, index, definition, edited, reordered) };
        Children.AddRange([on, name]);
    }

    /// <summary>The slider position for a value: its log10 on a logarithmic parameter.</summary>
    public static double ToSlider(AudioEffectParameter parameter, float value) =>
        parameter.Logarithmic ? Math.Log10(Math.Max(value, 1e-6f)) : value;

    public static float FromSlider(AudioEffectParameter parameter, double position) =>
        Math.Clamp(parameter.Logarithmic ? (float)Math.Pow(10, position) : (float)position, parameter.Min, parameter.Max);

    private static StackPanel Editor(List<AudioEffectSettings> effects, int index, AudioEffectDefinition? definition, Action edited, Action reordered)
    {
        var effect = effects[index];
        var panel = new StackPanel { Spacing = 6, Width = 300 };
        panel.Children.Add(new TextBlock { Text = definition?.DisplayName ?? effect.Type, FontWeight = Avalonia.Media.FontWeight.SemiBold });
        if (definition is null)
        {
            panel.Children.Add(new TextBlock { Text = "This engine has no such effect: it is skipped.", Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        }

        foreach (var parameter in definition?.Parameters ?? [])
        {
            var readout = new TextBlock { Text = Format(parameter, effect.Get(parameter)), Width = 80, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider
            {
                Minimum = ToSlider(parameter, parameter.Min),
                Maximum = ToSlider(parameter, parameter.Max),
                Value = ToSlider(parameter, effect.Get(parameter)),
                Width = 140,
            };
            slider.ValueChanged += (_, e) =>
            {
                var value = FromSlider(parameter, e.NewValue);
                effect.Parameters[parameter.Name] = value;
                readout.Text = Format(parameter, value);
                edited();
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.AddRange([new TextBlock { Text = parameter.Label, Width = 70, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, slider, readout]);
            panel.Children.Add(row);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (index > 0)
        {
            var up = new Button { Content = "Move up", FontSize = 12 };
            up.Click += (_, _) =>
            {
                (effects[index - 1], effects[index]) = (effects[index], effects[index - 1]);
                reordered();
            };
            buttons.Children.Add(up);
        }

        var remove = new Button { Content = "Remove", FontSize = 12 };
        remove.Click += (_, _) =>
        {
            effects.RemoveAt(index);
            reordered();
        };
        buttons.Children.Add(remove);
        panel.Children.Add(buttons);
        return panel;
    }

    private static string Format(AudioEffectParameter parameter, float value) => parameter.Unit switch
    {
        "Hz" => value.ToString("0", CultureInfo.InvariantCulture) + " Hz",
        "dB" => value.ToString("0.0", CultureInfo.InvariantCulture) + " dB",
        "ms" => value.ToString("0.0", CultureInfo.InvariantCulture) + " ms",
        ":1" => value.ToString("0.0", CultureInfo.InvariantCulture) + ":1",
        _ => value.ToString("0.00", CultureInfo.InvariantCulture),
    };
}

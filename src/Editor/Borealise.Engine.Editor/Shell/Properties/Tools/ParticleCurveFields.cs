// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Particles;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A min/max curve or gradient: its mode, then what the mode needs (a constant, a range, curves with a multiplier;
/// a color, two colors, gradients with the selected key's color or alpha). Changing the mode rebuilds the block.
/// </summary>
internal sealed class ParticleCurveFields(Action changed, List<Action> refreshes)
{
    public Control Curve(string label, MinMaxCurve curve)
    {
        var panel = new StackPanel();
        var body = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        void Build()
        {
            body.Children.Clear();
            switch (curve.Mode)
            {
                case CurveMode.Constant:
                    body.Children.Add(Row(PropertyEditors.Number("Value", () => curve.Max, v => Set(() => curve.Max = (float)v), 0.05)));
                    break;
                case CurveMode.RandomBetweenConstants:
                    body.Children.Add(Row(PropertyEditors.Vector("Between", 2, () => [curve.Min, curve.Max], v => Set(() => (curve.Min, curve.Max) = ((float)v[0], (float)v[1])), 0.05)));
                    break;
                default:
                    body.Children.Add(Row(PropertyEditors.Number("Multiplier", () => curve.Multiplier, v => Set(() => curve.Multiplier = (float)v), 0.05)));
                    if (curve.Mode == CurveMode.RandomBetweenCurves)
                    {
                        body.Children.Add(Graph(curve.CurveMin ??= ParticleCurve.Constant(0f)));
                    }

                    body.Children.Add(Graph(curve.CurveMax ??= ParticleCurve.Constant(1f)));
                    body.Children.Add(Hint("Drag a key, double-click to add one, right-click to remove it."));
                    break;
            }
        }

        panel.Children.Add(Row(PropertyEditors.Choice(label, Enum.GetNames<CurveMode>(), () => curve.Mode.ToString(), v =>
        {
            curve.Mode = Enum.Parse<CurveMode>(v);
            changed();
            Build();
        })));
        Build();
        panel.Children.Add(body);
        return panel;
    }

    public Control Gradient(string label, MinMaxGradient gradient)
    {
        var panel = new StackPanel();
        var body = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        void Build()
        {
            body.Children.Clear();
            switch (gradient.Mode)
            {
                case GradientValueMode.Color:
                    body.Children.Add(Row(PropertyEditors.Color("Color", () => gradient.ColorMax, v => Set(() => gradient.ColorMax = v))));
                    break;
                case GradientValueMode.RandomBetweenColors:
                    body.Children.Add(Row(PropertyEditors.Color("Color A", () => gradient.ColorMin, v => Set(() => gradient.ColorMin = v))));
                    body.Children.Add(Row(PropertyEditors.Color("Color B", () => gradient.ColorMax, v => Set(() => gradient.ColorMax = v))));
                    break;
                default:
                    if (gradient.Mode == GradientValueMode.RandomBetweenGradients)
                    {
                        body.Children.Add(Bar(gradient.GradientMin ??= ParticleGradient.Between(Color.White, Color.White)));
                    }

                    body.Children.Add(Bar(gradient.GradientMax ??= ParticleGradient.Between(Color.White, Color.White)));
                    body.Children.Add(Hint("Color keys below, alpha above: drag, double-click the bar to add, right-click to remove."));
                    break;
            }
        }

        panel.Children.Add(Row(PropertyEditors.Choice(label, Enum.GetNames<GradientValueMode>(), () => gradient.Mode.ToString(), v =>
        {
            gradient.Mode = Enum.Parse<GradientValueMode>(v);
            changed();
            Build();
        })));
        Build();
        panel.Children.Add(body);
        return panel;
    }

    private PropertyRow Row(PropertyRow row)
    {
        refreshes.Add(row.Refresh);
        row.Refresh();
        return row;
    }

    private void Set(Action change)
    {
        change();
        changed();
    }

    private CurveView Graph(ParticleCurve curve) => new(curve, changed);

    /// <summary>The bar and, under it, the selected key's color or alpha.</summary>
    private StackPanel Bar(ParticleGradient gradient)
    {
        var panel = new StackPanel();
        var view = new GradientView(gradient, changed);
        var key = new ContentControl();
        void ShowKey()
        {
            var (alpha, index) = view.Selected;
            if (alpha && index < gradient.AlphaKeys.Count)
            {
                key.Content = Row(PropertyEditors.Number("Alpha", () => index < gradient.AlphaKeys.Count ? gradient.AlphaKeys[index].Alpha : 0, v => Set(() => gradient.AlphaKeys[index] = gradient.AlphaKeys[index] with { Alpha = (float)Math.Clamp(v, 0, 1) }), 0.01));
            }
            else if (!alpha && index < gradient.ColorKeys.Count)
            {
                key.Content = Row(PropertyEditors.Color("Key color", () => index < gradient.ColorKeys.Count ? gradient.ColorKeys[index].Color : Color.White, v => Set(() => gradient.ColorKeys[index] = gradient.ColorKeys[index] with { Color = v })));
            }
        }

        view.SelectionChanged += ShowKey;
        refreshes.Add(view.InvalidateVisual);
        ShowKey();
        panel.Children.AddRange([view, key]);
        return panel;
    }

    private static TextBlock Hint(string text) =>
        new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
}

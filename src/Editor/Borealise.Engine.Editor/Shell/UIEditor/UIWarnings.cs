// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>How many things of the layout a player would trip over, and a list of them on a click: each shows its element, and what can be put right has a button.</summary>
internal sealed class UIWarnings : Button
{
    private readonly StackPanel _list = new() { Spacing = 4, Width = 410 };
    private readonly Action<UIWarning> _chosen, _cure, _silence;
    private IReadOnlyList<UIWarning> _shown = [];

    public UIWarnings(Action<UIWarning> chosen, Action<UIWarning> cure, Action<UIWarning> silence)
    {
        (_chosen, _cure, _silence) = (chosen, cure, silence);
        (FontSize, Padding, VerticalAlignment, Focusable, IsVisible, Foreground) = (12, new Thickness(8, 2), VerticalAlignment.Center, false, false, ShellTheme.Warning);
        ToolTip.SetTip(this, "What does not fit, is hard to press or to read on one of the screens");
        Flyout = new Flyout { Content = new ScrollViewer { Content = _list, MaxHeight = 420, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }, Placement = PlacementMode.BottomEdgeAlignedRight };
    }

    protected override Type StyleKeyOverride => typeof(Button);

    public void Show(IReadOnlyList<UIWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);
        IsVisible = warnings.Count > 0;
        if (Same(warnings))
        {
            return;
        }

        _shown = warnings;
        Content = warnings.Count == 1 ? "1 warning" : $"{warnings.Count} warnings";
        _list.Children.Clear();
        _list.Children.AddRange(warnings.Select(Row));
        if (warnings.Count == 0)
        {
            Flyout?.Hide();
        }
    }

    private bool Same(IReadOnlyList<UIWarning> warnings) =>
        warnings.Count == _shown.Count && warnings.Zip(_shown).All(p => p.First.Element == p.Second.Element && p.First.Text == p.Second.Text && p.First.Cure == p.Second.Cure && p.First.Screens.SequenceEqual(p.Second.Screens));

    private Grid Row(UIWarning warning)
    {
        var text = new Button
        {
            Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = $"{UIChecks.Name(warning.Element)} {warning.Text}", FontSize = 12, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = string.Join(", ", warning.Screens), FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = TextWrapping.Wrap },
                },
            },
            Background = Brushes.Transparent, Padding = new Thickness(6, 3), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        ToolTip.SetTip(text, "Show it");
        text.Click += (_, _) => _chosen(warning);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Children = { text } };
        if (warning.Cure is { } cure)
        {
            Small("Fix", cure, 1, _cure);
        }

        Small("Ignore", "It is meant to be so: no warnings about this element any more. Its Without Warnings turns them on again", 2, _silence);
        return row;

        void Small(string name, string tip, int column, Action<UIWarning> act)
        {
            var button = new Button { Content = name, FontSize = 11, Padding = new Thickness(6, 2), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(button, tip);
            button.Click += (_, _) => act(warning);
            Grid.SetColumn(button, column);
            row.Children.Add(button);
        }
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.UI;
using EnginePoint = Borealise.Engine.Mathematics.Vector2;
using TextBlock = Avalonia.Controls.TextBlock;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>
/// Where the selected element belongs: nine places of its parent and three ways to fill it. A click sends it there, with Shift it
/// stays where it is and is only tied to that place. An element in a row, a column or a grid gets a way out of it instead.
/// </summary>
internal sealed class AnchorPicker : StackPanel
{
    private static readonly float[] Steps = [0f, 0.5f, 1f];
    private static readonly string[] Across = ["left", "middle", "right"], Down = ["Top", "Centre", "Bottom"];

    public AnchorPicker(UIElement element, Action edited)
    {
        Spacing = 4;
        Margin = new Avalonia.Thickness(0, 4, 0, 6);
        if (!UIPlacement.IsFree(element))
        {
            var parent = element.Parent!;
            Children.Add(Note($"Its parent lines it up ({parent.Layout.ToString().ToLowerInvariant()}): drag it to change the order."));
            var free = new Button { Content = "Place freely", FontSize = 12, Padding = new Avalonia.Thickness(8, 2) };
            ToolTip.SetTip(free, "Everything in this parent stays where it is and can then be put anywhere.");
            free.Click += (_, _) =>
            {
                UIPlacement.FreeChildren(parent);
                edited();
            };
            Children.Add(free);
            return;
        }

        var places = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        for (var i = 0; i < 9; i++)
        {
            var (x, y) = (i % 3, i / 3);
            var anchor = new EnginePoint(Steps[x], Steps[y]);
            var here = element.Anchor == anchor && element.Width.Kind != UIUnitKind.Percent && element.Height.Kind != UIUnitKind.Percent;
            var button = Cell($"{Down[y]} {Across[x]}", here, new Border
            {
                Width = 7, Height = 7, CornerRadius = new Avalonia.CornerRadius(2), Background = here ? Brushes.White : ShellTheme.Muted,
                HorizontalAlignment = (HorizontalAlignment)(x + 1), VerticalAlignment = (VerticalAlignment)(y + 1), // Left, Center, Right and Top, Center, Bottom follow Stretch
            }, keep => UIPlacement.SetAnchor(element, anchor, keep), edited);
            Grid.SetColumn(button, x);
            Grid.SetRow(button, y);
            places.Children.Add(button);
        }

        var fills = new StackPanel { Spacing = 0 };
        foreach (var (tip, wide, tall) in new[] { ("Full width", true, false), ("Full height", false, true), ("Fill all of it", true, true) })
        {
            var here = wide == (element.Width.Kind == UIUnitKind.Percent) && tall == (element.Height.Kind == UIUnitKind.Percent);
            fills.Children.Add(Cell(tip, here, new Border
            {
                Width = wide ? 18 : 7, Height = tall ? 18 : 7, CornerRadius = new Avalonia.CornerRadius(2), Background = here ? Brushes.White : ShellTheme.Muted,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            }, keep => UIPlacement.Stretch(element, wide, tall, keep), edited));
        }

        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { places, fills } });
        Children.Add(Note("Click: go there. Shift+click: stay, but follow that place on other screens."));
    }

    private static Button Cell(string tip, bool here, Control mark, Action<bool> set, Action edited)
    {
        var button = new Button
        {
            Width = 26, Height = 26, Padding = new Avalonia.Thickness(3), Margin = new Avalonia.Thickness(1), Content = mark, Focusable = false,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        if (here)
        {
            button.Background = ShellTheme.Accent;
        }

        ToolTip.SetTip(button, tip);
        var keep = false;
        button.AddHandler(PointerPressedEvent, (_, e) => keep = e.KeyModifiers.HasFlag(KeyModifiers.Shift), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        button.Click += (_, _) =>
        {
            set(keep);
            edited();
        };
        return button;
    }

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = TextWrapping.Wrap };
}

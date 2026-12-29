// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>Holds a row that may be longer than its place and then shows its end: of a path, the folder one is in. Words after it are there only while both fit.</summary>
internal sealed class EndPanel : Panel
{
    private readonly Control _row, _after;
    private readonly Border _cut = new() { Background = ShellTheme.Chrome, Child = new TextBlock { Text = "\u2026", Foreground = ShellTheme.Muted, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Margin = new Thickness(2, 0) } };

    public EndPanel(Control row, Control after)
    {
        (_row, _after, ClipToBounds) = (row, after, true);
        Children.AddRange([row, after, _cut]);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var any = availableSize.WithWidth(double.PositiveInfinity);
        foreach (var child in Children)
        {
            child.Measure(any);
        }

        return new Size(Math.Min(_row.DesiredSize.Width + _after.DesiredSize.Width, availableSize.Width), _row.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (row, after) = (_row.DesiredSize.Width, _after.DesiredSize.Width);
        var cut = row > finalSize.Width + 0.5;
        _row.Arrange(new Rect(cut ? finalSize.Width - row : 0, 0, row, finalSize.Height));
        _cut.Arrange(new Rect(0, 0, _cut.DesiredSize.Width, finalSize.Height));
        _cut.Opacity = cut ? 1 : 0;
        _after.Arrange(new Rect(row, 0, after, finalSize.Height));
        _after.Opacity = row + after <= finalSize.Width + 0.5 ? 1 : 0;
        return finalSize;
    }
}

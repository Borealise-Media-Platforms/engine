// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// One row of the Properties grid: the name on the left, a thin accent bar, the editor on the right. Dragging the name
/// sideways scrubs a number (<see cref="Scrub"/>), as in a 3D package's property grid. <see cref="Refresh"/> shows the
/// value the object has now, except in an editor being typed in.
/// </summary>
internal sealed class PropertyRow : Grid
{
    private readonly TextBlock _name;
    private readonly Border _nameCell;
    private Point? _scrubFrom;

    /// <summary>A number is being dragged by its name: the whole drag is one undo step.</summary>
    public static bool Scrubbing { get; set; }

    public PropertyRow(string label, Control editor, Action refresh, Action<double>? scrub = null)
    {
        (Label, Refresh, Scrub) = (label, refresh, scrub);
        ColumnDefinitions = new ColumnDefinitions("2*,3,3*");
        MinHeight = 24;
        var name = _name = new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = ShellTheme.Text,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 6, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var nameCell = _nameCell = new Border { Background = Brushes.Transparent, Child = name, Cursor = scrub is null ? Cursor.Default : new Cursor(StandardCursorType.SizeWestEast) };
        ToolTip.SetTip(nameCell, scrub is null ? label : $"{label} (drag sideways to change)");
        if (scrub is not null)
        {
            nameCell.PointerPressed += (_, e) =>
            {
                (_scrubFrom, Scrubbing) = (e.GetPosition(this), true);
                e.Pointer.Capture(nameCell);
                e.Handled = true;
            };
            nameCell.PointerMoved += (_, e) =>
            {
                if (_scrubFrom is { } from)
                {
                    var at = e.GetPosition(this);
                    Scrub?.Invoke(at.X - from.X);
                    _scrubFrom = at;
                }
            };
            nameCell.PointerReleased += (_, e) =>
            {
                (_scrubFrom, Scrubbing) = (null, false);
                e.Pointer.Capture(null);
            };
            nameCell.PointerCaptureLost += (_, _) => (_scrubFrom, Scrubbing) = (null, false);
        }

        var bar = new Border { Background = ShellTheme.AccentSoft, Margin = new Thickness(0, 3) };
        editor.Margin = new Thickness(4, 1, 6, 1);
        editor.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(bar, 1);
        SetColumn(editor, 2);
        Children.AddRange([nameCell, bar, editor]);
    }

    /// <summary>For an entry of a list: a narrow name.</summary>
    public PropertyRow Compact()
    {
        ColumnDefinitions = new ColumnDefinitions("22,3,*");
        _name.Margin = new Thickness(3, 0, 0, 0);
        return this;
    }

    /// <summary>Puts what does not fit beside the name below it, over the whole width.</summary>
    public PropertyRow Below(Control body)
    {
        RowDefinitions = new RowDefinitions("Auto,Auto");
        MinHeight = 0;
        SetRow(body, 1);
        SetColumnSpan(body, 3);
        Children.Add(body);
        return this;
    }

    /// <summary>Tells about the value when the mouse rests on the name; asked for only then.</summary>
    public PropertyRow About(Func<string> about)
    {
        var asked = false;
        _nameCell.PointerEntered += (_, _) =>
        {
            if (!asked && about() is { Length: > 0 } text)
            {
                ToolTip.SetTip(_nameCell, new TextBlock { Text = $"{text}\n\n{ToolTip.GetTip(_nameCell)}", TextWrapping = TextWrapping.Wrap, MaxWidth = 360 });
            }

            asked = true;
        };
        return this;
    }

    public string Label { get; }

    /// <summary>Shows the current value.</summary>
    public Action Refresh { get; }

    /// <summary>Changes a number by a drag of this many pixels; null: the row is not a number.</summary>
    public Action<double>? Scrub { get; }
}

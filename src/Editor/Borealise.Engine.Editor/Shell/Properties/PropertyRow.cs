// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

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

        editor.Margin = new Thickness(4, 1, 6, 1);
        editor.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(editor, 2);
        Children.AddRange([nameCell, editor]);
    }

    /// <summary>Takes the editor out of the row, to stand beside another one in a row of its own; this row's <see cref="Refresh"/> still serves it.</summary>
    public Control TakeEditor()
    {
        var editor = Children[^1];
        Children.Remove(editor);
        editor.Margin = new Thickness(0);
        return editor;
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

    /// <summary>Puts words and an empty space over the row (<see cref="HeaderAttribute"/>, <see cref="SpaceAttribute"/>). After <see cref="Below"/>.</summary>
    public PropertyRow Under(string? header, float space)
    {
        Margin = new Thickness(0, space + (header is null ? 0 : 6), 0, 0);
        if (header is null)
        {
            return this;
        }

        if (RowDefinitions.Count == 0)
        {
            RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
        }

        RowDefinitions.Insert(0, new RowDefinition(GridLength.Auto));
        foreach (var child in Children)
        {
            SetRow(child, GetRow(child) + 1);
        }

        var words = new TextBlock { Text = header, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = ShellTheme.Text, Margin = new Thickness(18, 0, 6, 3), TextWrapping = TextWrapping.Wrap };
        SetColumnSpan(words, 3);
        Children.Add(words);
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

    /// <summary>The value is not the prefab's: a line at the left and a bold name, whose menu puts it right.</summary>
    /// <param name="menu">What a right click on the name offers; asked for when it opens.</param>
    public void ShowChanged(bool changed, Action<Control>? menu = null)
    {
        _changedMenu = menu;
        if (changed == _changed)
        {
            return;
        }

        _changed = changed;
        _name.FontWeight = changed ? FontWeight.Bold : FontWeight.Normal;
        _name.Margin = new Thickness(_name.Margin.Left + (changed ? -3 : 3), 0, _name.Margin.Right, 0); // the line does not push it
        (_nameCell.BorderBrush, _nameCell.BorderThickness) = (ShellTheme.Accent, new Thickness(changed ? 3 : 0, 0, 0, 0));
        if (_asksMenu)
        {
            return;
        }

        _asksMenu = true;
        _nameCell.ContextRequested += (_, e) =>
        {
            if (_changed && _changedMenu is { } open)
            {
                open(_nameCell);
                e.Handled = true;
            }
        };
    }

    private bool _changed, _asksMenu;
    private Action<Control>? _changedMenu;

    public string Label { get; }

    /// <summary>Shows the current value.</summary>
    public Action Refresh { get; }

    /// <summary>Whether another setting lets it be shown (<see cref="ShowWhenAttribute"/>).</summary>
    public Func<bool>? Applies { get; set; }

    /// <summary>What <see cref="Applies"/> said when the rows were last shown.</summary>
    public bool Applied { get; set; } = true;

    /// <summary>Changes a number by a drag of this many pixels; null: the row is not a number.</summary>
    public Action<double>? Scrub { get; }
}

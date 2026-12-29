// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Panels;

namespace Borealise.Engine.Editor.Shell.Structure;

/// <summary>
/// One object in the Structure tree: indent, fold arrow, the Hierarchy's icon and the name, then the eye, lock and pin
/// columns. Inactive objects are dimmed; the selected one is lit in the accent.
/// </summary>
internal sealed class StructureRow : Grid
{
    public const double ColumnWidth = 24;

    /// <summary>Where the names of the roots begin, and how much further those of their children do.</summary>
    public const double Indent = 4, Step = 14;

    private bool _selected, _dropTarget;

    public StructureRow(GameObject gameObject, int depth, bool? open, StructureFlags flags, StructureActions actions, bool pinnedCopy = false)
    {
        ColumnDefinitions = new ColumnDefinitions($"*,{ColumnWidth},{ColumnWidth},{ColumnWidth}");
        Height = 22;
        (Id, Depth, Open, Pinned) = (gameObject.Id, depth, open, pinnedCopy);
        Show(flags.Selected);
        var (icon, color) = HierarchyIcons.Primary(gameObject, open == true);
        var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(Indent + (depth * Step), 0, 0, 0), Opacity = flags.Active ? 1 : 0.45 };
        var arrow = Glyph(open switch { true => Icons.ChevronDown, false => Icons.ChevronRight, null => "" }, ShellTheme.Muted, 16);
        arrow.PointerPressed += (_, e) =>
        {
            actions.Fold(gameObject);
            e.Handled = true;
        };
        name.Children.AddRange([
            arrow,
            Glyph(icon, new SolidColorBrush(Avalonia.Media.Color.FromArgb((byte)(color.W * 255), (byte)(color.X * 255), (byte)(color.Y * 255), (byte)(color.Z * 255))), 18),
            new TextBlock { Text = gameObject.Name, FontSize = 12, Foreground = gameObject.Prefab.IsNone ? ShellTheme.Text : PrefabCopy, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) },
        ]);
        Children.Add(name);
        Column(1, flags.Hidden ? Icons.EyeOff : Icons.Eye, flags.Hidden, "Hidden in the Scene view (this object and its children)", () => actions.Hide(gameObject));
        Column(2, flags.Locked ? Icons.Lock : Icons.LockOpen, flags.Locked, "Locked: cannot be picked in the Scene view", () => actions.Lock(gameObject));
        Column(3, flags.Pinned ? Icons.Pin : Icons.PinOff, flags.Pinned, "Pinned at the top of the Structure", () => actions.Pin(gameObject));
        ContextMenu = actions.Menu(gameObject);
        PointerPressed += (_, e) =>
        {
            PressedAt = e.Timestamp;
            actions.Select(gameObject, e); // a right click selects too, then opens the menu
            e.Handled = !e.GetCurrentPoint(this).Properties.IsRightButtonPressed;
        };
    }

    /// <summary>The name of a prefab's copy, as in Unity.</summary>
    private static readonly IBrush PrefabCopy = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x7F, 0xB8, 0xFF));

    public Guid Id { get; }

    public int Depth { get; }

    /// <summary>Its children are shown under it; null when it has none.</summary>
    public bool? Open { get; }

    /// <summary>The row at the top of a pinned object, which has another in its place in the tree.</summary>
    public bool Pinned { get; }

    /// <summary>When the row itself was pressed last, not its fold arrow or a switch (<see cref="PointerEventArgs.Timestamp"/>).</summary>
    public ulong PressedAt { get; private set; }

    /// <summary>Lights the row when it is the selection.</summary>
    public void Show(bool selected)
    {
        _selected = selected;
        var background = _dropTarget ? ShellTheme.Accent : selected ? ShellTheme.AccentSoft : Brushes.Transparent;
        if (!ReferenceEquals(Background, background))
        {
            Background = background;
        }
    }

    /// <summary>Lights the row as where a dragged object would go.</summary>
    public void ShowDropTarget(bool on)
    {
        _dropTarget = on;
        Show(_selected);
    }

    private void Column(int column, string icon, bool on, string tooltip, Action toggle)
    {
        // An off switch shows only while the row is hovered, as in the Hierarchy: the columns stay quiet.
        var glyph = Glyph(icon, on ? ShellTheme.Accent : ShellTheme.Muted, ColumnWidth);
        glyph.Opacity = on ? 1 : 0;
        glyph.Cursor = new Cursor(StandardCursorType.Hand);
        PointerEntered += (_, _) => glyph.Opacity = 1;
        PointerExited += (_, _) => glyph.Opacity = on ? 1 : 0;
        ToolTip.SetTip(glyph, tooltip);
        glyph.PointerPressed += (_, e) =>
        {
            toggle();
            e.Handled = true;
        };
        SetColumn(glyph, column);
        Children.Add(glyph);
    }

    private static TextBlock Glyph(string icon, IBrush color, double width) => new()
    {
        Text = icon,
        FontFamily = ShellTheme.IconFont,
        FontSize = 13,
        Width = width,
        Foreground = color,
        Background = Brushes.Transparent,
        TextAlignment = TextAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
}

/// <summary>How a row of the Structure tree shows.</summary>
internal readonly record struct StructureFlags(bool Selected, bool Active, bool Hidden, bool Locked, bool Pinned);

/// <summary>What the Structure tree's rows do when clicked.</summary>
internal sealed record StructureActions(Action<GameObject, PointerPressedEventArgs> Select, Action<GameObject> Fold, Action<GameObject> Hide, Action<GameObject> Lock, Action<GameObject> Pin, Func<GameObject, ContextMenu> Menu);

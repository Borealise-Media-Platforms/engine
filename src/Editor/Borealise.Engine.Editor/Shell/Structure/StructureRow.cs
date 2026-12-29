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
/// columns, which take room from the name only under the mouse or while they are on. A name that does not fit ends in "..." and is whole on
/// hover. Inactive objects are dimmed; the selected one is lit in the accent.
/// </summary>
internal sealed class StructureRow : Grid
{
    public const double ColumnWidth = 24;

    /// <summary>Where the names of the roots begin, how much further those of their children do, and those from the sixth level on.</summary>
    public const double Indent = 4, Step = 14, DeepStep = 8;
    private const int Deep = 5;

    private readonly TextBlock _arrow;
    private readonly bool[] _on;
    private bool _selected, _dropTarget;

    public StructureRow(StructureLook look, StructureActions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ColumnDefinitions = new ColumnDefinitions("*,0,0,0");
        Height = 22;
        var (gameObject, depth, open, flags) = (look.Object, look.Depth, look.Open, look.Flags);
        (Look, Id, Depth, Open, Pinned) = (look, gameObject.Id, depth, open, look.PinnedCopy);
        _on = [flags.Hidden, flags.Locked, flags.Pinned];
        var (icon, color) = (look.Icon, look.IconColor);
        var name = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(Inset(depth), 0, 0, 0), Opacity = flags.Active ? 1 : 0.45 };
        var arrow = _arrow = Glyph(open switch { true => Icons.ChevronDown, false => Icons.ChevronRight, null => "" }, ShellTheme.Muted, 16);
        arrow.PointerPressed += (_, e) =>
        {
            actions.Fold(gameObject);
            e.Handled = true;
        };
        var picture = Glyph(icon, new SolidColorBrush(Avalonia.Media.Color.FromArgb((byte)(color.W * 255), (byte)(color.X * 255), (byte)(color.Y * 255), (byte)(color.Z * 255))), 18);
        var words = new TextBlock { Text = look.Name, FontSize = 12, Foreground = look.PrefabCopy ? PrefabCopy : ShellTheme.Text, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(words, look.Name);
        ToolTip.AddToolTipOpeningHandler(words, (_, e) => e.Cancel = !words.TextLayout.TextLines.Any(l => l.HasCollapsed)); // all of it is there already
        SetColumn(picture, 1);
        SetColumn(words, 2);
        name.Children.AddRange([arrow, picture, words]);
        if (look.PrefabCopy)
        {
            var into = Glyph(Icons.ChevronRight, PrefabCopy, 18);
            into.Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(into, "Open the prefab by itself");
            into.PointerPressed += (_, e) =>
            {
                actions.OpenPrefab(gameObject);
                e.Handled = true;
            };
            SetColumn(into, 3);
            name.Children.Add(into);
        }

        Children.Add(name);
        Room(hovered: false);
        PointerEntered += (_, _) => Room(hovered: true);
        PointerExited += (_, _) => Room(hovered: false);
        Show(false);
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

    /// <summary>What it shows; the selection changes on the row itself.</summary>
    public StructureLook Look { get; }

    /// <summary>How far in the names at a depth begin.</summary>
    public static double Inset(int depth) => Indent + (Math.Min(depth, Deep) * Step) + (Math.Max(0, depth - Deep) * DeepStep);

    /// <summary>The deepest depth whose names begin at or before <paramref name="x"/>.</summary>
    public static int DepthOf(double x) => (int)Math.Floor(x < Inset(Deep) ? (x - Indent) / Step : Deep + ((x - Inset(Deep)) / DeepStep));

    /// <summary>The switches' columns: all under the mouse, else from the first that is on, so that each stays under its sign.</summary>
    private void Room(bool hovered)
    {
        var shows = hovered;
        for (var i = 0; i < _on.Length; i++)
        {
            shows |= _on[i];
            ColumnDefinitions[i + 1].Width = new GridLength(shows ? ColumnWidth : 0);
        }
    }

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
            _arrow.Foreground = selected ? ShellTheme.MutedOnChosen : ShellTheme.Muted;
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

/// <summary>
/// All that a row of the Structure tree shows but the selection: rows with equal looks are the same row (<see cref="Services.RowChanges"/>). The object
/// itself is in it, since undo and Play bring others with the same ids.
/// </summary>
internal sealed record StructureLook(GameObject Object, string Name, int Depth, bool? Open, StructureFlags Flags, bool PinnedCopy, bool PrefabCopy, string Icon, System.Numerics.Vector4 IconColor)
{
    public static StructureLook Of(GameObject gameObject, int depth, bool? open, StructureFlags flags, bool pinnedCopy = false)
    {
        ArgumentNullException.ThrowIfNull(gameObject);
        var (icon, color) = HierarchyIcons.Primary(gameObject, open == true);
        return new StructureLook(gameObject, gameObject.Name, depth, open, flags, pinnedCopy, !gameObject.Prefab.IsNone, icon, color);
    }
}

/// <summary>How a row of the Structure tree shows.</summary>
internal readonly record struct StructureFlags(bool Active, bool Hidden, bool Locked, bool Pinned);

/// <summary>What the Structure tree's rows do when clicked.</summary>
internal sealed record StructureActions(Action<GameObject, PointerPressedEventArgs> Select, Action<GameObject> Fold, Action<GameObject> Hide, Action<GameObject> Lock, Action<GameObject> Pin, Func<GameObject, ContextMenu> Menu, Action<GameObject> OpenPrefab);

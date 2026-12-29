// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// A bar of tools on one row, however narrow: fields get narrower first, then what matters least goes to the menu under the » at the end
/// (<see cref="ToolFit"/>). The controls stay as they are and are only shown or not, so a drag of the panel's edge builds nothing anew.
/// </summary>
internal sealed class ToolBar : Panel
{
    private readonly List<Tool> _tools = [];
    private readonly TextBlock _dot = new() { Text = "\u2022", FontSize = 16, Foreground = ShellTheme.Accent, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, 1, 0), IsHitTestVisible = false };
    private readonly Button _more;

    private sealed record Tool(Control Control, Panel Place, int Rank, double Before, double? Full, double? Least, string? Word, Func<IReadOnlyList<MenuEntry>>? Menu);

    public ToolBar(double spacing = 2)
    {
        Spacing = spacing;
        ClipToBounds = true;
        _more = MoreButton("More", () => ShellMenu.Open(_more!, Rest(), action => action()));
        var sign = (Control)_more.Content!;
        _more.Content = null;
        _more.Content = new Panel { Children = { sign, _dot } };
        Children.Add(_more);
    }

    public double Spacing { get; }

    /// <summary>The » that opens what does not fit.</summary>
    public static Button MoreButton(string tip, Action open)
    {
        var button = ShellTheme.IconButton(new Button(), "", tip, 24);
        button.Content = new TextBlock { Text = "\u00BB", FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Click += (_, _) => open();
        return button;
    }

    /// <summary>Adds a tool at the end.</summary>
    /// <param name="rank">The lowest is hidden first (<see cref="ToolFit.Always"/>: never).</param>
    /// <param name="full">The width of a field or a list, which can shrink to <paramref name="least"/>. A text without it is as wide as its words.</param>
    /// <param name="word">Its name in the menu; else the beginning of its tooltip.</param>
    /// <param name="menu">What the menu offers in its place, when it is not a button, a switch or a list.</param>
    /// <param name="line">A new group: a line before it.</param>
    public ToolBar Add(Control control, int rank = 0, double? full = null, double? least = null, string? word = null, Func<IReadOnlyList<MenuEntry>>? menu = null, bool line = false)
    {
        ArgumentNullException.ThrowIfNull(control);
        var place = new DockPanel();
        var before = 0d;
        var separator = ShellTheme.Separator();
        separator.IsVisible = control.IsVisible;
        if (line)
        {
            before = separator.Width + separator.Margin.Left + separator.Margin.Right;
            DockPanel.SetDock(separator, Dock.Left);
            place.Children.Add(separator);
        }

        place.Children.Add(control);
        var tool = new Tool(control, place, rank, before, full, least, word, menu);
        _tools.Add(tool);
        Children.Insert(Children.Count - 1, place);
        control.PropertyChanged += (_, e) =>
        {
            if (e.Property == ContentControl.ContentProperty)
            {
                InvalidateMeasure(); // a longer text than the width it was given
            }
            else if (e.Property == IsVisibleProperty)
            {
                separator.IsVisible = control.IsVisible;
                InvalidateMeasure(); // also of one in the menu, which else tells nobody
            }
            else if (e.Property == ToggleButton.IsCheckedProperty)
            {
                Mark();
            }
        };
        return this;
    }

    /// <summary>What every tool with a file begins with: its name, Save, Undo and Redo.</summary>
    public ToolBar AddFile(TextBlock name, Action save, Action undo, Action redo)
    {
        ArgumentNullException.ThrowIfNull(name);
        name.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
        return Add(name, ToolFit.Always, least: 40)
            .Add(ShellTheme.IconButton(Icons.Save, "Save (Ctrl+S)", save, 28), ToolFit.Always)
            .Add(ShellTheme.IconButton(Icons.Undo2, "Undo (Ctrl+Z)", undo, 28), ToolFit.Always)
            .Add(ShellTheme.IconButton(Icons.Redo2, "Redo (Ctrl+Y)", redo, 28), ToolFit.Always);
    }

    /// <summary>The open file's name on a bar, with the middle of a long one left out; the whole on hover.</summary>
    public static void ShowFile(TextBlock name, string path, bool dirty)
    {
        ArgumentNullException.ThrowIfNull(name);
        name.Text = Words.ShortFile(Path.GetFileName(path), 32) + (dirty ? " *" : "");
        ToolTip.SetTip(name, path);
    }

    public void Clear()
    {
        _tools.ForEach(t => t.Place.Children.Clear());
        _tools.Clear();
        Children.RemoveRange(0, Children.Count - 1);
    }

    /// <summary>What a tooltip begins with, as a name: "Undo (Ctrl+Z)" is Undo, "Grid: lines" is Grid.</summary>
    public static string Word(string? tip)
    {
        var word = (tip ?? "").Split('\n', 2)[0];
        foreach (var end in new[] { " (", ": ", "; ", ", " })
        {
            word = word.IndexOf(end, StringComparison.Ordinal) is > 0 and var at ? word[..at] : word;
        }

        return word;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var any = new Size(double.PositiveInfinity, availableSize.Height);
        _more.Measure(any);
        var widths = new List<ToolWidth>();
        foreach (var tool in _tools)
        {
            if (!tool.Control.IsVisible)
            {
                widths.Add(new ToolWidth(0, 0, tool.Rank));
                continue;
            }

            // One in the menu is asked itself: showing its place for that would ask for another layout, without end.
            var asked = tool.Place.IsVisible ? (Layoutable)tool.Place : tool.Control;
            asked.Measure(any);
            var before = tool.Before + Spacing;
            var wide = tool.Full ?? asked.DesiredSize.Width - (tool.Place.IsVisible ? tool.Before : 0);
            widths.Add(new ToolWidth(wide + before, Math.Min(wide, tool.Least ?? wide) + before, wide > 0 ? tool.Rank : ToolFit.Always));
        }

        var fit = ToolFit.Of(widths, availableSize.Width, _more.DesiredSize.Width + Spacing);
        var (across, high, hides) = (0d, 0d, false);
        for (var i = 0; i < _tools.Count; i++)
        {
            var (tool, width) = (_tools[i], fit[i]);
            tool.Place.IsVisible = width is not null;
            hides |= width is null;
            _wide[tool] = width ?? 0;
            if (width is > 0)
            {
                tool.Place.Measure(any.WithWidth(Math.Max(0, width.Value - Spacing)));
                across += width.Value;
                high = Math.Max(high, tool.Place.DesiredSize.Height);
            }
        }

        _hides = hides;
        Mark();
        across += hides ? _more.DesiredSize.Width : 0;
        return new Size(Math.Min(across, availableSize.Width), Math.Max(high, hides ? _more.DesiredSize.Height : 0));
    }

    private readonly Dictionary<Tool, double> _wide = [];
    private bool _hides;

    protected override Size ArrangeOverride(Size finalSize)
    {
        var x = 0d;
        foreach (var tool in _tools)
        {
            var width = _wide.GetValueOrDefault(tool);
            if (width > 0)
            {
                tool.Place.Arrange(new Rect(x + Spacing, 0, Math.Max(0, width - Spacing), finalSize.Height));
            }

            x += width;
        }

        _more.Arrange(_hides ? new Rect(Math.Min(x + Spacing, finalSize.Width - _more.DesiredSize.Width), 0, _more.DesiredSize.Width, finalSize.Height) : new Rect(finalSize.Width + 1000, 0, 0, 0)); // out of sight: hiding it here would ask for another layout
        return finalSize;
    }

    private IEnumerable<Tool> Hidden => _tools.Where(t => t.Control.IsVisible && !t.Place.IsVisible);

    /// <summary>A dot on the » says that a switch in the menu is on.</summary>
    private void Mark()
    {
        _dot.Opacity = Hidden.Any(t => t.Control is ToggleButton { IsChecked: true }) ? 1 : 0;
    }

    private List<MenuEntry> Rest()
    {
        List<MenuEntry> entries = [];
        foreach (var tool in Hidden)
        {
            if (tool.Before > 0 && entries.Count > 0)
            {
                entries.Add(MenuEntry.Separator);
            }

            entries.AddRange(EntriesOf(tool));
        }

        return entries;
    }

    private IEnumerable<MenuEntry> EntriesOf(Tool tool)
    {
        var name = tool.Word ?? ((tool.Control as ContentControl)?.Content as string is { Length: > 0 } text ? text : Word(ToolTip.GetTip(tool.Control) as string));
        var enabled = tool.Control.IsEnabled;
        if (tool.Menu is { } menu)
        {
            return [MenuEntry.Submenu(name, menu(), enabled)];
        }

        return tool.Control switch
        {
            Button { Flyout: { } flyout } => [new MenuEntry(name + "...", Action: () => Avalonia.Threading.Dispatcher.UIThread.Post(() => flyout.ShowAt(_more)), Enabled: enabled)], // after this menu has closed
            ToggleButton toggle => [new MenuEntry(name, Action: () => Press(toggle), Enabled: enabled, Checked: toggle.IsChecked == true)],
            Button button => [new MenuEntry(name, Action: () => Press(button), Enabled: enabled)],
            ComboBox list => [MenuEntry.Submenu(name, [.. list.Items.Select((item, i) => new MenuEntry(item?.ToString() ?? "", Action: () => list.SelectedIndex = i, Checked: i == list.SelectedIndex))], enabled)],
            TextBlock { Text: { Length: > 0 } words } => [new MenuEntry(words, Enabled: false)],
            _ => [],
        };
    }

    /// <summary>As a click on it does: a switch changes first.</summary>
    private static void Press(Button button)
    {
        if (button is ToggleButton toggle)
        {
            toggle.IsChecked = toggle.IsChecked != true;
        }

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Dialogs;

/// <summary>Something Ctrl+K finds: a menu's command, a component to add, an object, a file, a panel or a page of help.</summary>
/// <param name="Place">Where it is found by hand, so that people learn the way.</param>
/// <param name="Kind">The sign that asks only for its kind: &gt; commands, @ objects, # files, ? help.</param>
internal sealed record PaletteEntry(char Kind, string Icon, string Name, string Place, Action Run, string? Shortcut = null, bool Enabled = true)
{
    public string Key => $"{Kind}{Place}/{Name}";
}

/// <summary>
/// Ctrl+K: type what you want to do. A window of its own, since the engine's view would cover any other control. Enter does the marked
/// one, the arrows move the mark, Escape or a click elsewhere closes it. Without words it offers what was used last.
/// </summary>
internal sealed class CommandPalette : Window
{
    private const int Most = 40;
    private static readonly List<string> Last = []; // the newest first, for as long as the editor runs
    private readonly TextBox _search = new() { PlaceholderText = "What do you want to do?   > commands   @ objects   # files   ? help", FontSize = 14, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ListBox _list = new() { MaxHeight = 380, Focusable = false };
    private readonly TextBlock _nothing = new() { FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(8, 6), TextWrapping = TextWrapping.Wrap };
    private readonly IReadOnlyList<PaletteEntry> _entries;
    private readonly EditorApp _editor;

    public CommandPalette(EditorApp editor)
    {
        _editor = editor;
        (Title, Width, SizeToContent, CanResize, ShowInTaskbar) = ("Search everything", 600, SizeToContent.Height, false, false);
        (WindowStartupLocation, WindowDecorations, Background) = (WindowStartupLocation.CenterOwner, WindowDecorations.None, ShellTheme.Chrome);
        _entries = Everything(editor);
        Content = new Border { BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(1), Padding = new Thickness(8), Child = new StackPanel { Spacing = 6, MinHeight = 320, Children = { _search, _nothing, _list } } };
        _search.TextChanged += (_, _) => Find();
        _search.AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _list.Tapped += (_, _) => Take();
        Deactivated += (_, _) => Close();
        Opened += (_, _) =>
        {
            Activate();
            _search.Focus();
        };
        Find();
    }

    /// <summary>What a text finds; without one, what was used last.</summary>
    public static IReadOnlyList<PaletteEntry> Find(IReadOnlyList<PaletteEntry> entries, string? typed, IReadOnlyList<string> last)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(last);
        var text = (typed ?? "").TrimStart();
        var kind = text is ['>' or '@' or '#' or '?', ..] ? text[0] : (char?)null;
        var words = (kind is null ? text : text[1..]).Trim();
        var among = kind is null ? entries : entries.Where(e => e.Kind == kind);
        if (words.Length > 0)
        {
            // What can be done comes first, reading about it last.
            return [.. CommandSearch.Find(among, words, e => e.Name, e => e.Place, int.MaxValue).OrderBy(e => e.Kind == '?' ? 2 : e.Enabled ? 0 : 1).Take(Most)];
        }

        return kind is null ? [.. last.Select(key => entries.FirstOrDefault(e => e.Key == key)).OfType<PaletteEntry>()] : [.. among.Take(Most)];
    }

    /// <summary>The menus' commands with the menus they are in.</summary>
    public static IEnumerable<PaletteEntry> Commands(IEnumerable<TopMenu> menus)
    {
        ArgumentNullException.ThrowIfNull(menus);
        static IEnumerable<PaletteEntry> Of(MenuEntry entry, string place, bool enabled) =>
            entry.IsSeparator ? []
            : entry.Children is { } children ? children.SelectMany(c => Of(c, $"{place} > {entry.Label}", enabled && entry.Enabled))
            : entry.Action is { } action ? [new PaletteEntry('>', entry.Checked ? Icons.Check : Icons.ChevronRight, entry.Label.TrimEnd('.'), place, action, entry.Shortcut, enabled && entry.Enabled)]
            : [];
        return menus.SelectMany(m => m.Items().SelectMany(e => Of(e, m.Title, true))).Where(e => e.Name != "Search Everything"); // that is here
    }

    private static List<PaletteEntry> Everything(EditorApp editor)
    {
        var context = editor.ShellContext;
        var entries = Commands(editor.ShellMenus).ToList();
        entries.AddRange((editor.ShellPanels?.Invoke() ?? []).Select(p => new PaletteEntry('>', p.Icon, p.Title, "Panel", p.Open)));
        var selected = editor.ShellSelected;
        var components = Properties.ComponentCatalog.List(editor.ShellComponentTypes.Select(t => t.Value), () => ScriptSources.Files(context.Session.Project).Select(File.ReadAllText));
        entries.AddRange(components.Select(c => new PaletteEntry('>', Icons.Plus, $"Add {c.Name}", selected is null ? "Component: select an object first" : $"Component, to {selected.Name}", () => editor.ShellAdd(c.Type), Enabled: selected is not null)));
        if (editor.ShellScene is { } scene)
        {
            entries.AddRange(scene.GameObjects.Where(o => !o.IsDestroyed).Select(o => new PaletteEntry('@', Icons.Box, o.Name, o.Transform.Parent is { } parent ? $"In {parent.GameObject.Name}" : "Object", () => editor.ShellSelect(o))));
        }

        entries.AddRange(context.Session.Assets.Assets.Select(a => new Assets.ProjectEntry(Path.GetFileName(a.Path), a.Path, false, false, a.Guid, a.Type)).Select(f => new PaletteEntry('#', f.Icon, f.Name, f.Path, () => editor.ShellOpenFile?.Invoke(f))));
        entries.AddRange(ScriptSources.Files(context.Session.Project).Select(f => new Assets.ProjectEntry(Path.GetFileName(f), f, false, true)).Select(f => new PaletteEntry('#', f.Icon, f.Name, "Script", () => editor.ShellOpenFile?.Invoke(f))));
        entries.AddRange(components.Select(c => new PaletteEntry('?', Icons.CircleHelp, c.Name, $"Help: {c.About}", () => editor.ShellHelp(c.Type))));
        return entries;
    }

    private void Find()
    {
        var found = Find(_entries, _search.Text, Last);
        _list.Items.Clear();
        foreach (var entry in found)
        {
            _list.Items.Add(Row(entry, _editor.ShellContext.PlayMode.IsPlaying));
        }

        _list.SelectedIndex = found.Count > 0 ? 0 : -1;
        _nothing.IsVisible = found.Count == 0;
        _nothing.Text = string.IsNullOrWhiteSpace(_search.Text) ? "Type a command, a component, an object, a file or a panel. The next time, what you used is here." : "Nothing fits. Try fewer letters.";
    }

    private static ListBoxItem Row(PaletteEntry entry, bool playing)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("24,Auto,*,Auto"), Opacity = entry.Enabled ? 1 : 0.5 };
        var place = entry.Enabled ? entry.Place : playing ? $"{entry.Place}: not while the game plays, or nothing to do it to" : $"{entry.Place}: not possible now";
        TextBlock[] parts =
        [
            new() { Text = entry.Icon, FontFamily = ShellTheme.IconFont, FontSize = 13, Foreground = ShellTheme.Muted },
            new() { Text = entry.Name, FontSize = 13, MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis },
            new() { Text = place, FontSize = 12, Foreground = ShellTheme.MutedOnChosen, Margin = new Thickness(12, 0), TextTrimming = TextTrimming.CharacterEllipsis },
            new() { Text = entry.Shortcut, FontSize = 12, Foreground = ShellTheme.MutedOnChosen },
        ];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i].VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(parts[i], i);
            row.Children.Add(parts[i]);
        }

        return new ListBoxItem { Content = row, Tag = entry, Padding = new Thickness(6, 3), MinHeight = 0 };
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Avalonia.Input.Key.Down or Avalonia.Input.Key.Up when _list.ItemCount > 0:
                _list.SelectedIndex = (_list.SelectedIndex + (e.Key == Avalonia.Input.Key.Down ? 1 : -1) + _list.ItemCount) % _list.ItemCount;
                _list.ScrollIntoView(_list.SelectedIndex);
                break;
            case Avalonia.Input.Key.Enter:
                Take();
                break;
            case Avalonia.Input.Key.Escape:
                Close();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Take()
    {
        if (_list.SelectedItem is not ListBoxItem { Tag: PaletteEntry { Enabled: true } entry })
        {
            return;
        }

        Last.Remove(entry.Key);
        Last.Insert(0, entry.Key);
        if (Last.Count > 10)
        {
            Last.RemoveAt(10);
        }

        Close();
        _editor.Shell(entry.Run);
    }
}

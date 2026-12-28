// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The editor's menus (<see cref="TopMenu"/>, the same lists as the native and ImGui menu bars) as an Avalonia menu.
/// Each top-level menu is filled when it opens, so enabled and checked states are current; a chosen item runs at the
/// start of the editor's next frame. The engine's view
/// handles its own keys; <see cref="RunShortcut"/> does while the keyboard is in a panel.
/// </summary>
internal static class ShellMenu
{
    /// <summary>In a tab with objects of its own these are about those. In a text field they are about its text, also when the field itself has no use for them: never the selected object.</summary>
    private static readonly HashSet<string> ForObjects = ["Ctrl+Z", "Ctrl+Y", "Ctrl+X", "Ctrl+C", "Ctrl+V", "Ctrl+D", "Ctrl+A", "Ctrl+G", "Ctrl+Shift+G"];

    public static Menu Build(IReadOnlyList<TopMenu> menus, Action<Action> run)
    {
        var bar = new Menu { Background = ShellTheme.ChromeDark, Foreground = ShellTheme.Text, FontSize = 13 };
        foreach (var menu in menus)
        {
            var top = new MenuItem { Header = menu.Title };
            top.Items.Add(new MenuItem { Header = "" }); // something to open: the real items come at SubmenuOpened
            top.SubmenuOpened += (_, e) =>
            {
                if (ReferenceEquals(e.Source, top))
                {
                    Fill(top, menu.Items(), run);
                }
            };
            bar.Items.Add(top);
        }

        return bar;
    }

    /// <summary>Fills a menu or a context menu with <paramref name="entries"/>; a chosen one goes through <paramref name="run"/>.</summary>
    public static void Fill(ItemsControl parent, IReadOnlyList<MenuEntry> entries, Action<Action> run)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(entries);
        var items = parent.Items;
        items.Clear();
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                items.Add(new Separator());
                continue;
            }

            var item = new MenuItem { Header = entry.Label.Replace("_", "__", StringComparison.Ordinal), IsEnabled = entry.Enabled };
            if (entry.Checked)
            {
                item.Icon = new TextBlock { Text = Icons.Check, FontFamily = ShellTheme.IconFont };
            }

            if (entry.Shortcut is { } shortcut && TryGesture(shortcut) is { } gesture)
            {
                item.InputGesture = gesture;
            }

            if (entry.Children is { } children)
            {
                Fill(item, children, run);
            }
            else if (entry.Action is { } action)
            {
                item.Click += (_, _) => run(action);
            }

            items.Add(item);
        }
    }

    /// <summary>Opens <paramref name="entries"/> as a menu below a control, or at the pointer.</summary>
    public static void Open(Control on, IReadOnlyList<MenuEntry> entries, Action<Action> run, bool atPointer = false)
    {
        var menu = new ContextMenu { Placement = atPointer ? PlacementMode.Pointer : PlacementMode.BottomEdgeAlignedLeft, PlacementTarget = on };
        Fill(menu, entries, run);
        menu.Open(on);
    }

    /// <summary>
    /// Runs the menu entry whose shortcut was pressed; false when there is none. For the whole window: the engine's view
    /// hears its own keys, but the panels around it would swallow Ctrl+S.
    /// </summary>
    public static bool RunShortcut(IReadOnlyList<TopMenu> menus, KeyEventArgs pressed, Action<Action> run)
    {
        ArgumentNullException.ThrowIfNull(menus);
        ArgumentNullException.ThrowIfNull(pressed);
        var typing = pressed.Source is TextBox or AvaloniaEdit.Editing.TextArea
            || (pressed.Source is ILogical inside && inside.GetSelfAndLogicalAncestors().OfType<Docking.ShellPanel>().Any(p => p.HasOwnObjects));
        var redo = pressed is { Key: Avalonia.Input.Key.Z, KeyModifiers: KeyModifiers.Control | KeyModifiers.Shift };
        foreach (var entry in menus.SelectMany(m => m.Items()).SelectMany(All))
        {
            if (entry is { Enabled: true, Action: { } action, Shortcut: { } shortcut } && shortcut.StartsWith("Ctrl+", StringComparison.Ordinal)
                && !(typing && ForObjects.Contains(shortcut)) && (TryGesture(shortcut)?.Matches(pressed) == true || (redo && shortcut == "Ctrl+Y")))
            {
                run(action);
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<MenuEntry> All(MenuEntry entry) => entry is { Enabled: true, Children: { } children } ? children.SelectMany(All) : [entry];

    private static KeyGesture? TryGesture(string shortcut)
    {
        try
        {
            return KeyGesture.Parse(shortcut == "Del" ? "Delete" : shortcut);
        }
        catch (ArgumentException)
        {
            return null; // shown in the label's place only when Avalonia knows the key
        }
    }
}

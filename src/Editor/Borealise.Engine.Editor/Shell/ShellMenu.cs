// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-24.

using Avalonia.Controls;
using Avalonia.Input;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The editor's menus (<see cref="TopMenu"/>, the same lists as the native and ImGui menu bars) as an Avalonia menu.
/// Each top-level menu is filled when it opens, so enabled and checked states are current; a chosen item runs at the
/// start of the editor's next frame. Shortcuts are shown only: the engine's view handles the keys.
/// </summary>
internal static class ShellMenu
{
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
        parent.Items.Clear();
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                parent.Items.Add(new Separator());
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

            parent.Items.Add(item);
        }
    }

    /// <summary>
    /// Runs the menu entry whose shortcut was pressed; false when there is none. For the whole window: the engine's view
    /// hears its own keys, but the panels around it would swallow Ctrl+S.
    /// </summary>
    public static bool RunShortcut(IReadOnlyList<TopMenu> menus, KeyEventArgs pressed, Action<Action> run)
    {
        ArgumentNullException.ThrowIfNull(menus);
        foreach (var entry in menus.SelectMany(m => m.Items()))
        {
            if (entry is { Enabled: true, Action: { } action, Shortcut: { } shortcut } && shortcut.StartsWith("Ctrl+", StringComparison.Ordinal) && TryGesture(shortcut)?.Matches(pressed) == true)
            {
                run(action);
                return true;
            }
        }

        return false;
    }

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

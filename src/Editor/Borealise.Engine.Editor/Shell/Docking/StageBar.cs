// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>Over the Scene view while a prefab is open by itself: where it was opened from, the way back, and Save.</summary>
internal sealed class StageBar : Border
{
    private readonly EditorApp _editor;
    private readonly TextBlock _way = new() { FontSize = 12, Foreground = ShellTheme.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _save;

    public StageBar(EditorApp editor)
    {
        _editor = editor;
        (Background, Padding, IsVisible) = (ShellTheme.AccentSoft, new Thickness(6, 3), false);
        var back = Named("Back", "Goes back to where the prefab was opened from", editor.ShellLeavePrefab);
        _save = Named("Save", "Saves the prefab and updates every copy of it (Ctrl+S)", editor.ShellSave);
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(_save, Dock.Right);
        var row = new DockPanel();
        row.Children.AddRange([back, _save, _way]);
        Child = row;
    }

    private static Button Named(string text, string tip, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(10, 2), Focusable = false };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    public void Show()
    {
        var context = _editor.ShellContext;
        IsVisible = context.Session.InPrefab && !context.PlayMode.IsPlaying;
        if (IsVisible)
        {
            var session = context.Session;
            _way.Text = string.Join("  ›  ", session.Below.Select(b => b.Name + (b.IsDirty ? "*" : "")).Append(Path.GetFileNameWithoutExtension(session.ScenePath) + (session.IsDirty ? "*" : "")));
            _save.IsEnabled = session.IsDirty;
        }
    }
}

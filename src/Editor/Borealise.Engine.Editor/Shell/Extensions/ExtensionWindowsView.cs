// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Extensions;

/// <summary>
/// The Extensions tab: the project's editor windows (opened from the Tools menu), one inner tab each with a close
/// button, drawn with <see cref="AvaloniaEditorGui"/>. A window opened from the menu brings the tab forward.
/// </summary>
internal sealed class ExtensionWindowsView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly TabControl _tabs = new() { Padding = new Thickness(0) };
    private readonly TextBlock _empty = new() { Text = "No editor windows are open. The project's windows are in the Tools menu.", Foreground = ShellTheme.Muted, Margin = new Thickness(8) };
    private readonly Dictionary<string, (TabItem Tab, AvaloniaEditorGui Gui, TextBlock Failed)> _open = [];
    private int _generation = -1;
    private bool _front;

    public ExtensionWindowsView(EditorApp editor)
    {
        _editor = editor;
        SetDock(_empty, Avalonia.Controls.Dock.Top);
        Children.AddRange([_empty, _tabs]);
    }

    public override string Title => "Extensions";

    public override string Icon => Icons.Puzzle;

    private ExtensionHost? Host => _editor.ShellContext is null ? null : _editor.ShellExtensions;

    public override bool WantsFront()
    {
        if (Host is not { } host)
        {
            return false;
        }

        if (host.ShellFront is { } key)
        {
            host.ShellFront = null;
            Sync(host);
            if (_open.TryGetValue(key, out var opened))
            {
                _tabs.SelectedItem = opened.Tab;
            }

            _front = true;
        }

        var front = _front;
        _front = false;
        return front;
    }

    public override void Show()
    {
        if (Host is not { } host)
        {
            return;
        }

        Sync(host);
        if (_tabs.SelectedItem is TabItem selected && _open.FirstOrDefault(o => o.Value.Tab == selected) is { Key: { } key } entry)
        {
            Run(host, key, entry.Value.Gui);
        }
    }

    private static void Run(ExtensionHost host, string key, AvaloniaEditorGui gui)
    {
        gui.Begin();
        host.RunWindow(key, gui);
        gui.End();
    }

    /// <summary>Adds tabs for windows opened, removes those closed; all of them after the extensions reloaded.</summary>
    private void Sync(ExtensionHost host)
    {
        if (host.Generation != _generation)
        {
            _generation = host.Generation;
            _open.Clear();
            _tabs.Items.Clear();
        }

        var windows = host.OpenWindows;
        foreach (var gone in _open.Keys.Where(k => windows.All(w => w.Key != k)).ToList())
        {
            _tabs.Items.Remove(_open[gone].Tab);
            _open.Remove(gone);
        }

        foreach (var (key, title, failed) in windows)
        {
            if (!_open.TryGetValue(key, out var entry))
            {
                var gui = new AvaloniaEditorGui();
                gui.Interacted += () => Run(host, key, gui);
                var failedText = new TextBlock { Text = "This window failed; see the Console. It comes back when the editor code reloads.", Foreground = ShellTheme.Error, Margin = new Thickness(8), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
                var body = new DockPanel();
                DockPanel.SetDock(failedText, Avalonia.Controls.Dock.Top);
                body.Children.AddRange([failedText, new ScrollViewer { Content = gui.View }]);
                var close = new Button { Content = Icons.X, FontFamily = ShellTheme.IconFont, FontSize = 10, Padding = new Thickness(3, 1), Margin = new Thickness(6, 0, 0, 0), Focusable = false };
                close.Click += (_, _) => host.CloseWindow(key);
                var header = new StackPanel { Orientation = Orientation.Horizontal };
                header.Children.AddRange([new TextBlock { Text = title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, close]);
                entry = (new TabItem { Header = header, Content = body }, gui, failedText);
                _open[key] = entry;
                _tabs.Items.Add(entry.Tab);
                _tabs.SelectedItem ??= entry.Tab;
            }

            entry.Failed.IsVisible = failed;
        }

        _empty.IsVisible = _open.Count == 0;
    }
}

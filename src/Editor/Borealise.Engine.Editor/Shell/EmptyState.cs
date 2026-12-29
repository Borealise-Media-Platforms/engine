// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell;

/// <summary>A place with nothing in it yet: a sign, one sentence and at most two buttons for what to do about it; for a tool also the project's files it can open.</summary>
internal sealed class EmptyState : StackPanel
{
    private const int Most = 6, LookEvery = 2000;
    private readonly TextBlock _words = new() { FontSize = 12, Foreground = ShellTheme.Muted, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420, IsHitTestVisible = false };
    private readonly WrapPanel _buttons = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _files = new() { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center };
    private Func<IReadOnlyList<(string Name, string Path, Action Open)>>? _find;
    private string _found = "";
    private long _lookedAt = -LookEvery;

    public EmptyState(string icon, string words)
    {
        (Spacing, Margin, HorizontalAlignment, VerticalAlignment) = (8, new Thickness(12, 28, 12, 12), HorizontalAlignment.Center, VerticalAlignment.Top);
        Words = words;
        Children.AddRange([new TextBlock { Text = icon, FontFamily = ShellTheme.IconFont, FontSize = 26, Foreground = ShellTheme.Muted, HorizontalAlignment = HorizontalAlignment.Center }, _words, _buttons, _files]);
    }

    public string Words
    {
        get => _words.Text ?? "";
        set => _words.Text = value;
    }

    /// <summary>The buttons, for those that cannot be used at all times.</summary>
    public IEnumerable<Button> Buttons => _buttons.Children.OfType<Button>();

    /// <summary>For a tool of files: makes a new one in the folder that Project shows, and lists those there are, the last changed first.</summary>
    /// <param name="type">The kind of asset (<see cref="Borealise.Engine.Serialization.AssetTypes"/>).</param>
    /// <param name="fits">Which of them, when the kind alone does not say it; gets the full path.</param>
    public static EmptyState OfFiles(EditorApp editor, string icon, string words, string type, string make, Action<Panels.ProjectActions, string> create, Func<string, bool>? fits = null)
    {
        var state = new EmptyState(icon, words).With(make, () => editor.Shell(() => create(new Panels.ProjectActions(editor.ShellContext), editor.ShellProjectFolder?.Invoke() ?? "")));
        state._find = () =>
        {
            var assets = editor.ShellContext.Session.Assets;
            return
            [
                .. assets.Assets.Where(a => a.Type == type).Select(a => (Asset: a, Full: assets.FullPath(a.Guid))).OrderByDescending(a => File.GetLastWriteTimeUtc(a.Full))
                    .Where(a => fits?.Invoke(a.Full) != false).Take(Most)
                    .Select(a => (Path.GetFileName(a.Asset.Path), a.Asset.Path, (Action)(() => editor.Shell(() => new Shell.Assets.ProjectEntry(a.Asset.Name, a.Asset.Path, false, false, a.Asset.Guid, a.Asset.Type).Open(editor.ShellContext))))),
            ];
        };
        return state;
    }

    public EmptyState With(string text, Action run)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(12, 4), Margin = new Thickness(3) };
        button.Click += (_, _) => run();
        _buttons.Children.Add(button);
        return this;
    }

    /// <summary>Shows it or not, and which files there are now.</summary>
    public void Show(bool empty)
    {
        IsVisible = empty;
        if (!empty || _find is null || Environment.TickCount64 - _lookedAt < LookEvery)
        {
            return;
        }

        _lookedAt = Environment.TickCount64;
        var files = _find();
        var found = string.Join('\n', files.Select(f => f.Path));
        if (found == _found)
        {
            return;
        }

        _found = found;
        _files.Children.Clear();
        foreach (var (name, path, open) in files)
        {
            var button = new Button { Content = name, FontSize = 12, Padding = new Thickness(8, 2), MinHeight = 0, Background = Brushes.Transparent, Foreground = ShellTheme.Accent, HorizontalAlignment = HorizontalAlignment.Center };
            ToolTip.SetTip(button, $"Open {path}");
            button.Click += (_, _) => open();
            _files.Children.Add(button);
        }
    }
}

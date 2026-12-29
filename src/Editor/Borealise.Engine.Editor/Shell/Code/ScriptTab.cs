// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Code;

/// <summary>A Script Editor tab: the file's name (a dot while unsaved) and a close button.</summary>
internal sealed class ScriptTab : TabItem
{
    private readonly TextBlock _name = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly CodeDocumentView _view;

    public ScriptTab(CodeDocumentView view, Action close)
    {
        _view = view;
        var x = new Button { Content = new TextBlock { Text = Icons.X, FontFamily = ShellTheme.IconFont, FontSize = 11 }, Padding = new Thickness(3, 1), Background = Avalonia.Media.Brushes.Transparent };
        x.Click += (_, _) => close();
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        header.Children.AddRange([_name, x]);
        (Header, Content, Padding, MinHeight) = (header, view, new Thickness(8, 2), 0);
        ToolTip.SetTip(this, view.Document.FullPath);
        ShowName();
    }

    public CodeDocumentView View => _view;

    protected override Type StyleKeyOverride => typeof(TabItem);

    public void ShowName() => _name.Text = Services.Words.ShortFile(_view.Document.Name, 28) + (_view.Document.IsDirty ? " ●" : "");
}

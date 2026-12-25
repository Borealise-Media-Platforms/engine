// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Docking;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI;
using KeyEventArgs = Avalonia.Input.KeyEventArgs;
using Thickness = Avalonia.Thickness;
using TextBlock = Avalonia.Controls.TextBlock;
using TextBox = Avalonia.Controls.TextBox;
using Button = Avalonia.Controls.Button;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>
/// The UI Editor tab, in place of the ImGui window: the element tree (add, duplicate, delete, reorder), the live
/// preview at a chosen resolution (rendered by the engine, <see cref="UIEditorPanel"/>; click to select) and the
/// selected element's inspector. Opening a layout brings the tab forward; Ctrl+S, Ctrl+Z and Ctrl+Y save, undo and
/// redo, and each finished edit is one undo step.
/// </summary>
internal sealed class UIEditorView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly ListBox _tree = new() { FontSize = 12 };
    private readonly CapturedImage _preview = new();
    private readonly UIInspector _inspector;
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _message = new() { Margin = new Thickness(8, 2), TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = ShellTheme.Muted };
    private readonly ComboBox _type = new() { Width = 130, FontSize = 12 };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("210,*,320"), IsVisible = false };
    private readonly List<Button> _childActions = [];
    private List<UIElement> _rows = [];
    private string? _treeShown;
    private UILayoutDocument? _document;
    private bool _front;
    private bool _selecting;

    public UIEditorView(EditorApp editor)
    {
        _editor = editor;
        var values = new UIValueRows(ParseAsset, AssetText, Fail);
        _inspector = new UIInspector(values, Edited, Fail);
        _type.ItemsSource = UILayoutSerializer.TypeNames.Where(t => t != nameof(UIElement)).Order(StringComparer.Ordinal).ToList();
        _type.SelectedItem = "Button";
        var resolution = new ComboBox { ItemsSource = UIEditorPanel.ResolutionNames, SelectedIndex = 0, Width = 170, FontSize = 12 };
        resolution.SelectionChanged += (_, _) =>
        {
            Panel.Resolution = resolution.SelectedIndex;
            Panel.CaptureSoon();
        };
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(4, 3) };
        toolbar.Children.AddRange([
            _file,
            ShellTheme.IconButton(Icons.Save, "Save (Ctrl+S)", Save, 28),
            ShellTheme.IconButton(Icons.Undo2, "Undo (Ctrl+Z)", () => Act(d => d.Undo()), 28),
            ShellTheme.IconButton(Icons.Redo2, "Redo (Ctrl+Y)", () => Act(d => d.Redo()), 28),
            _type,
            Text("Add", "Adds the widget inside the selected element.", () => Act(d => d.Add(_type.SelectedItem as string ?? "Button"))),
            Child("Duplicate", d => d.Duplicate()), Child("Delete", d => d.Delete()), Child("Up", d => d.Move(-1)), Child("Down", d => d.Move(1)),
            resolution,
        ]);
        _tree.SelectionChanged += (_, _) =>
        {
            if (!_selecting && _document is { } document && _tree.SelectedIndex >= 0 && _tree.SelectedIndex < _rows.Count)
            {
                document.Selected = _rows[_tree.SelectedIndex];
            }
        };
        _preview.Clicked += at =>
        {
            if (_document is { } document)
            {
                document.Selected = document.ElementAt(new Mathematics.Vector2((float)at.X, (float)at.Y)) ?? document.Root;
            }
        };
        var inspector = new ScrollViewer { Content = _inspector };
        Grid.SetColumn(_preview, 1);
        Grid.SetColumn(inspector, 2);
        _body.Children.AddRange([_tree, _preview, inspector]);
        SetDock(toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        _message.Text = "Double-click a .brlsui layout in the Project panel, or right-click a folder there: Create > UI Layout.";
        Children.AddRange([toolbar, _message, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        editor.ShellDrafts.Add(() => Panel.Drafts);
    }

    public override string Title => "UI Editor";

    public override string Icon => Icons.PanelTop;

    private UIEditorPanel Panel => _editor.ShellUIEditor;

    public override bool WantsFront()
    {
        if (_editor.ShellContext is null)
        {
            return false;
        }

        Panel.ShellShown = IsEffectivelyVisible;
        if (!ReferenceEquals(Panel.Document, _document))
        {
            _document = Panel.Document;
            _front = _document is not null;
        }

        var front = _front;
        _front = false;
        return front;
    }

    public override void Frame()
    {
        if (Panel.TakeCapture() is { } capture)
        {
            _preview.Selection = _document?.Selected is { } selected ? new Rect(selected.Bounds.X, selected.Bounds.Y, selected.Bounds.Width, selected.Bounds.Height) : null;
            _preview.Show(capture.Pixels, capture.Width, capture.Height);
        }
    }

    public override void Show()
    {
        if (Panel.Error is { } error)
        {
            (_message.Text, _message.Foreground, _message.IsVisible) = (error, ShellTheme.Error, true);
        }
        else
        {
            _message.IsVisible = _document is null;
        }

        _body.IsVisible = _document is not null;
        if (_document is not { } document)
        {
            return;
        }

        _file.Text = Path.GetFileName(document.FullPath) + (document.IsDirty ? " *" : "");
        var isChild = document.Selected is { } s && s != document.Root;
        _childActions.ForEach(b => b.IsEnabled = isChild);
        ShowTree(document);
        _inspector.Show(document);
    }

    private void ShowTree(UILayoutDocument document)
    {
        var rows = new List<(UIElement Element, int Depth)>();
        void Walk(UIElement element, int depth)
        {
            rows.Add((element, depth));
            foreach (var child in UILayoutDocument.EditableChildren(element))
            {
                Walk(child, depth + 1);
            }
        }

        Walk(document.Root, 0);
        var labels = rows.Select(r => new string(' ', r.Depth * 3) + (r.Element.Name.Length > 0 ? $"{r.Element.GetType().Name} '{r.Element.Name}'" : r.Element.GetType().Name)).ToList();
        var key = string.Join("\n", labels) + string.Join(",", rows.Select(r => r.Element.GetHashCode()));
        _selecting = true;
        if (key != _treeShown)
        {
            (_treeShown, _rows) = (key, [.. rows.Select(r => r.Element)]);
            _tree.ItemsSource = labels;
        }

        _tree.SelectedIndex = document.Selected is { } selected ? _rows.IndexOf(selected) : -1;
        _selecting = false;
    }

    private void Edited()
    {
        _document?.Commit();
        Panel.Error = null;
        Panel.CaptureSoon();
    }

    private void Act(Action<UILayoutDocument> change)
    {
        if (_document is { } document)
        {
            change(document);
            Edited();
        }
    }

    private void Save()
    {
        (TopLevel.GetTopLevel(this) as ShellWindow)?.CommitTyped();
        Panel.Save();
        Panel.CaptureSoon();
    }

    private void Fail(string message) => Panel.Error = message;

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return;
        }

        Action? action = e.Key switch
        {
            Avalonia.Input.Key.S => Save,
            _ when e.Source is TextBox => null, // the field undoes its own typing
            Avalonia.Input.Key.Z when !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => () => Act(d => d.Undo()),
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y => () => Act(d => d.Redo()),
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    private Button Child(string text, Func<UILayoutDocument, object?> action)
    {
        var button = Text(text, "Acts on the selected element (not the root).", () => Act(d => action(d)));
        _childActions.Add(button);
        return button;
    }

    private static Button Text(string text, string tip, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    private string AssetText(AssetRef asset) =>
        _editor.ShellContext.Session.Assets.TryGetPath(asset.Guid, out var path) ? path : AssetRef.Prefix + asset.Guid.ToString("D");

    private AssetRef? ParseAsset(string text)
    {
        if (text.StartsWith(AssetRef.Prefix, StringComparison.Ordinal) && Guid.TryParse(text.AsSpan(AssetRef.Prefix.Length), out var guid))
        {
            return new AssetRef(guid);
        }

        return _editor.ShellContext.Session.Assets.TryGetGuid(text, out guid) ? new AssetRef(guid) : null;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Borealise.Engine.Assets;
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
/// The UI Editor tab, in place of the ImGui window: the element tree (add, copy, paste, duplicate, delete, reorder), the live
/// preview at a chosen resolution (rendered by the engine, <see cref="UIEditorPanel"/>; click to select) and the
/// inspector of what is selected. What was copied can be pasted into another layout. Opening a layout brings the tab forward; Ctrl+S, Ctrl+Z and Ctrl+Y save, undo and
/// redo, and each finished edit is one undo step.
/// </summary>
internal sealed class UIEditorView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly ListBox _tree = new() { FontSize = 12 };
    private readonly UIPreview _preview = new();
    private readonly UIInspector _inspector;
    private readonly UIWiringView _wiring;
    private readonly TextBlock _file = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _message = new() { Margin = new Thickness(8, 2), TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = ShellTheme.Muted };
    private readonly EmptyState _empty;
    private readonly ComboBox _type = new() { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("174,*,300"), IsVisible = false };
    private readonly List<Button> _childActions = [];
    private readonly ToolBar _toolbar;
    private readonly ComboBox _resolution;
    private readonly UIDevices _devices;
    private readonly UIWarnings _warnings;
    private readonly UIThemeView _themes;
    private readonly Avalonia.Controls.Primitives.ToggleButton _theme;
    private List<UIElement> _rows = [];
    private string? _treeShown;
    private UILayoutDocument? _document;
    private bool _front;
    private bool _selecting;
    private UIClip? _clip;
    private readonly EditSteps _steps;

    public UIEditorView(EditorApp editor)
    {
        _editor = editor;
        var values = new UIValueRows(ParseAsset, AssetText, Fail)
        {
            AssetRow = (label, wish, get, set, lost, differs) => Assets.AssetField.Row(editor, label, wish, get, set, lost, differs),
            ThemeColors = () =>
            {
                var theme = Panel.Themes.Shown ?? UIThemeColors.Ready[0];
                return [("Text", theme.Text), ("Faint text", theme.Muted), ("Accent", theme.Accent), ("Button", theme.Button), ("Window", theme.Window), ("Field", theme.Field), ("Border", theme.Border), ("Shade", theme.Shade)];
            },
        };
        _inspector = new UIInspector(values, Adjusted, Fail);
        _type.ItemsSource = UILayoutSerializer.TypeNames.Where(t => t != nameof(UIElement)).Order(StringComparer.Ordinal).ToList();
        _type.SelectedItem = "Button";
        _tree.SelectionMode = SelectionMode.Multiple; // Ctrl and Shift
        _tree.Styles.Add(ShellTheme.CompactItems());
        var resolution = _resolution = new ComboBox { ItemsSource = UIEditorPanel.ResolutionNames, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
        resolution.SelectionChanged += (_, _) =>
        {
            Panel.Resolution = resolution.SelectedIndex;
            Panel.CaptureSoon();
        };
        _themes = new UIThemeView(editor, () => Panel.Themes, () => Panel.ThemesChanged(), Fail) { IsVisible = false };
        var theme = _theme = new Avalonia.Controls.Primitives.ToggleButton { Content = "Theme", FontSize = 12, Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        ToolTip.SetTip(theme, "Colors, corners and font of all the game's screens");
        var strip = _devices = new UIDevices(index => resolution.SelectedIndex = index);
        var devices = new CheckBox { Content = "Other screens", FontSize = 12, IsChecked = true, Focusable = false, Margin = new Thickness(6, 0) };
        ToolTip.SetTip(devices, "Shows the layout on a phone and a tablet as well, under the preview");
        devices.IsCheckedChanged += (_, _) =>
        {
            Panel.ShowDevices = strip.IsVisible = devices.IsChecked == true;
            Panel.CaptureSoon();
        };
        var ways = new CheckBox { Content = "Gamepad", FontSize = 12, Focusable = false, Margin = new Thickness(6, 0) };
        ToolTip.SetTip(ways, "Draws where a gamepad and the arrow keys go from each element");
        ways.IsCheckedChanged += (_, _) => _preview.ShowsWays = ways.IsChecked == true;
        var texts = new ComboBox { ItemsSource = new[] { UITextPreview.AsTheyAre }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 12 };
        ToolTip.SetTip(texts, "Tries other texts in the preview, to see whether they fit. The layout stays as it is.");
        texts.DropDownOpened += (_, _) =>
        {
            var chosen = texts.SelectedItem as string;
            var names = UITextPreview.Names(Translations());
            if (!names.SequenceEqual(texts.ItemsSource!.Cast<string>()))
            {
                texts.ItemsSource = names;
                texts.SelectedItem = names.Contains(chosen) ? chosen : UITextPreview.AsTheyAre;
            }
        };
        texts.SelectionChanged += (_, _) => Panel.Texts = UITextPreview.For(texts.SelectedItem as string ?? UITextPreview.AsTheyAre, Translations());
        var toolbar = _toolbar = new ToolBar { Margin = new Thickness(4, 3) }
            .AddFile(_file, Save, Undo, Redo)
            .Add(_type, rank: 5, full: 130, least: 90, word: "What Add adds")
            .Add(Text("Add", "Adds the widget inside the selected element.", () => Act(d => d.Add(_type.SelectedItem as string ?? "Button"))), rank: 5)
            .Add(Child("Duplicate", d => d.Duplicate()), rank: 1).Add(Child("Delete", d => d.Delete()), rank: 1).Add(Child("Up", d => d.Move(-1)), rank: 1).Add(Child("Down", d => d.Move(1)), rank: 1) // keys do these too
            .Add(resolution, rank: 4, full: 190, least: 110, word: "Screen")
            .Add(texts, rank: 2, full: 150, least: 100, word: "Texts")
            .Add(devices, rank: 2)
            .Add(ways, rank: 2)
            .Add(theme, rank: 3)
            .Add(_warnings = new UIWarnings(Warned, Cure, w => Act(_ => w.Element.WithoutWarnings = true)), rank: ToolFit.Always);
        _tree.SelectionChanged += (_, _) =>
        {
            if (!_selecting && _document is { } document && _tree.Selection.SelectedIndexes.Where(i => i < _rows.Count).Select(i => _rows[i]).ToList() is { Count: > 0 } chosen)
            {
                document.Select([.. chosen.OrderBy(e => e == document.Selected ? 0 : 1)]); // the inspector stays with the one it shows
                _preview.InvalidateVisual();
            }
        };
        _preview.Changing += () => Panel.CaptureSoon();
        _preview.Changed += Edited;
        _preview.FileRefused = file => PictureOf(file) is null ? "Only pictures can be put here" : null;
        _preview.FileDropped += (file, at) =>
        {
            if (PictureOf(file) is { } picture)
            {
                Act(d => d.AddPicture(file.Asset, file.Part is null ? Path.GetFileNameWithoutExtension(picture.Path) : file.Name, at));
                _preview.Focus();
            }
        };
        _preview.MenuAsked += at => Menu(at, here: true).Open(_preview);
        _wiring = new UIWiringView(editor, Edited);
        var inspector = new ScrollViewer { Content = new StackPanel { Children = { _themes, _wiring, _inspector } } };
        _steps = new EditSteps(inspector, Commit);
        var middle = new DockPanel();
        SetDock(_devices, Avalonia.Controls.Dock.Bottom);
        middle.Children.AddRange([_devices, _preview]);
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(inspector, 2);
        var palette = new UIPalette(_preview, piece => Act(d => d.Add(piece)), (piece, at) => Act(d => d.AddAt(piece, _preview.ToLayout(at))));
        var left = new Grid { RowDefinitions = new RowDefinitions("2*,4,*") };
        var splitter = new GridSplitter { Background = ShellTheme.Line };
        var tree = new UITreeDrag(_tree, MoveRow);
        Grid.SetRow(splitter, 1);
        Grid.SetRow(tree, 2);
        left.Children.AddRange([new ScrollViewer { Content = palette }, splitter, tree]);
        _tree.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == Avalonia.Input.MouseButton.Right && _document?.Selected is { } selected)
            {
                Menu(new Mathematics.Vector2(selected.Bounds.X + (selected.Bounds.Width / 2f), selected.Bounds.Y + (selected.Bounds.Height / 2f)), here: false).Open(_tree);
            }
        });
        _body.Children.AddRange([left, middle, inspector]);
        SetDock(toolbar, Avalonia.Controls.Dock.Top);
        SetDock(_message, Avalonia.Controls.Dock.Top);
        _message.IsVisible = false;
        _empty = EmptyState.OfFiles(editor, Icons.LayoutTemplate, "No screen is open.", Borealise.Engine.Serialization.AssetTypes.UILayout, "New screen", (actions, folder) => actions.CreateUILayout(folder));
        SetDock(_empty, Avalonia.Controls.Dock.Top);
        Children.AddRange([toolbar, _message, _empty, _body]);
        AddHandler(KeyDownEvent, OnKeys, RoutingStrategies.Tunnel);
        editor.ShellDrafts.Add(() => Panel.Drafts);
    }

    public override string Title => "UI Editor";

    public override bool HasOwnObjects => true;

    public override bool HasOwnProperties => _document is not null;

    public override string Icon => Icons.PanelTop;

    private UIEditorPanel Panel => _editor.ShellUIEditor;

    public override IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> OpenFiles => _document is { } open ? [new(open.FullPath)] : [];

    public override void Reopen(IReadOnlyList<Borealise.Engine.Editor.Services.OpenFile> files) => _editor.ShellContext.OpenUILayoutRequest = files[^1].File;

    public override IReadOnlyList<Draft> Drafts => Panel.Drafts;

    public override void CloseFiles()
    {
        Panel.Close();
        _document = null;
    }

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
            _preview.Document = _document;
            _preview.LayoutScale = Panel.LayoutScale;
            _preview.Show(capture.Pixels, capture.Width, capture.Height);
            _preview.FindWays();
        }

        if (Panel.TakeDevices() is { } shots)
        {
            _devices.Show(shots);
        }
    }

    public override void Show()
    {
        _empty.Show(_document is null);
        if (Panel.Error is { } error)
        {
            (_message.Text, _message.Foreground, _message.IsVisible) = (error, ShellTheme.Error, true);
        }
        else
        {
            _message.IsVisible = false;
        }

        _body.IsVisible = _toolbar.IsVisible = _document is not null;
        if (_document is not { } document)
        {
            return;
        }

        ToolBar.ShowFile(_file, document.FullPath, document.IsDirty);
        var isChild = document.Selected is { } s && s != document.Root;
        _childActions.ForEach(b => b.IsEnabled = isChild);
        ShowTree(document);
        _warnings.Show(Panel.ShowDevices ? Panel.Warnings : []);
        _themes.IsVisible = _theme.IsChecked == true;
        _wiring.IsVisible = _inspector.IsVisible = !_themes.IsVisible;
        if (_themes.IsVisible)
        {
            _themes.Show();
        }

        _wiring.Show(document);
        Panel.Design = _wiring.Design;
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

        var chosen = document.Selection.Select(e => _rows.IndexOf(e)).Where(i => i >= 0).ToHashSet();
        if (!chosen.SetEquals(_tree.Selection.SelectedIndexes))
        {
            _tree.Selection.Clear();
            foreach (var index in chosen)
            {
                _tree.Selection.Select(index);
            }
        }

        _selecting = false;
    }

    /// <summary>Puts one row of the tree before, into or after another; or only says whether that can be done.</summary>
    private bool MoveRow(int moved, int target, int where, bool now)
    {
        if (_document is not { } document || moved <= 0 || moved >= _rows.Count || target < 0 || target >= _rows.Count)
        {
            return false;
        }

        var (element, other) = (_rows[moved], _rows[target]);
        var holder = where == 0 ? other : other == document.Root ? null : UILayoutDocument.HolderOfChild(other);
        if (holder is null || !UILayoutDocument.CanMoveInto(element, holder))
        {
            return false;
        }

        if (now)
        {
            var children = UILayoutDocument.EditableChildren(holder);
            var index = where == 0 ? children.Count : children.ToList().IndexOf(other) + (where > 0 ? 1 : 0);
            Act(d => d.MoveInto(element, holder, index));
            _preview.Focus(); // the row that had the keyboard is gone
        }

        return true;
    }

    private void Edited()
    {
        Commit();
        Panel.Error = null;
        Panel.CaptureSoon();
    }

    private AssetRecord? PictureOf(Assets.ProjectEntry file) =>
        file.Guid is { } guid && _editor.ShellContext.Session.Assets.Get(guid) is { } record && AssetTypes.Fits(record.Type, AssetTypes.Texture) ? record : null;

    private void Commit() => _document?.Commit();

    private IReadOnlyList<IReadOnlyList<string>> Translations()
    {
        try
        {
            return Panel.Translations();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorLog.ActionFailed(_editor.ShellContext.Logger, ex, "Read the translations");
            return [];
        }
    }

    /// <summary>A value changed in the inspector: a number dragged by its name is one step when it is let go.</summary>
    private void Adjusted()
    {
        Panel.Error = null;
        Panel.CaptureSoon();
        _steps.Edited();
    }

    private void Copy()
    {
        if (_document?.Copy() is { } clip)
        {
            _clip = clip;
        }
    }

    private void Cut()
    {
        if (_document?.Cut() is { } clip)
        {
            _clip = clip;
            Edited();
            _preview.Focus(); // the row that had the keyboard is gone
        }
    }

    /// <summary>Lines up what is selected in a new panel (<see cref="UILayoutDocument.Group"/>).</summary>
    private void Group(LayoutMode? mode)
    {
        UILineUp? made = null;
        Act(d => made = d.Group(mode));
        if (made is { Overlap: true })
        {
            Fail("Some of them lay over each other, so they moved apart.");
        }

        _preview.Focus();
    }

    private void Ungroup()
    {
        Act(d => d.Ungroup());
        _preview.Focus();
    }

    /// <summary>Shows what a warning is about, on a screen where it happens.</summary>
    private void Warned(UIWarning warning)
    {
        if (_document is { } document)
        {
            document.Select(warning.Other is { } other && UILayoutDocument.HolderOfChild(other) is not null ? [warning.Element, other] : [warning.Element]);
            if (!warning.Screens.Contains(_resolution.SelectedItem as string))
            {
                _resolution.SelectedItem = warning.Screens[0];
            }

            _preview.InvalidateVisual();
        }
    }

    private void Cure(UIWarning warning)
    {
        if (warning.Problem != UIProblem.SmallForFinger)
        {
            Act(_ => UIChecks.Fix(warning, Panel.LayoutSize));
        }
        else if (_document is { } document && !_wiring.FitFingers(document))
        {
            Fail("Put this layout into the open scene first: how large things are for fingers is kept there.");
        }

        Panel.CaptureSoon();
    }

    private void Paste(Action<UILayoutDocument, UIClip> paste)
    {
        if (_clip is { } clip)
        {
            Act(d => paste(d, clip));
        }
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
        (TopLevel.GetTopLevel(this) as ICommitsTyped)?.CommitTyped();
        if (Panel.Save())
        {
            _editor.ShellSaveLinks();
        }

        Panel.CaptureSoon();
    }

    private void Undo() => Step(d => d.UndoLink, h => h.UndoTag, _editor.ShellUndo, d => d.Undo(), t => t.Undo());

    private void Redo() => Step(d => d.RedoLink, h => h.RedoTag, _editor.ShellRedo, d => d.Redo(), t => t.Redo());

    /// <summary>One step back or forth in what is shown: the themes, the layout, or the layout with the scene when it is one step of both.</summary>
    private void Step(Func<UILayoutDocument, object?> link, Func<UndoHistory, object?> tag, Action both, Action<UILayoutDocument> layout, Action<UIThemeEditing> themes)
    {
        if (_themes.IsVisible)
        {
            themes(Panel.Themes);
            Panel.ThemesChanged();
            return;
        }

        if (_document is not { } document)
        {
            return;
        }

        if (link(document) is not { } step)
        {
            Act(layout);
        }
        else if (tag(_editor.ShellContext.Session.History) == step)
        {
            both();
            Panel.Error = null;
            Panel.CaptureSoon();
        }
        else
        {
            Act(layout);
            Fail("The scene was changed since then, so only the layout went back. Look at what this button does.");
        }
    }

    private void Fail(string message) => Panel.Error = message;

    private void OnKeys(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = _preview.IsFocused && OnPreviewKey(e);
            return;
        }

        Action? action = e.Key switch
        {
            Avalonia.Input.Key.S => Save,
            _ when e.Source is TextBox => null, // the field undoes its own typing
            Avalonia.Input.Key.D => () => Act(d => d.Duplicate()),
            Avalonia.Input.Key.G when e.KeyModifiers.HasFlag(KeyModifiers.Shift) => Ungroup,
            Avalonia.Input.Key.G => () => Group(null),
            Avalonia.Input.Key.C => Copy,
            Avalonia.Input.Key.X => Cut,
            Avalonia.Input.Key.V => () => Paste((d, clip) => d.Paste(clip, inside: e.KeyModifiers.HasFlag(KeyModifiers.Shift))),
            Avalonia.Input.Key.A => () => Act(d => d.Select(UILayoutDocument.EditableChildren(d.Selected is { Parent: { } parent } one && one != d.Root ? parent : d.Root))),
            Avalonia.Input.Key.Z when !e.KeyModifiers.HasFlag(KeyModifiers.Shift) => Undo,
            Avalonia.Input.Key.Z or Avalonia.Input.Key.Y => Redo,
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    /// <summary>Arrows move by a pixel, with Shift by ten; Delete; Esc gives up a drag, else selects the parent.</summary>
    private bool OnPreviewKey(KeyEventArgs e)
    {
        if (_document is not { } document)
        {
            return false;
        }

        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10f : 1f;
        var by = e.Key switch
        {
            Avalonia.Input.Key.Left => new Mathematics.Vector2(-step, 0f),
            Avalonia.Input.Key.Right => new Mathematics.Vector2(step, 0f),
            Avalonia.Input.Key.Up => new Mathematics.Vector2(0f, -step),
            Avalonia.Input.Key.Down => new Mathematics.Vector2(0f, step),
            _ => Mathematics.Vector2.Zero,
        };
        if (by != Mathematics.Vector2.Zero)
        {
            foreach (var element in document.Selection.Where(UIPlacement.IsFree))
            {
                UIPlacement.SetRect(element, new Mathematics.Rect(element.Bounds.X + by.X, element.Bounds.Y + by.Y, element.Bounds.Width, element.Bounds.Height));
            }

            Edited();
            return true;
        }

        switch (e.Key)
        {
            case Avalonia.Input.Key.D1 or Avalonia.Input.Key.NumPad1:
                _preview.ShowActual();
                return true;
            case Avalonia.Input.Key.D0 or Avalonia.Input.Key.NumPad0:
                _preview.ShowAll();
                return true;
            case Avalonia.Input.Key.F:
                _preview.ShowSelected();
                return true;
            case Avalonia.Input.Key.Space:
                _preview.Grabs = true;
                return true;
            case Avalonia.Input.Key.Delete:
                Act(d => d.Delete());
                return true;
            case Avalonia.Input.Key.Escape:
                if (!_preview.Cancel() && document.Selected is { Parent: { } parent } selected && selected != document.Root)
                {
                    document.Selected = parent.Parent is UI.Widgets.ScrollView scroll && scroll.Content == parent ? scroll : parent;
                    _preview.InvalidateVisual();
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>What can be done with what is selected, and what can be put at the point.</summary>
    /// <param name="here">The point is under the mouse, so things can be pasted there.</param>
    private ContextMenu Menu(Mathematics.Vector2 at, bool here)
    {
        MenuItem Item(string text, Action<UILayoutDocument> action, string? keys = null, bool enabled = true)
        {
            var item = new MenuItem { Header = text, IsEnabled = enabled, InputGesture = keys is null ? null : KeyGesture.Parse(keys) };
            item.Click += (_, _) => Act(action);
            return item;
        }

        var child = _document!.Selected != _document.Root;
        var add = new MenuItem { Header = "Add here" };
        foreach (var piece in UIPieces.All)
        {
            add.Items.Add(Item(piece.Name, d => d.AddAt(piece, at)));
        }

        add.Items.Add(new Separator());
        foreach (var type in UILayoutSerializer.TypeNames.Where(t => t != nameof(UIElement)).Order(StringComparer.Ordinal))
        {
            add.Items.Add(Item(type, d => d.AddAt(type, at)));
        }

        MenuItem Stack(string text, LayoutMode? mode, string? keys = null)
        {
            var item = new MenuItem { Header = text, InputGesture = keys is null ? null : KeyGesture.Parse(keys) };
            item.Click += (_, _) => Group(mode);
            return item;
        }

        var group = new MenuItem
        {
            Header = "Group", IsEnabled = child,
            Items = { Stack("As they lie", null, "Ctrl+G"), new Separator(), Stack("Column", LayoutMode.Column), Stack("Row", LayoutMode.Row), Stack("Grid", LayoutMode.Grid), Stack("Panel, everything stays", LayoutMode.Absolute) },
        };
        return new ContextMenu
        {
            Items =
            {
                add, new Separator(), Item("Cut", _ => Cut(), "Ctrl+X", child), Item("Copy", _ => Copy(), "Ctrl+C", child),
                here ? Item("Paste here", _ => Paste((d, clip) => d.PasteAt(clip, at)), null, _clip is not null) : Item("Paste beside", _ => Paste((d, clip) => d.Paste(clip)), "Ctrl+V", _clip is not null),
                Item("Paste inside", _ => Paste((d, clip) => d.Paste(clip, inside: true)), "Ctrl+Shift+V", _clip is not null), Item("Duplicate", d => d.Duplicate(), "Ctrl+D", child), Item("Delete", d => d.Delete(), "Delete", child), new Separator(),
                group, Item("Ungroup", d => d.Ungroup(), "Ctrl+Shift+G", _document.SelectedParts.Any(p => p is UI.Widgets.Panel && p.Children.Count > 0)), new Separator(),
                new MenuItem
                {
                    Header = "Order", IsEnabled = child,
                    Items = { Item("To the front", d => d.Arrange(UIOrder.Front)), Item("Forward", d => d.Arrange(UIOrder.Forward)), Item("Backward", d => d.Arrange(UIOrder.Backward)), Item("To the back", d => d.Arrange(UIOrder.Back)) },
                },
            },
        };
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
        _editor.ShellContext.Session.Assets.TryGetPath(asset.Guid, out var path) && asset.SubAsset is null ? path : asset.ToString();

    private AssetRef? ParseAsset(string text)
    {
        if (AssetRef.TryParse(text, out var named))
        {
            return named;
        }

        return _editor.ShellContext.Session.Assets.TryGetGuid(text, out var guid) ? new AssetRef(guid) : null;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// The selected object's properties as a grid: its name and active switch, a search over the rows, then one category per
/// component (Transform first) with a row per member, and Add Component. The rows are rebuilt when the selection or its
/// components change and otherwise only show the current values (<see cref="Show"/>); edits go to the editor's queue
/// and are recorded for undo there. Members the grid cannot edit (references, lists, custom inspectors) stay in the
/// ImGui Inspector.
/// </summary>
internal sealed class PropertiesPanel : DockPanel
{
    private readonly EditorApp _editor;
    private readonly TextBox _name = new() { FontSize = 13, MinHeight = 24, Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0) };
    private readonly CheckBox _active = new() { Focusable = false, MinHeight = 0, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBox _search = new() { PlaceholderText = "Search properties", FontSize = 12, MinHeight = 24, Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0), Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _categories = new();
    private readonly ComboBox _add = new() { PlaceholderText = "Add Component", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(8) };
    private readonly List<PropertyRow> _rows = [];
    private readonly List<Tools.ComponentTool> _tools = [];
    private readonly AssetView _asset;
    private readonly ScrollViewer _scroll;
    private readonly List<(CheckBox Switch, Component Component)> _switches = [];
    private readonly StackPanel _header = new();
    private GameObject? _shown;
    private int _count;
    private Component[] _components = [];

    public PropertiesPanel(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        Width = 340;
        var title = new TextBlock { Text = "Properties", FontSize = 13, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = ShellTheme.Text, Margin = new Thickness(0, 0, 0, 6) };
        var nameRow = new DockPanel();
        DockPanel.SetDock(_active, Dock.Left);
        nameRow.Children.AddRange([_active, _name]);
        _header.Children.AddRange([title, nameRow, _search]);
        var top = new Border { Child = _header, Padding = new Thickness(8), BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
        SetDock(top, Dock.Top);
        _asset = new AssetView(editor);
        _scroll = new ScrollViewer { Content = _categories, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Children.AddRange([top, _scroll]);
        var leftEdge = new Border { Width = 1, Background = ShellTheme.Line };
        SetDock(leftEdge, Dock.Left);
        Children.Insert(0, leftEdge);

        _active.Click += (_, _) => Edit("Toggle Active", o => o.SetActive(_active.IsChecked == true));
        _name.LostFocus += (_, _) => Rename();
        editor.ShellRename = () =>
        {
            Show(); // the selection may be newer than what is shown
            _name.Focus();
            _name.SelectAll();
        };
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Rename();
            }
        };
        _search.TextChanged += (_, _) => Filter();
        _add.SelectionChanged += (_, _) =>
        {
            if (_add.SelectedItem is string id && _editor.ShellComponentTypes.FirstOrDefault(t => t.Key == id).Value is { } type)
            {
                Edit("Add Component", o => o.AddComponent(type));
                _add.SelectedItem = null;
            }
        };
    }

    /// <summary>Follows the selection: rebuilds the rows when it or its components changed, else refreshes their values.</summary>
    public void Show()
    {
        if (_editor.ShellSelectedAsset is { } asset)
        {
            _scroll.Content = _asset;
            _header.IsVisible = false;
            _asset.Show(asset);
            return;
        }

        _scroll.Content = _categories;
        _header.IsVisible = true;
        var selected = _editor.ShellSelected;
        var components = selected?.Components.ToArray() ?? [];
        var all = _editor.ShellSelectedAll;
        if (all.Count > 1)
        {
            // What all of them have: a change goes to each.
            components = [.. components.Where(c => all.All(o => o.Components.Any(other => other.GetType() == c.GetType())))];
        }

        if (!ReferenceEquals(selected, _shown) || !components.SequenceEqual(_components) || all.Count != _count)
        {
            (_shown, _components, _count) = (selected, components, all.Count);
            Rebuild();
        }

        if (_shown is not { } shown)
        {
            return;
        }

        _active.IsChecked = shown.ActiveSelf;
        if (!_name.IsFocused && _name.Text != shown.Name)
        {
            _name.Text = shown.Name;
        }

        foreach (var (toggle, component) in _switches)
        {
            toggle.IsChecked = component.Enabled; // undo and Play Mode change it too
        }

        foreach (var row in _rows)
        {
            if (row.IsVisible)
            {
                row.Refresh();
            }
        }

        foreach (var tool in _tools)
        {
            tool.Refresh();
        }
    }

    private void Rebuild()
    {
        _categories.Children.Clear();
        _rows.Clear();
        _tools.Clear();
        _switches.Clear();
        _name.IsEnabled = _active.IsEnabled = _search.IsEnabled = _shown is not null;
        if (_shown is not { } shown)
        {
            _name.Text = "";
            _categories.Children.Add(new TextBlock { Text = "Select an object in the Hierarchy or Scene view.", FontSize = 12, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(10) });
            return;
        }

        if (_count > 1)
        {
            _categories.Children.Add(new TextBlock { Text = $"{_count} objects selected. A change here goes to all of them; the values are those of '{shown.Name}'.", FontSize = 12, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(10, 8) });
        }

        _categories.Children.Add(Category("Transform", TransformRows(shown.Transform), null));
        foreach (var component in _components.Where(c => c is not Transform))
        {
            if (component is MissingComponent missing)
            {
                _categories.Children.Add(Category($"Missing: {missing.TypeId}", [PropertyEditors.ReadOnly("Data", () => "kept and saved unchanged", "The type is not registered")], component));
                continue;
            }

            _categories.Children.Add(Category(InspectableMember.Nicify(component.GetType().Name), MemberRows(component), component));
        }

        _add.ItemsSource = _editor.ShellComponentTypes.Where(t => _components.All(c => c.GetType() != t.Value)).Select(t => t.Key).ToArray();
        _categories.Children.Add(_add);
        Filter();
    }

    /// <summary>A component's foldout: its enabled switch and name; right-click for Remove Component.</summary>
    private Expander Category(string title, IReadOnlyList<PropertyRow> rows, Component? component)
    {
        _rows.AddRange(rows);
        var body = new StackPanel();
        body.Children.AddRange(rows);
        foreach (var tool in component is null ? [] : Tools.ComponentTool.For(_editor, component))
        {
            _tools.Add(tool);
            body.Children.Add(tool);
        }
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        if (component is not null and not MissingComponent)
        {
            var enabled = new CheckBox { IsChecked = component.Enabled, Focusable = false, MinHeight = 0, MinWidth = 0, Margin = new Thickness(0, 0, 6, 0) };
            enabled.Click += (_, _) => _editor.ShellEnable(component, enabled.IsChecked == true);
            header.Children.Add(enabled);
            _switches.Add((enabled, component));
        }

        header.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        if (component is not null)
        {
            var remove = new MenuItem { Header = "Remove Component" };
            remove.Click += (_, _) => _editor.ShellRemoveComponent(component);
            header.ContextMenu = new ContextMenu { Items = { remove } };
        }

        return new Expander
        {
            Header = header,
            Content = body,
            IsExpanded = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0, 2),
            Margin = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(0),
        };
    }

    private PropertyRow[] TransformRows(Transform t) =>
    [
        PropertyEditors.Vector("Position", 3, () => Array3(t.LocalPosition), v => EditAxes("Move", t.LocalPosition, Vector(v), o => o.Transform.LocalPosition, (o, to) => o.Transform.LocalPosition = to), 0.05),
        PropertyEditors.Vector("Rotation", 3, () => Array3(t.LocalEulerAngles), v => EditAxes("Rotate", t.LocalEulerAngles, Vector(v), o => o.Transform.LocalEulerAngles, (o, to) => o.Transform.LocalEulerAngles = to), 0.5),
        PropertyEditors.Vector("Scale", 3, () => Array3(t.LocalScale), v => EditAxes("Scale", t.LocalScale, Vector(v), o => o.Transform.LocalScale, (o, to) => o.Transform.LocalScale = to), 0.01),
    ];

    private PropertyRow[] MemberRows(Component component) =>
        [.. MemberInspector.GetMembers(component.GetType()).Where(m => m.Type != typeof(Particles.ParticleSystemSettings)).Select(member => PropertyRows.For(_editor, component, member, value => _editor.ShellSetMember(component, member, value)))];

    private void Filter()
    {
        var text = _search.Text?.Trim() ?? "";
        foreach (var row in _rows)
        {
            row.IsVisible = text.Length == 0 || row.Label.Contains(text, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var category in _categories.Children.OfType<Expander>())
        {
            var body = (StackPanel)category.Content!;
            category.IsVisible = text.Length == 0 || body.Children.OfType<PropertyRow>().Any(r => r.IsVisible)
                || ((category.Header as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);
        }
    }

    private void Rename()
    {
        if (_name.Text is { Length: > 0 } name && _shown is { } shown && name != shown.Name)
        {
            Edit("Rename", o => o.Name = name);
        }
    }

    private void Edit(string label, Action<GameObject> apply)
    {
        if (_shown is { } target)
        {
            var all = _editor.ShellActOn(target);
            _editor.ShellEdit(label, () =>
            {
                foreach (var one in all)
                {
                    apply(one);
                }
            });
        }
    }

    /// <summary>Only the numbers that changed go to the others: setting X puts objects in a column, their Y stays.</summary>
    private void EditAxes(string label, Vector3 before, Vector3 after, Func<GameObject, Vector3> get, Action<GameObject, Vector3> set) => Edit(label, o =>
    {
        var old = get(o);
        set(o, ReferenceEquals(o, _shown) ? after : new Vector3(after.X != before.X ? after.X : old.X, after.Y != before.Y ? after.Y : old.Y, after.Z != before.Z ? after.Z : old.Z));
    });

    private static double[] Array3(Vector3 v) => [v.X, v.Y, v.Z];

    private static Vector3 Vector(double[] v) => new((float)v[0], (float)v[1], (float)v[2]);
}

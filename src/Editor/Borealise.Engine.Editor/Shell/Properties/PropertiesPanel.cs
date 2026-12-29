// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// The selected object's properties as a grid: its name and active switch, a search over the rows, then one category per
/// component (Transform first) with a row per member, and Add Component. The rows are rebuilt when the selection or its
/// components change and otherwise only show the current values (<see cref="Show"/>); edits go to the editor's queue
/// and are recorded for undo there.
/// </summary>
internal sealed partial class PropertiesPanel : DockPanel
{
    private readonly EditorApp _editor;
    private readonly TextBox _name = new() { FontSize = 13, MinHeight = 24, Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0) };
    private readonly CheckBox _active = new() { MinHeight = 0, Margin = new Thickness(0, 0, 6, 0) };
    private readonly TextBox _search = new() { PlaceholderText = "Search properties", FontSize = 12, MinHeight = 24, Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0), Margin = new Thickness(0, 6, 0, 0) };
    private readonly StackPanel _categories = new();
    private readonly ComponentPicker _add;
    private readonly Docking.SideGrip _grip;
    private readonly List<PropertyRow> _rows = [];
    private readonly List<Tools.ComponentTool> _tools = [];
    private readonly AssetView _asset;
    private readonly ScrollViewer _scroll;
    private readonly List<(CheckBox Switch, Component Component)> _switches = [];
    private readonly StackPanel _header = new();
    private readonly TextBlock _title = new() { Text = "Properties", FontSize = 13, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = ShellTheme.Text }; // with an object its name says enough
    private readonly HashSet<string> _folded = []; // component names: folded on one object, folded on the next
    private readonly StackPanel _ofObject = new(); // its name, its switch and the search: nothing without an object
    private bool _filtering;
    private bool _built;
    private bool _flat;
    private GameObject? _shown;
    private Control? _beforeName; // what had the keyboard before the name was asked for: Enter and Escape give it back
    private int _count;
    private (Guid Root, AssetRef Prefab) _prefab;
    private Component[] _components = [];
    private readonly Dictionary<Component, IReadOnlyList<Component>> _same = []; // for one round of refreshing: every row asks

    public PropertiesPanel(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        Width = 340;
        var nameRow = new DockPanel();
        DockPanel.SetDock(_active, Dock.Left);
        nameRow.Children.AddRange([_active, _name]);
        ToolTip.SetTip(_active, "Active: off, the object and what is in it are not in the game");
        _ofObject.Children.AddRange([nameRow, _search]);
        _header.Children.AddRange([_title, _ofObject]);
        KeepKeyboardOnClick();
        var top = new Border { Child = _header, Padding = new Thickness(8), BorderBrush = ShellTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
        SetDock(top, Dock.Top);
        SetDock(_playing, Dock.Top);
        _asset = new AssetView(editor);
        _scroll = new ScrollViewer { Content = _categories, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Children.AddRange([_playing, top, _scroll]);
        _grip = new Docking.SideGrip(this, Dock.Left);
        SetDock(_grip, Dock.Left);
        Children.Insert(0, _grip);

        _active.Click += (_, _) => Edit("Toggle Active", o => o.SetActive(_active.IsChecked == true));
        _name.LostFocus += (_, _) => Rename();
        editor.ShellRename = () =>
        {
            Show(); // the selection may be newer than what is shown
            _beforeName = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control { } from && from != _name ? from : null;
            _name.Focus();
            _name.SelectAll();
        };
        editor.ShellAddComponent = () =>
        {
            Show();
            _add!.BringIntoView();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _add!.Flyout?.ShowAt(_add), Avalonia.Threading.DispatcherPriority.Loaded); // after the scroll
        };
        _name.KeyDown += (_, e) =>
        {
            if (e.Key is not (Avalonia.Input.Key.Enter or Avalonia.Input.Key.Escape))
            {
                return;
            }

            if (e.Key == Avalonia.Input.Key.Escape)
            {
                _name.Text = _name.PlaceholderText is null ? _shown?.Name ?? "" : "";
            }

            e.Handled = true;
            if (_beforeName is not { } before || !before.Focus()) // leaving the field applies the name
            {
                Rename();
            }

            _beforeName = null;
        };
        _search.TextChanged += (_, _) => Filter();
        _add = new ComponentPicker(editor, type => Edit("Add Component", o =>
        {
            if (ReferenceEquals(o, _shown) || o.Components.All(c => c.GetType() != type)) // of several, some may have it already
            {
                o.AddComponent(type);
            }
        }));
    }

    /// <summary>The width the window has for it.</summary>
    public void Fit(double width) => _grip.Fit(width);

    public Func<double> Most
    {
        set => _grip.Most = value;
    }

    /// <summary>The width chosen by hand, if one was.</summary>
    public double? Chosen
    {
        get => _grip.Chosen;
        set => _grip.Chosen = value;
    }

    /// <summary>Follows the selection: rebuilds the rows when it or its components changed, else refreshes their values.</summary>
    public void Show()
    {
        _playing.IsVisible = _editor.ShellContext?.PlayMode.IsPlaying == true && _editor.ShellSelectedAsset is null; // an asset is a file, and is changed for good
        if (_editor.ShellSelectedAsset is { } asset)
        {
            _scroll.Content = _asset;
            _header.IsVisible = false;
            _asset.Show(asset);
            return;
        }

        _same.Clear();
        _add.AddWhenCompiled();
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

        var prefab = PrefabLinks.RootOf(selected) is { } copy ? (copy.Id, copy.Prefab) : default;
        if (!_built || !ReferenceEquals(selected, _shown) || !components.SequenceEqual(_components) || all.Count != _count || prefab != _prefab || (selected is not null && IsFlat(all) != _flat))
        {
            _built = true;
            (_shown, _components, _count, _prefab) = (selected, components, all.Count, prefab);
            _flat = IsFlat(all);
            Rebuild();
        }

        if (_shown is not { } shown)
        {
            return;
        }

        _active.IsChecked = shown.ActiveSelf;
        // Objects with different names keep them until a new one is typed for all.
        var name = _count > 1 && all.Any(o => o.Name != shown.Name) ? "" : shown.Name;
        _name.PlaceholderText = name.Length == 0 ? PropertyEditors.Various : null;
        if (!_name.IsFocused && _name.Text != name)
        {
            _name.Text = name;
        }

        foreach (var (toggle, component) in _switches)
        {
            toggle.IsChecked = component.Enabled; // undo and Play Mode change it too
        }

        RefreshChanges();
        RefreshKeeps();
        RefreshMissing();
        if (_rows.Exists(r => r.Applies is { } applies && applies() != r.Applied))
        {
            Filter(); // a setting others depend on has changed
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
        _missing.Clear();
        _keeps.Clear();
        ForgetChanges();
        _ofObject.IsVisible = _shown is not null;
        _title.IsVisible = _shown is null;
        if (_shown is not { } shown)
        {
            _name.Text = "";
            _categories.Children.Add(new EmptyState(Icons.MousePointerClick, "Select an object in Structure or in the scene, or a file in Project."));
            return;
        }

        if (_count > 1)
        {
            _categories.Children.Add(new TextBlock { Text = $"{_count} objects, changed together. {PropertyEditors.Various} is where they differ.", FontSize = 12, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(10, 8) });
        }

        else if (PrefabLinks.RootOf(shown) is { } copy)
        {
            _categories.Children.Add(PrefabBar(copy));
        }

        _categories.Children.Add(Category("Transform", TransformRows(shown.Transform), shown.Transform));
        foreach (var component in _components.Where(c => c is not Transform))
        {
            if (component is MissingComponent missing)
            {
                var card = Category($"Missing: {MissingScripts.NameOf(missing.TypeId)}", [], component);
                ((StackPanel)card.Content!).Children.Add(MissingCard(missing));
                _categories.Children.Add(card);
                continue;
            }

            _categories.Children.Add(Category(InspectableMember.Nicify(component.GetType().Name), MemberRows(component), component));
        }

        _add.Offer(shown);
        _categories.Children.Add(_add);
        Filter();
    }

    /// <summary>A component's foldout: its enabled switch, its name and its menu, which a right click opens too.</summary>
    private Expander Category(string title, IReadOnlyList<PropertyRow> rows, Component? component)
    {
        _rows.AddRange(rows);
        var body = new StackPanel();
        body.Children.AddRange(rows);
        foreach (var tool in component is null or Transform ? [] : Tools.ComponentTool.For(_editor, component))
        {
            _tools.Add(tool);
            body.Children.Add(new Border { Child = tool }); // the search hides the border: a tool shows and hides itself
        }
        var header = new DockPanel();
        if (component is not null)
        {
            Button more = null!;
            more = ShellTheme.IconButton(Icons.EllipsisVertical, "Copy, paste, move, reset, remove", () => ShellMenu.Open(more, _editor.ShellComponentEntries(component), _editor.Shell), 22);
            DockPanel.SetDock(more, Dock.Right);
            header.Children.Add(more);
            if (component is not MissingComponent)
            {
                var help = ShellTheme.IconButton(Icons.CircleHelp, "What it is for, and each of its fields (F1)", () => _editor.ShellHelp(component.GetType()), 22);
                help.Foreground = ShellTheme.Muted;
                DockPanel.SetDock(help, Dock.Right);
                header.Children.Add(help);
                header.Children.Add(KeepButton(component));
            }

            header.ContextRequested += (_, e) =>
            {
                ShellMenu.Open(header, _editor.ShellComponentEntries(component), _editor.Shell, atPointer: true);
                e.Handled = true;
            };
        }

        if (component is not null and not MissingComponent and not Transform)
        {
            var enabled = new CheckBox { IsChecked = component.Enabled, MinHeight = 0, MinWidth = 0, Margin = new Thickness(0, 0, 6, 0) };
            enabled.Click += (_, _) => _editor.ShellEnable(component, enabled.IsChecked == true);
            header.Children.Add(enabled);
            _switches.Add((enabled, component));
        }

        // Without a switch the name still stands in line with the others.
        header.Children.Add(new TextBlock { Margin = new Thickness(component is null or MissingComponent or Transform ? 26 : 0, 0, 0, 0), Text = title, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var expander = new Expander
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Header = header,
            Tag = title,
            Content = body,
            IsExpanded = !_folded.Contains(title),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0, 2),
            Margin = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(0),
        };
        expander.Expanded += (_, _) => Fold(false);
        expander.Collapsed += (_, _) => Fold(true);
        void Fold(bool folded)
        {
            if (!_filtering && string.IsNullOrWhiteSpace(_search.Text)) // what a search opens is as it was afterwards
            {
                _ = folded ? _folded.Add(title) : _folded.Remove(title);
            }
        }

        return expander;
    }

    /// <summary>In a 2D project the depth, the two other turns and the scale into the depth are left out, unless one of them is set: nothing works in hiding.</summary>
    private bool IsFlat(IReadOnlyList<GameObject> all) => _editor.ShellIs2D && !_editor.ShellShows3D && all.All(o => TransformAxes.IsFlat(o.Transform));

    /// <summary>The type of the component a control of the panel belongs to.</summary>
    public Type? ComponentAt(Visual? source) => source?.GetSelfAndVisualAncestors().OfType<Expander>().Select(e => _components.FirstOrDefault(c => c is not MissingComponent && InspectableMember.Nicify(c.GetType().Name) == e.Tag as string)?.GetType()).FirstOrDefault(t => t is not null);

    private PropertyRow[] TransformRows(Transform t) => _flat ?
    [
        Of(t, "LocalPosition", PropertyEditors.Vector("Position", 2, () => Array3(t.LocalPosition), (v, axis) => EditAxis("Move", Vector(v), axis, o => o.Transform.LocalPosition, (o, to) => o.Transform.LocalPosition = to), 0.05, differs: axis => AxisDiffers(o => o.Transform.LocalPosition, axis))),
        Of(t, "LocalRotation", PropertyEditors.Number("Rotation", () => t.LocalEulerAngles.Z, v => EditAxis("Rotate", new Vector3(t.LocalEulerAngles.X, t.LocalEulerAngles.Y, (float)v), 2, o => o.Transform.LocalEulerAngles, (o, to) => o.Transform.LocalEulerAngles = to), 0.5, differs: _ => AxisDiffers(o => o.Transform.LocalEulerAngles, 2))),
        Of(t, "LocalScale", PropertyEditors.Vector("Scale", 2, () => Array3(t.LocalScale), (v, axis) => EditAxis("Scale", Vector(v), axis, o => o.Transform.LocalScale, (o, to) => o.Transform.LocalScale = to), 0.01, differs: axis => AxisDiffers(o => o.Transform.LocalScale, axis))),
    ] :
    [
        Of(t, "LocalPosition", PropertyEditors.Vector("Position", 3, () => Array3(t.LocalPosition), (v, axis) => EditAxis("Move", Vector(v), axis, o => o.Transform.LocalPosition, (o, to) => o.Transform.LocalPosition = to), 0.05, differs: axis => AxisDiffers(o => o.Transform.LocalPosition, axis))),
        Of(t, "LocalRotation", PropertyEditors.Vector("Rotation", 3, () => Array3(t.LocalEulerAngles), (v, axis) => EditAxis("Rotate", Vector(v), axis, o => o.Transform.LocalEulerAngles, (o, to) => o.Transform.LocalEulerAngles = to), 0.5, differs: axis => AxisDiffers(o => o.Transform.LocalEulerAngles, axis))),
        Of(t, "LocalScale", PropertyEditors.Vector("Scale", 3, () => Array3(t.LocalScale), (v, axis) => EditAxis("Scale", Vector(v), axis, o => o.Transform.LocalScale, (o, to) => o.Transform.LocalScale = to), 0.01, differs: axis => AxisDiffers(o => o.Transform.LocalScale, axis))),
    ];

    private bool AxisDiffers(Func<GameObject, Vector3> get, int axis)
    {
        if (_count < 2 || _shown is not { } shown)
        {
            return false;
        }

        float On(GameObject o) => MemberChanges.Numbers(get(o))[axis];
        var here = On(shown);
        return _editor.ShellSelectedAll.Any(o => !On(o).Equals(here));
    }

    private bool IsOpenVariant(GameObject copy) => _editor.ShellContext.Session.InPrefab && copy.Transform.Parent is null;

    /// <summary>The prefab this object is a copy of (or a part of one), and what can be done about it.</summary>
    private StackPanel PrefabBar(GameObject copy)
    {
        var path = _editor.ShellContext.Session.Assets.Get(copy.Prefab.Guid)?.Path;
        var buttons = new WrapPanel();
        void Add(string text, string tip, Action<GameObject> run, bool enabled = true)
        {
            var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 0), IsEnabled = enabled };
            ToolTip.SetTip(button, tip);
            var id = copy.Id;
            button.Click += (_, _) => _editor.Shell(() =>
            {
                if (_editor.ShellScene?.FindById(id) is { } now)
                {
                    run(now);
                }
            });
            buttons.Children.Add(button);
        }

        Add("Open", "Opens the prefab by itself; saving it updates every copy", o => _editor.ShellContext.OpenPrefabRequest = o.Prefab.Guid, path is not null);
        Add("Apply to all", "Saves this object to the prefab and updates every other copy, in the project's other scenes too. What was changed on a copy stays.", _editor.ShellContext.ApplyPrefab, path is not null);
        Add("Revert", "Makes this copy like the prefab again; its name and place stay", _editor.ShellContext.RevertPrefab, path is not null);
        Add("Unlink", "Makes it an ordinary object, which no longer follows the prefab", o =>
        {
            PrefabLinks.Unlink(o);
            _editor.ShellContext.Changed("Unlink Prefab");
        });
        var bar = new StackPanel { Spacing = 4, Margin = new Thickness(10, 8) };
        bar.Children.AddRange([new TextBlock { Text = path is null ? (IsOpenVariant(copy) ? "Variant of a prefab that no longer exists" : "Copy of a prefab that no longer exists") : IsOpenVariant(copy) && ReferenceEquals(copy, _shown) ? $"Variant of {path}: follows it wherever nothing else is chosen here" : ReferenceEquals(copy, _shown) ? $"Copy of {path}" : $"Part of '{copy.Name}', a copy of {path}", FontSize = 12, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, ChangesButton(copy), buttons]);
        return bar;
    }

    private PropertyRow[] MemberRows(Component component) =>
        [.. MemberInspector.GetMembers(component.GetType()).Where(m => m.Type != typeof(Particles.ParticleSystemSettings)).Select(member => Of(component, member.Name, PropertyRows.For(_editor, component, member, (value, touched) => _editor.ShellSetMember(component, member, value, touched), () => Same(component))))];

    private IReadOnlyList<Component> Same(Component component) => _same.TryGetValue(component, out var known) ? known : _same[component] = _editor.ShellSame(component);

    private void Filter()
    {
        _filtering = true;
        foreach (var category in _categories.Children.OfType<Expander>())
        {
            var (title, body) = ((string)category.Tag!, (StackPanel)category.Content!);
            var rows = body.Children.OfType<PropertyRow>().ToList();
            var found = PropertySearch.In(_search.Text, title, rows.Select(r => r.Label), _folded.Contains(title));
            foreach (var (row, shows) in rows.Zip(found.Rows))
            {
                row.Applied = row.Applies?.Invoke() ?? true;
                row.IsVisible = shows && row.Applied;
            }

            foreach (var other in body.Children.Where(c => c is not PropertyRow))
            {
                other.IsVisible = found.Everything;
            }

            (category.IsVisible, category.IsExpanded) = (found.Any, found.Open);
        }

        _filtering = false;
    }

    /// <summary>Tab goes to the switches, but a click on one leaves the keyboard where it was: with the scene, or the game that plays.</summary>
    private void KeepKeyboardOnClick() => AddHandler(PointerPressedEvent, (_, e) =>
    {
        if ((e.Source as Visual)?.FindAncestorOfType<CheckBox>(includeSelf: true) is { Focusable: true } box)
        {
            box.Focusable = false;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focusable = true);
        }
    }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

    private void Rename()
    {
        if (_name.Text is { Length: > 0 } name && _shown is { } shown && (name != shown.Name || _name.PlaceholderText is not null))
        {
            var all = _editor.ShellActOn(shown);
            _editor.Shell(() => _editor.ShellContext.Rename(all, name));
        }
    }

    private void Edit(string label, Action<GameObject> apply, Type? edited = null)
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
            }, edited);
        }
    }

    /// <summary>Only the number that was typed goes to the others: setting X puts objects in a column, their Y stays.</summary>
    private void EditAxis(string label, Vector3 value, int axis, Func<GameObject, Vector3> get, Action<GameObject, Vector3> set) => Edit(label, o =>
    {
        var old = get(o);
        set(o, ReferenceEquals(o, _shown) ? value : new Vector3(axis == 0 ? value.X : old.X, axis == 1 ? value.Y : old.Y, axis == 2 ? value.Z : old.Z));
    }, typeof(Transform));

    private static double[] Array3(Vector3 v) => [v.X, v.Y, v.Z];

    private static Vector3 Vector(double[] v) => new((float)v[0], (float)v[1], (float)v[2]);
}

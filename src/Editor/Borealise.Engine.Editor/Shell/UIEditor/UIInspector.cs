// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.UI;
using KeyEventArgs = Avalonia.Input.KeyEventArgs;
using Thickness = Avalonia.Thickness;
using TextBlock = Avalonia.Controls.TextBlock;
using TextBox = Avalonia.Controls.TextBox;
using Button = Avalonia.Controls.Button;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>
/// The selected UI element: name, text, font, its widget's properties, data bindings, its style and one state style
/// at a time (hover, pressed, focused, disabled, checked). Of several elements it shows what they have in common, with a sign where their
/// values differ, and a change goes to all of them (<see cref="UIChanges"/>). Rebuilt when the selection or the state styles change.
/// </summary>
internal sealed class UIInspector(UIValueRows values, Action edited, Action<string> fail) : StackPanel
{
    private static readonly UIState[] States = [UIState.Hover, UIState.Pressed, UIState.Focused, UIState.Disabled, UIState.Checked];
    private static readonly string[] InPlace = [nameof(UIElement.Left), nameof(UIElement.Top), nameof(UIElement.Width), nameof(UIElement.Height), nameof(UIElement.Margin), nameof(UIElement.Anchor), nameof(UIElement.Pivot)];
    private readonly List<Action> _refreshes = [];
    private UIState _state = UIState.Hover;
    private object? _shown;

    public void Show(UILayoutDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var elements = document.Selection;
        var key = string.Join(';', elements.Select(e => $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(e)} {e.StateStyles.ContainsKey(_state)} {e.Parent?.Layout} {e.Anchor} {e.Width.Kind} {e.Height.Kind}")) + _state;
        if (!Equals(key, _shown))
        {
            _shown = key;
            Build(document, elements);
        }

        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    private void Build(UILayoutDocument document, IReadOnlyList<UIElement> elements)
    {
        Children.Clear();
        _refreshes.Clear();
        Margin = new Thickness(6);
        if (elements.Count == 0)
        {
            Children.Add(Note("Select an element in the tree or the preview."));
            return;
        }

        var (element, several) = (elements[0], elements.Count > 1);
        var type = UIChanges.CommonType(elements);
        Children.Add(new TextBlock { Text = several ? $"{elements.Count} elements" : type.Name, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        if (several)
        {
            Children.Add(Note($"A change here goes to all of them; {PropertyEditors.Various} means that their values differ."));
        }
        else
        {
            Add(PropertyEditors.Text("Name", () => element.Name, v => Edit(() => element.Name = v)));
        }

        foreach (var text in new[] { UILayoutSerializer.TextPropertyOf(type), UILayoutSerializer.PlaceholderPropertyOf(type) }.OfType<PropertyInfo>())
        {
            Add(Value(text, elements));
        }

        Add(PropertyEditors.Text("Font", () => FontText(document, element), v =>
        {
            if (element.MissingFont is { } still && v == $"{still} (missing)")
            {
                return;
            }

            if (v.Trim().Length == 0)
            {
                Edit(() => SetFont(document, elements, null));
            }
            else if (values.Parse(typeof(AssetRef), v.Trim()) is not AssetRef asset || !SetFont(document, elements, asset))
            {
                fail($"Font '{v}' is not a font asset.");
            }
            else
            {
                edited();
            }
        }, differs: _ => elements.Any(e => FontText(document, e) != FontText(document, element))));
        var root = element == document.Root;
        if (!root && elements.All(e => e.Parent is not null))
        {
            Children.Add(Section("Place", true, [new AnchorPicker(elements, edited), .. UILayoutSerializer.EditableProperties(type).Where(p => InPlace.Contains(p.Name)).OrderBy(p => Array.IndexOf(InPlace, p.Name)).Select(p => Value(p, elements)).OfType<Control>()]));
        }

        Children.Add(Section("Properties", true, [.. UILayoutSerializer.EditableProperties(type).Where(p => root || !InPlace.Contains(p.Name)).Select(p => Value(p, elements)).OfType<Control>()]));
        if (!several)
        {
            Children.Add(Section("Data bindings", false, [Bindings(element), Note("One per line: property = data name (text = playerName). Shows, above, does it from lists; game code can set the names with UIDocument.Data.Set.")]));
        }

        Children.Add(Section("Style", true, Style(elements, [.. elements.Select(e => e.Style)])));
        Children.Add(Section("State styles", false, StateStyles(elements)));
    }

    private string FontText(UILayoutDocument document, UIElement element) =>
        document.FontOf(element) is { } font ? values.Format(font) : element.MissingFont is { } gone ? $"{gone} (missing)" : "";

    private static bool SetFont(UILayoutDocument document, IReadOnlyList<UIElement> elements, AssetRef? font) => elements.All(e => document.SetFont(e, font));

    private List<Control> StateStyles(IReadOnlyList<UIElement> elements)
    {
        List<Control> controls = [Track(PropertyEditors.Choice("State", [.. States.Select(s => s.ToString())], () => _state.ToString(), v => _state = Enum.Parse<UIState>(v)))];
        if (elements.All(e => e.StateStyles.ContainsKey(_state)))
        {
            controls.AddRange(Style(elements, [.. elements.Select(e => e.StateStyles[_state])]));
            controls.Add(Button("Remove state style", () => Edit(() =>
            {
                foreach (var element in elements)
                {
                    element.StateStyles.Remove(_state);
                    element.InvalidateLayout();
                }
            })));
        }
        else
        {
            controls.Add(Button($"Add {_state} style", () => Edit(() =>
            {
                foreach (var element in elements)
                {
                    element.StateStyles.TryAdd(_state, new UIStyle()); // the others keep theirs
                }
            })));
        }

        return controls;
    }

    private List<Control> Style(IReadOnlyList<UIElement> elements, IReadOnlyList<object> styles) =>
        [.. UILayoutSerializer.StyleProperties.Select(p => Row(p, elements, styles)).OfType<PropertyRow>().Select(Track)];

    private PropertyRow? Value(PropertyInfo property, IReadOnlyList<UIElement> elements) => Row(property, elements, elements) is { } row ? Track(row) : null;

    /// <summary>A row for a property of the elements themselves or of a style of each (<paramref name="targets"/>).</summary>
    private PropertyRow? Row(PropertyInfo property, IReadOnlyList<UIElement> elements, IReadOnlyList<object> targets) =>
        values.For(InspectableName(property), property.PropertyType, () => property.GetValue(targets[0]), (v, part) => Edit(() =>
        {
            UIChanges.Set(targets, property, v, part);
            foreach (var element in elements)
            {
                element.InvalidateLayout();
            }
        }), targets.Count > 1 ? part => UIChanges.Differs(targets, property, part) : null, UIValueRows.EmptyOf(property.Name));

    private TextBox Bindings(UIElement element)
    {
        var box = new TextBox { AcceptsReturn = true, MinHeight = 70, FontSize = 12, Text = UILayoutDocument.BindingsText(element) };
        box.LostFocus += (_, _) =>
        {
            if (UILayoutDocument.SetBindings(element, (box.Text ?? "").Replace("\r", "", StringComparison.Ordinal)) is { } problem)
            {
                fail(problem);
                box.Text = UILayoutDocument.BindingsText(element);
            }
            else
            {
                edited();
            }
        };
        return box;
    }

    private void Add(PropertyRow? row)
    {
        if (row is not null)
        {
            Children.Add(Track(row));
        }
    }

    private PropertyRow Track(PropertyRow row)
    {
        if (!_refreshes.Contains(row.Refresh))
        {
            _refreshes.Add(row.Refresh);
            row.Refresh();
        }

        return row;
    }

    private void Edit(Action change)
    {
        change();
        edited();
    }

    private static string InspectableName(PropertyInfo property) => Services.InspectableMember.Nicify(property.Name);

    private static Expander Section(string title, bool open, IEnumerable<Control> content)
    {
        var body = new StackPanel();
        body.Children.AddRange(content);
        return new Expander { Header = title, Content = body, IsExpanded = open, HorizontalAlignment = HorizontalAlignment.Stretch };
    }

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 2) };
        button.Click += (_, _) => click();
        return button;
    }
}

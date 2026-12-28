// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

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
/// at a time (hover, pressed, focused, disabled, checked). Rebuilt when the selection or the state styles change.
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
        var element = document.Selected;
        object key = (element, _state, element?.StateStyles.ContainsKey(_state), element?.Parent?.Layout, element?.Anchor, element?.Width.Kind, element?.Height.Kind);
        if (!Equals(key, _shown))
        {
            _shown = key;
            Build(document, element);
        }

        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    private void Build(UILayoutDocument document, UIElement? element)
    {
        Children.Clear();
        _refreshes.Clear();
        Margin = new Thickness(6);
        if (element is null)
        {
            Children.Add(Note("Select an element in the tree or the preview."));
            return;
        }

        var type = element.GetType();
        Children.Add(new TextBlock { Text = type.Name, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        Add(PropertyEditors.Text("Name", () => element.Name, v => Edit(() => element.Name = v)));
        foreach (var text in new[] { UILayoutSerializer.TextPropertyOf(type), UILayoutSerializer.PlaceholderPropertyOf(type) }.OfType<PropertyInfo>())
        {
            Add(Value(text, element, v => UILayoutDocument.SetProperty(element, text, v)));
        }

        Add(PropertyEditors.Text("Font", () => document.FontOf(element) is { } font ? values.Format(font) : element.MissingFont is { } gone ? $"{gone} (missing)" : "", v =>
        {
            if (element.MissingFont is { } still && v == $"{still} (missing)")
            {
                return;
            }

            if (v.Trim().Length == 0)
            {
                Edit(() => document.SetFont(element, null));
            }
            else if (values.Parse(typeof(AssetRef), v.Trim()) is not AssetRef asset || !document.SetFont(element, asset))
            {
                fail($"Font '{v}' is not a font asset.");
            }
            else
            {
                edited();
            }
        }));
        if (element != document.Root && element.Parent is not null)
        {
            Children.Add(Section("Place", true, [new AnchorPicker(element, edited), .. UILayoutSerializer.EditableProperties(type).Where(p => InPlace.Contains(p.Name)).OrderBy(p => Array.IndexOf(InPlace, p.Name)).Select(p => Value(p, element, v => UILayoutDocument.SetProperty(element, p, v))).OfType<Control>()]));
        }

        Children.Add(Section("Properties", true, [.. UILayoutSerializer.EditableProperties(type).Where(p => element == document.Root || !InPlace.Contains(p.Name)).Select(p => Value(p, element, v => UILayoutDocument.SetProperty(element, p, v))).OfType<Control>()]));
        Children.Add(Section("Data bindings", false, [Bindings(element), Note("One per line: property = data name (text = playerName). Shows, above, does it from lists; game code can set the names with UIDocument.Data.Set.")]));
        Children.Add(Section("Style", true, Style(element, element.Style)));
        Children.Add(Section("State styles", false, StateStyles(element)));
    }

    private List<Control> StateStyles(UIElement element)
    {
        List<Control> controls = [Track(PropertyEditors.Choice("State", [.. States.Select(s => s.ToString())], () => _state.ToString(), v => _state = Enum.Parse<UIState>(v)))];
        if (element.StateStyles.TryGetValue(_state, out var style))
        {
            controls.AddRange(Style(element, style));
            controls.Add(Button("Remove state style", () => Edit(() =>
            {
                element.StateStyles.Remove(_state);
                element.InvalidateLayout();
            })));
        }
        else
        {
            controls.Add(Button($"Add {_state} style", () => Edit(() => element.StateStyles[_state] = new UIStyle())));
        }

        return controls;
    }

    private List<Control> Style(UIElement element, UIStyle style) =>
        [.. UILayoutSerializer.StyleProperties.Select(p => values.For(InspectableName(p), p.PropertyType, () => p.GetValue(style), v => Edit(() => UILayoutDocument.SetStyle(element, style, p, v)))).OfType<PropertyRow>().Select(Track)];

    private PropertyRow? Value(PropertyInfo property, UIElement element, Action<object?> set) =>
        values.For(InspectableName(property), property.PropertyType, () => property.GetValue(element), v => Edit(() => set(v))) is { } row ? Track(row) : null;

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

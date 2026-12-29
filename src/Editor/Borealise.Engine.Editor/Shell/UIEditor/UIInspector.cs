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
    private static readonly string[] Sizes = [nameof(UIElement.MinWidth), nameof(UIElement.MaxWidth), nameof(UIElement.MinHeight), nameof(UIElement.MaxHeight), nameof(UIElement.Margin)];
    private static readonly string[] Free = [nameof(UIElement.Left), nameof(UIElement.Right), nameof(UIElement.Top), nameof(UIElement.Bottom), nameof(UIElement.Anchor), nameof(UIElement.Pivot)];
    private static readonly string[] Lined = [nameof(UIElement.FlexGrow), nameof(UIElement.FlexShrink), nameof(UIElement.FlexFrom), nameof(UIElement.AlignSelf)];
    private static readonly string[] InPlace = [nameof(UIElement.Width), nameof(UIElement.Height), .. Sizes, .. Free, .. Lined];
    private static readonly string[] Ways = [nameof(UIElement.FocusUp), nameof(UIElement.FocusDown), nameof(UIElement.FocusLeft), nameof(UIElement.FocusRight)];
    private static readonly Dictionary<string, PropertyInfo> ResolvedColors = typeof(ResolvedStyle).GetProperties().Where(p => p.PropertyType == typeof(Mathematics.Color)).ToDictionary(p => p.Name);
    private readonly List<Action> _refreshes = [];
    private UIState _state = UIState.Hover;
    private object? _shown;

    public void Show(UILayoutDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var elements = document.Selection;
        var key = string.Join(';', elements.Select(e => $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(e)} {e.StateStyles.ContainsKey(_state)} {e.Parent?.Layout} {e.Anchor} {UISizes.Of(e, true)} {UISizes.Of(e, false)}")) + _state;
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
            Add(PropertyEditors.Text("Name", () => element.Name, v => Edit(() => UIFocusWays.Rename(document.Root, element, v))));
        }

        foreach (var text in new[] { UILayoutSerializer.TextPropertyOf(type), UILayoutSerializer.PlaceholderPropertyOf(type) }.OfType<PropertyInfo>())
        {
            Add(Value(text, elements));
        }

        Add(values.AssetRow is { } field ? field("Font", Assets.AssetWish.Of(Serialization.AssetTypes.Font, "The theme's"), () => document.FontOf(element) ?? AssetRef.None, v =>
        {
            if (SetFont(document, elements, v.IsNone ? null : v))
            {
                edited();
            }
            else
            {
                fail("This font cannot be loaded.");
            }
        }, () => element.MissingFont, several ? _ => elements.Any(e => FontText(document, e) != FontText(document, element)) : null) : PropertyEditors.Text("Font", () => FontText(document, element), v =>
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
        if (root)
        {
            var safe = PropertyEditors.Switch("Safe Area", () => element.KeepsToSafeArea, v => Edit(() => element.KeepsToSafeArea = v));
            ToolTip.SetTip(safe, "On a phone what is in this panel stays off the camera in the screen, the round corners and the strip for gestures. Its background still goes to the edges.");
            Add(safe);
        }

        if (!root && elements.All(e => e.Parent is not null))
        {
            Children.Add(Section("Place", true, Place(elements, type)));
        }

        Children.Add(Section("Properties", true, [.. UILayoutSerializer.EditableProperties(type).Where(p => !(root ? Free.Concat(Lined) : InPlace).Contains(p.Name) && !Ways.Contains(p.Name) && p.Name != nameof(UIElement.KeepsToSafeArea)).Select(p => Value(p, elements)).OfType<Control>()]));
        if (!several && !root && element.Focusable)
        {
            Children.Add(Section("Gamepad and arrows", Ways.Any(w => Way(w, element).Length > 0), [.. Ways.Select(w => Track(WayRow(document, element, w)))]));
        }

        if (!several)
        {
            Children.Add(Section("Data bindings", false, [Bindings(element), Note("One per line: property = data name (text = playerName). Shows, above, does it from lists; game code can set the names with UIDocument.Data.Set.")]));
        }

        Children.Add(Section("Style", true, Style(elements, [.. elements.Select(e => e.Style)])));
        Children.Add(Section("State styles", false, StateStyles(elements)));
    }

    private static string Way(string property, UIElement element) => (string)typeof(UIElement).GetProperty(property)!.GetValue(element)!;

    private PropertyRow WayRow(UILayoutDocument document, UIElement element, string property) =>
        PropertyEditors.Pick(property["Focus".Length..], () => [("The nearest", ""), .. UIFocusWays.Names(document.Root).Where(n => n != element.Name).Select(n => (n, (object?)n))],
            () => Way(property, element) is { Length: > 0 } name ? document.Root.Find(name) is null ? $"{name} (missing)" : name : "The nearest",
            v => Edit(() => typeof(UIElement).GetProperty(property)!.SetValue(element, v as string ?? "")))
        .About(() => "Where an arrow or a gamepad goes from here. Elements with a name of their own can be chosen.");

    /// <summary>Only what does something there: a free element has edges, one in a row or a column has a share of it.</summary>
    private List<Control> Place(IReadOnlyList<UIElement> elements, Type type)
    {
        IEnumerable<Control> Rows(IEnumerable<string> names) => names.Select(n => type.GetProperty(n)).OfType<PropertyInfo>().Select(p => Value(p, elements)).OfType<Control>();
        List<Control> controls = [new AnchorPicker(elements, edited), Track(Size(elements, width: true)), Track(Size(elements, width: false))];
        if (elements.All(UIPlacement.IsFree))
        {
            controls.AddRange(Rows(Free));
        }
        else if (elements.All(e => e.Parent!.Layout is LayoutMode.Row or LayoutMode.Column))
        {
            if (elements.All(e => UISizes.Of(e, e.Parent!.Layout == LayoutMode.Row) is UISizing.RestOfSpace or UISizing.EqualParts))
            {
                controls.Add(Track(PropertyEditors.Number("Share", () => elements[0].FlexGrow, v => Edit(() => Each(e => e.FlexGrow = (float)Math.Max(0.01, v))), 0.1, differs: _ => elements.Any(e => e.FlexGrow != elements[0].FlexGrow))
                    .About(() => "How much of the free space it gets: 2 is twice as much as 1.")));
            }

            controls.Add(Track(PropertyEditors.Switch("Can Shrink", () => elements[0].FlexShrink > 0f, v => Edit(() => Each(e => e.FlexShrink = v ? 1f : 0f)), _ => elements.Any(e => e.FlexShrink > 0f != elements[0].FlexShrink > 0f))
                .About(() => "When there is too little room it gets smaller, down to its smallest size. Otherwise what does not fit sticks out.")));
            controls.AddRange(Rows([nameof(UIElement.AlignSelf)]));
        }

        controls.AddRange(Rows(Sizes));
        return controls;

        void Each(Action<UIElement> set)
        {
            foreach (var element in elements)
            {
                set(element);
            }
        }
    }

    /// <summary>"How wide?": the choice, and beside it the number, which can be typed as the other kind too (240, 50%, auto).</summary>
    private PropertyRow Size(IReadOnlyList<UIElement> elements, bool width)
    {
        var first = elements[0];
        var choices = UISizes.Choices(first, width).Where(c => elements.All(e => UISizes.Choices(e, width).Contains(c))).ToList();
        UIUnit Length(UIElement e) => width ? e.Width : e.Height;
        string Typed(UIElement e) => UISizes.Of(e, width) switch
        {
            UISizing.Pixels => values.Format(Length(e)).Replace("px", "", StringComparison.Ordinal),
            UISizing.Percent => values.Format(Length(e)),
            _ => "",
        };
        var label = width ? "Width" : "Height";
        var choice = PropertyEditors.Choice("", [.. choices.Select(c => InspectableMember.Nicify(c.ToString()))], () => InspectableMember.Nicify(UISizes.Of(first, width).ToString()), name => Edit(() =>
        {
            foreach (var element in elements)
            {
                UISizes.Set(element, width, choices.First(c => InspectableMember.Nicify(c.ToString()) == name));
            }
        }), _ => elements.Any(e => UISizes.Of(e, width) != UISizes.Of(first, width)));
        var number = PropertyEditors.Text("", () => Typed(first), text =>
        {
            if (values.Parse(typeof(UIUnit), text.Trim()) is UIUnit unit)
            {
                Edit(() =>
                {
                    foreach (var element in elements)
                    {
                        UISizes.SetLength(element, width, unit);
                    }
                });
            }
            else
            {
                fail($"{label}: '{text}' is not a length (240, 50% or auto).");
            }
        }, differs: _ => elements.Any(e => Typed(e) != Typed(first)));
        var (list, box) = (choice.TakeEditor(), number.TakeEditor());
        ToolTip.SetTip(box, "Pixels (240, 1920/2), a part of the parent (50%) or auto");
        Grid.SetColumn(list, 0);
        Grid.SetColumn(box, 2);
        return new PropertyRow(label, new Grid { ColumnDefinitions = new ColumnDefinitions("3*,3,2*"), Children = { list, box } }, () =>
        {
            choice.Refresh();
            number.Refresh();
            var length = elements.Any(e => UISizes.Of(e, width) is UISizing.Pixels or UISizing.Percent);
            box.IsVisible = length; // the other choices have no number, and longer names
            Grid.SetColumnSpan(list, length ? 1 : 3);
        });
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
        }), targets.Count > 1 ? part => UIChanges.Differs(targets, property, part) : null, UIValueRows.EmptyOf(property.Name),
            ResolvedColors.GetValueOrDefault(property.Name) is { } resolved && targets[0] is UIStyle ? () => (Mathematics.Color)resolved.GetValue(elements[0].ResolveStyle())! : null);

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

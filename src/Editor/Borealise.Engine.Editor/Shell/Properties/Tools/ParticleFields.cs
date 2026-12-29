// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Particles;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// The editors of a particle module's properties, read by reflection as the ImGui Inspector did: numbers, switches,
/// vectors, colors, choices, text and asset references as property rows; curves and gradients
/// (<see cref="ParticleCurveFields"/>), bursts and lists of settings objects as their own blocks. Every edit calls
/// <c>changed</c>, which records it; rows follow the values on <see cref="Refresh"/>.
/// </summary>
internal sealed class ParticleFields(EditorApp editor, Action changed, bool planar)
{
    private readonly List<Action> _refreshes = [];

    public void Refresh()
    {
        foreach (var refresh in _refreshes.ToArray())
        {
            refresh();
        }
    }

    /// <summary>The editable properties of a settings object (Enabled is the module's header switch).</summary>
    public static IEnumerable<PropertyInfo> Editable(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanRead && p.CanWrite && p.Name != "Enabled");

    public Control Field(object owner, PropertyInfo property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var label = property.Name == nameof(MainModule.StartSize3D) ? "Separate Axes" : InspectableMember.Nicify(property.Name);
        object? Get() => property.GetValue(owner);
        void Set(object? value)
        {
            property.SetValue(owner, value);
            changed();
        }

        return Get() switch
        {
            MinMaxCurve curve => new ParticleCurveFields(changed, _refreshes).Curve(label, curve),
            MinMaxGradient gradient => new ParticleCurveFields(changed, _refreshes).Gradient(label, gradient),
            List<ParticleBurst> bursts => List(label, bursts, Burst),
            List<CollisionPlane> planes => List(label, planes, item => Fields(item)),
            List<SubEmitter> emitters => List(label, emitters, item => Fields(item)),
            _ => Row(label, Get, Set, property, owner),
        };
    }

    private StackPanel Fields(object item)
    {
        var panel = new StackPanel();
        panel.Children.AddRange(Editable(item.GetType()).Select(p => Field(item, p)));
        return panel;
    }

    private PropertyRow Row(string label, Func<object?> get, Action<object?> set, PropertyInfo property, object owner)
    {
        PropertyRow row = get() switch
        {
            int when property.IsDefined(typeof(SortingLayerAttribute)) => PropertyEditors.Pick(label, () => PropertyRows.SortingChoices(editor), () => PropertyRows.SortingName(editor, (int)get()!), set),
            float => PropertyEditors.Number(label, () => (float)get()!, v => set((float)v), 0.05),
            int => PropertyEditors.Number(label, () => (int)get()!, v => set((int)Math.Max(property.Name == nameof(ParticleRendererSettings.SortingOrder) ? -SortingLayers.MostOrder : 0, v)), 1, integer: true),
            uint => PropertyEditors.Number(label, () => (uint)get()!, v => set((uint)Math.Max(0, v)), 1, integer: true),
            bool => PropertyEditors.Switch(label, () => (bool)get()!, v => set(v)),
            Vector3 => PropertyEditors.Vector(label, 3, () => Array3((Vector3)get()!), v => set(new Vector3((float)v[0], (float)v[1], (float)v[2])), 0.05),
            Color => PropertyEditors.Color(label, () => (Color)get()!, v => set(v)),
            string => PropertyEditors.Text(label, () => (string)get()!, v => set(v)),
            Enum e => EnumRow(label, e.GetType(), get, set, owner is ShapeModule && property.Name == nameof(ShapeModule.Kind)),
            AssetRef => AssetRow(label, property.Name == "Material" ? AssetTypes.Material : AssetTypes.Texture, get, set),
            var other => PropertyEditors.ReadOnly(label, () => other?.ToString() ?? "none", "Not editable here"),
        };
        _refreshes.Add(row.Refresh);
        row.Refresh();
        return row;
    }

    private PropertyRow EnumRow(string label, Type type, Func<object?> get, Action<object?> set, bool shapes)
    {
        // A shape list offers the shapes of the project's profile (Point is in both).
        var names = Enum.GetNames(type).Where(n => !shapes || n == nameof(ParticleShapeKind.Point) || ShapeModule.IsPlanar(Enum.Parse<ParticleShapeKind>(n)) == planar).ToArray();
        return PropertyEditors.Choice(label, [.. names.Select(InspectableMember.Nicify)], () => InspectableMember.Nicify(get()!.ToString()!), v => set(Enum.Parse(type, names.First(n => InspectableMember.Nicify(n) == v))));
    }

    private PropertyRow AssetRow(string label, string type, Func<object?> get, Action<object?> set) =>
        Assets.AssetField.Row(editor, label, Assets.AssetWish.Of(type) with { Cuts = planar && type == Serialization.AssetTypes.Texture }, () => get() is AssetRef asset ? asset : AssetRef.None, v => set(v));

    private StackPanel Burst(ParticleBurst burst)
    {
        var panel = new StackPanel();
        PropertyRow[] rows =
        [
            PropertyEditors.Number("Time (s)", () => burst.Time, v => (burst.Time, _) = ((float)Math.Max(0, v), Changed()), 0.01),
            PropertyEditors.Vector("Count (min, max)", 2, () => [burst.Count.Mode == CurveMode.RandomBetweenConstants ? burst.Count.Min : burst.Count.Max, burst.Count.Max], v => (burst.Count, _) = (v[0] == v[1] ? new MinMaxCurve((float)v[0]) : new MinMaxCurve((float)v[0], (float)v[1]), Changed()), 0.5),
            PropertyEditors.Number("Cycles (0 = repeat)", () => burst.Cycles, v => (burst.Cycles, _) = ((int)Math.Max(0, v), Changed()), 1, integer: true),
            PropertyEditors.Number("Interval (s)", () => burst.Interval, v => (burst.Interval, _) = ((float)Math.Max(0.001, v), Changed()), 0.01),
            PropertyEditors.Number("Probability", () => burst.Probability, v => (burst.Probability, _) = ((float)Math.Clamp(v, 0, 1), Changed()), 0.01),
        ];
        foreach (var row in rows)
        {
            _refreshes.Add(row.Refresh);
            row.Refresh();
        }

        panel.Children.AddRange(rows);
        return panel;
    }

    private bool Changed()
    {
        changed();
        return true;
    }

    /// <summary>A list: an expander per item with a remove button, and Add.</summary>
    private StackPanel List<T>(string label, List<T> items, Func<T, Control> body)
        where T : class, new()
    {
        var panel = new StackPanel { Margin = new Thickness(8, 2, 0, 2) };
        void Build()
        {
            panel.Children.Clear();
            panel.Children.Add(new TextBlock { Text = $"{label} ({items.Count})", FontSize = 12, Foreground = ShellTheme.Muted });
            foreach (var (item, index) in items.Select((item, index) => (item, index)))
            {
                var remove = new Button { Content = "Remove", FontSize = 11, Padding = new Thickness(6, 1) };
                remove.Click += (_, _) => Edit(() => items.Remove(item));
                var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                header.Children.AddRange([new TextBlock { Text = $"{InspectableMember.Nicify(typeof(T).Name)} {index + 1}", FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, remove]);
                panel.Children.Add(new Expander { Header = header, Content = body(item), HorizontalAlignment = HorizontalAlignment.Stretch });
            }

            var add = new Button { Content = "Add", FontSize = 11, Padding = new Thickness(8, 1), Margin = new Thickness(0, 2) };
            add.Click += (_, _) => Edit(() => items.Add(new T()));
            panel.Children.Add(add);
        }

        void Edit(Action change)
        {
            change();
            changed();
            Build();
        }

        Build();
        return panel;
    }

    private static double[] Array3(Vector3 v) => [v.X, v.Y, v.Z];
}

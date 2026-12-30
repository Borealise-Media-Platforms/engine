// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// The row for one component member, by its <see cref="MemberKind"/>: the editor that kind needs, reading the member
/// and handing a new value to <c>set</c> (which applies it through the member's checks). Kinds the grid does not edit show
/// their value, read-only, with a pointer to the Inspector.
/// </summary>
internal static class PropertyRows
{
    private static readonly HashSet<string> Unfolded = new(StringComparer.Ordinal); // nested settings stay open when the rows are built again

    private const int Deepest = 4; // settings within settings; also ends a class that holds itself

    /// <param name="set">Takes the new value and the part of it that was given (<see cref="MemberChanges.For(InspectableMember, object?, object?, object?, string, out object?)"/>).</param>
    /// <param name="same">The component and its like on the other selected objects, the shown one first.</param>
    public static PropertyRow For(EditorApp editor, Component component, InspectableMember member, Action<object?, string> set, Func<IReadOnlyList<Component>> same) =>
        When(component, member, About(editor, member, For(editor, member, member.DisplayName, () => component.IsDestroyed ? member.NewValue() : member.GetValue(component), set,
            all: () => same().Where(c => !c.IsDestroyed).Select(member.GetValue))));

    private static PropertyRow When(Component component, InspectableMember member, PropertyRow row)
    {
        row.Applies = () => component.IsDestroyed || member.Applies(component);
        return row;
    }

    private static PropertyRow About(EditorApp editor, InspectableMember member, PropertyRow row) =>
        row.Under(member.Header, member.Space).About(() => member.Tooltip ?? MemberDocs.Of(member, () => ScriptSources.Files(editor.ShellContext.Session.Project).Select(File.ReadAllText)));

    /// <param name="all">The value of every selected object; null in a list, whose entries are only those of the shown one.</param>
    private static PropertyRow For(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?, string> give, int depth = 0, Func<IEnumerable<object?>>? all = null)
    {
        ArgumentNullException.ThrowIfNull(editor);
        object? Get() => get();
        void Set(object? value) => give(value, "");
        Func<int, bool>? differs = all is null ? null : part =>
        {
            var first = true;
            object? shown = null;
            foreach (var value in all())
            {
                if (first)
                {
                    (first, shown) = (false, value);
                }
                else if (member.Kind is MemberKind.Vector2 or MemberKind.Vector3 or MemberKind.Vector4 or MemberKind.Rect ? !MemberChanges.Numbers(value)[part].Equals(MemberChanges.Numbers(shown)[part]) : !MemberChanges.Same(member, value, shown))
                {
                    return true;
                }
            }

            return false;
        };
        PropertyRow Number(Func<double> read, Action<double> write, double step, bool integer) => member.Range is { } range
            ? PropertyEditors.Slider(name, read, write, range.Min, range.Max, integer, differs)
            : PropertyEditors.Number(name, read, write, step, integer, differs);
        return member.Kind switch
        {
            MemberKind.Int when member.IsPhysicsLayer => PropertyEditors.Pick(name, () => LayerChoices(editor, (int)Get()!), () => LayerName(editor, (int)Get()!), Set, differs: differs),
            MemberKind.Int when member.IsSortingLayer => PropertyEditors.Pick(name, () => SortingChoices(editor), () => SortingName(editor, (int)Get()!), Set, differs: differs),
            MemberKind.Float => Number(() => (float)Get()!, v => Set((float)v), 0.05, false),
            MemberKind.Int => Number(() => (int)Get()!, v => Set((int)Math.Clamp(v, int.MinValue, int.MaxValue)), 1, true),
            MemberKind.Bool => PropertyEditors.Switch(name, () => (bool)Get()!, v => Set(v), differs),
            MemberKind.String => PropertyEditors.Text(name, () => (string?)Get() ?? "", v => Set(v), member.Lines, differs),
            MemberKind.AssetPath => Assets.AssetField.PathRow(editor, name, Assets.AssetWish.For(member), () => (string?)Get(), Set, differs),
            MemberKind.AssetReference => Assets.AssetField.Row(editor, name, Assets.AssetWish.For(member), () => Get() is AssetRef asset ? asset : AssetRef.None, v => Set(v), differs: differs),
            MemberKind.Vector2 => PropertyEditors.Vector(name, 2, () => Many(Get()), (v, axis) => give(new Vector2((float)v[0], (float)v[1]), $"{axis}"), 0.05, differs: differs),
            MemberKind.Vector3 => PropertyEditors.Vector(name, 3, () => Many(Get()), (v, axis) => give(new Vector3((float)v[0], (float)v[1], (float)v[2]), $"{axis}"), 0.05, differs: differs),
            MemberKind.Vector4 => PropertyEditors.Vector(name, 4, () => Many(Get()), (v, axis) => give(new Vector4((float)v[0], (float)v[1], (float)v[2], (float)v[3]), $"{axis}"), 1, ["L", "T", "R", "B"], differs),
            MemberKind.Rect => PropertyEditors.Vector(name, 4, () => Many(Get()), (v, axis) => give(new Rect((float)v[0], (float)v[1], (float)v[2], (float)v[3]), $"{axis}"), 1, ["X", "Y", "W", "H"], differs),
            MemberKind.Number => Number(() => Convert.ToDouble(Get(), System.Globalization.CultureInfo.InvariantCulture), v => Convertible(v, member.Type, Set), 1, member.Type != typeof(double) && member.Type != typeof(decimal)),
            MemberKind.Object when depth < Deepest => Nested(editor, member, name, Get, give, depth, all),
            MemberKind.List => List(editor, member, name, Get, Set, depth, differs),
            MemberKind.Color => PropertyEditors.Color(name, () => (Mathematics.Color)Get()!, v => Set(v), differs),
            MemberKind.Enum => PropertyEditors.Choice(name, Enum.GetNames(member.Type), () => Get()?.ToString() ?? "", v => Set(Enum.Parse(member.Type, v)), differs),
            MemberKind.GameObjectReference or MemberKind.ComponentReference =>
                PropertyEditors.Pick(name, () => editor.ShellReferenceChoices(member), () => editor.ShellDescribe(Get()), Set, o => MemberInspector.ResolveReference(member, o), differs),
            _ => PropertyEditors.ReadOnly(name, () => Describe(Get()), "Not editable in Properties yet"),
        };
    }

    /// <summary>The project's layers for drawing, the nearest first as they lie over each other.</summary>
    public static List<(string Name, object? Value)> SortingChoices(EditorApp editor) =>
        [.. editor.ShellContext.Session.Project.Sorting.ToLayers().All.Select(l => (l.Name, (object?)l.Id)).Reverse()];

    public static string SortingName(EditorApp editor, int layer) =>
        editor.ShellContext.Session.Project.Sorting.ToLayers().All.FirstOrDefault(l => l.Id == layer)?.Name ?? "Default (its layer is gone)";

    private static List<(string Name, object? Value)> LayerChoices(EditorApp editor, int now) =>
        [.. Enumerable.Range(0, PhysicsLayers.Count).Where(i => i == now || editor.ShellContext.Session.Project.Physics.ToLayers().Names[i].Length > 0).Select(i => (LayerName(editor, i), (object?)i))];

    private static string LayerName(EditorApp editor, int layer) =>
        editor.ShellContext.Session.Project.Physics.ToLayers().Names.ElementAtOrDefault(layer) is { Length: > 0 } name ? name : $"{layer} (no name)";

    private static void Convertible(double value, Type type, Action<object?> set)
    {
        try
        {
            set(Convert.ChangeType(value, type, System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (OverflowException)
        {
            // more than the type holds: the field shows the old number again
        }
    }

    /// <summary>
    /// Settings with settings in them: a row that unfolds into theirs. A change sets a copy with that one part changed, so undo and
    /// other objects never share it.
    /// </summary>
    private static PropertyRow Nested(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?, string> set, int depth, Func<IEnumerable<object?>>? all)
    {
        var (rows, body) = (new List<PropertyRow>(), new StackPanel { Margin = new Avalonia.Thickness(12, 0, 0, 0), IsVisible = false });
        var fold = new Button { FontSize = 12, MinHeight = 22, Padding = new Avalonia.Thickness(6, 0), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left, Background = Avalonia.Media.Brushes.Transparent, Focusable = false };
        var id = $"{member.Owner?.FullName}.{member.Name}.{name}.{depth}";
        fold.Click += (_, _) =>
        {
            if (get() is null)
            {
                set(member.NewValue(), "");
            }

            Unfold(!body.IsVisible);
            Refresh();
        };
        Unfold(Unfolded.Contains(id));
        return new PropertyRow(name, fold, Refresh).Below(body);

        void Unfold(bool open)
        {
            body.IsVisible = open;
            _ = open ? Unfolded.Add(id) : Unfolded.Remove(id);
            if (open && rows.Count == 0)
            {
                foreach (var part in member.Parts)
                {
                    var row = About(editor, part, For(editor, part, part.DisplayName, () => part.GetValue(get() ?? member.NewValue()!), (value, touched) =>
                    {
                        if (part.ChangedIn(get() ?? member.NewValue()!, value) is { } changed)
                        {
                            set(changed, touched.Length == 0 ? part.Name : $"{part.Name}.{touched}");
                        }
                    }, depth + 1, all is null ? null : () => all().Select(v => part.GetValue(v ?? member.NewValue()!))));
                    rows.Add(row);
                    body.Children.Add(row);
                }
            }
        }

        void Refresh()
        {
            fold.Content = get() is null ? "None (click to make one)" : body.IsVisible ? "Fold" : $"{member.Parts.Count} settings";
            foreach (var row in body.IsVisible ? rows : [])
            {
                row.Refresh();
            }
        }
    }

    /// <summary>A list: its entries under each other with a cross and a grip to drag them by, and a plus. Every change sets a new list, so undo and other objects never share one.</summary>
    private static PropertyRow List(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?> set, int depth, Func<int, bool>? differs)
    {
        var element = member.Element!;
        var (entries, count) = (new StackPanel(), new TextBlock { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        var rows = new List<PropertyRow>();
        List<object?> Now() => [.. (get() as System.Collections.IList ?? Array.Empty<object>()).Cast<object?>()];
        void Change(Action<List<object?>> change)
        {
            var values = Now();
            change(values);
            set(member.NewList(values));
        }

        var head = new DockPanel();
        var add = ShellTheme.IconButton(Icons.Plus, "Add an entry (a copy of the last)", () => Change(v => v.Add(v.Count > 0 ? v[^1] : element.NewValue())), 22);
        DockPanel.SetDock(add, Dock.Right);
        head.Children.AddRange([add, count]);
        var body = new StackPanel();
        body.Children.Add(head);
        var wide = element.Kind == MemberKind.Object;
        var held = new EntryDrag(entries, (from, to) => Change(v => ListEdits.Move(v, from, to)));
        if (!wide)
        {
            body.Children.Add(held);
        }

        var whole = new PropertyRow(name, body, () =>
        {
            var now = Now();
            var shown = Math.Min(now.Count, MostEntries);
            if (rows.Count != shown)
            {
                rows.Clear();
                entries.Children.Clear();
                for (var i = 0; i < shown; i++)
                {
                    var index = i;
                    var row = For(editor, element, $"{i}", () => Now() is var v && index < v.Count ? v[index] : element.NewValue(), (value, _) => Change(v =>
                    {
                        if (index < v.Count)
                        {
                            v[index] = value;
                        }
                    }), depth + 1).Compact();
                    var line = new DockPanel();
                    var remove = ShellTheme.IconButton(Icons.X, "Remove this entry", () => Change(v =>
                    {
                        if (index < v.Count)
                        {
                            v.RemoveAt(index);
                        }
                    }), 22);
                    DockPanel.SetDock(remove, Dock.Right);
                    line.Children.AddRange([held.Grip(index, line), remove, row]);
                    rows.Add(row);
                    entries.Children.Add(line);
                }
            }

            count.Text = $"{now.Count}{(now.Count > shown ? $" (the first {shown} shown)" : "")}{(differs?.Invoke(0) == true ? $"  {PropertyEditors.Various} not the same on all" : "")}";
            ToolTip.SetTip(count, differs?.Invoke(0) == true ? "The other selected objects have other entries and keep them: a change here is only for the one shown." : null);
            foreach (var row in rows)
            {
                row.Refresh();
            }
        });
        held.Margin = new Avalonia.Thickness(wide ? 12 : 0, 0, 0, 0);
        return wide ? whole.Below(held) : whole;
    }

    private const int MostEntries = 200;

    private static double[] Many(object? value) => [.. MemberChanges.Numbers(value).Select(n => (double)n)];

    private static string Describe(object? value) => value switch
    {
        null => "none",
        System.Collections.ICollection items => $"{items.Count} items",
        _ => value.ToString() ?? "",
    };
}

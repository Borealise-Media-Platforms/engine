// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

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
    public static PropertyRow For(EditorApp editor, Component component, InspectableMember member, Action<object?> set) =>
        For(editor, member, member.DisplayName, () => member.GetValue(component), set);

    private static PropertyRow For(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?> set)
    {
        ArgumentNullException.ThrowIfNull(editor);
        object? Get() => get();
        return member.Kind switch
        {
            MemberKind.Float => PropertyEditors.Number(name, () => (float)Get()!, v => set((float)v), 0.05),
            MemberKind.Int => PropertyEditors.Number(name, () => (int)Get()!, v => set((int)Math.Clamp(v, int.MinValue, int.MaxValue)), 1, integer: true),
            MemberKind.Bool => PropertyEditors.Switch(name, () => (bool)Get()!, v => set(v)),
            MemberKind.String => PropertyEditors.Text(name, () => (string?)Get() ?? "", v => set(v)),
            MemberKind.AssetPath => PropertyEditors.Text(name, () => (string?)Get() ?? "", v => set(v.Length == 0 ? null : v)),
            MemberKind.Vector2 => PropertyEditors.Vector(name, 2, () => Two((Vector2)Get()!), v => set(new Vector2((float)v[0], (float)v[1])), 0.05),
            MemberKind.Vector3 => PropertyEditors.Vector(name, 3, () => Three((Vector3)Get()!), v => set(new Vector3((float)v[0], (float)v[1], (float)v[2])), 0.05),
            MemberKind.Rect => PropertyEditors.Vector(name, 4, () => Four((Rect)Get()!), v => set(new Rect((float)v[0], (float)v[1], (float)v[2], (float)v[3])), 1, ["X", "Y", "W", "H"]),
            MemberKind.List => List(editor, member, name, Get, set),
            MemberKind.Color => PropertyEditors.Color(name, () => (Mathematics.Color)Get()!, v => set(v)),
            MemberKind.Enum => PropertyEditors.Choice(name, Enum.GetNames(member.Type), () => Get()?.ToString() ?? "", v => set(Enum.Parse(member.Type, v))),
            MemberKind.GameObjectReference or MemberKind.ComponentReference or MemberKind.AssetReference =>
                PropertyEditors.Pick(name, () => editor.ShellReferenceChoices(member), () => editor.ShellDescribe(Get()), set),
            _ => PropertyEditors.ReadOnly(name, () => Describe(Get()), "Not editable in Properties yet"),
        };
    }

    /// <summary>A list: its entries under each other with a cross each, and a plus. Every change sets a new list, so undo and other objects never share one.</summary>
    private static PropertyRow List(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?> set)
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
        body.Children.AddRange([head, entries]);
        return new PropertyRow(name, body, () =>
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
                    var row = For(editor, element, $"{i}", () => Now() is var v && index < v.Count ? v[index] : element.NewValue(), value => Change(v =>
                    {
                        if (index < v.Count)
                        {
                            v[index] = value;
                        }
                    })).Compact();
                    var line = new DockPanel();
                    var remove = ShellTheme.IconButton(Icons.X, "Remove this entry", () => Change(v =>
                    {
                        if (index < v.Count)
                        {
                            v.RemoveAt(index);
                        }
                    }), 22);
                    DockPanel.SetDock(remove, Dock.Right);
                    line.Children.AddRange([remove, row]);
                    rows.Add(row);
                    entries.Children.Add(line);
                }
            }

            count.Text = now.Count > shown ? $"{now.Count} (the first {shown} shown)" : $"{now.Count}";
            foreach (var row in rows)
            {
                row.Refresh();
            }
        });
    }

    private const int MostEntries = 200;

    private static double[] Four(Rect r) => [r.X, r.Y, r.Width, r.Height];

    private static double[] Two(Vector2 v) => [v.X, v.Y];

    private static double[] Three(Vector3 v) => [v.X, v.Y, v.Z];

    private static string Describe(object? value) => value switch
    {
        null => "none",
        System.Collections.ICollection items => $"{items.Count} items",
        _ => value.ToString() ?? "",
    };
}

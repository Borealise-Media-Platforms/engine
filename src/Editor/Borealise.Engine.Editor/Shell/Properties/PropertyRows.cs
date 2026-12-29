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

    public static PropertyRow For(EditorApp editor, Component component, InspectableMember member, Action<object?> set) =>
        About(editor, member, For(editor, member, member.DisplayName, () => component.IsDestroyed ? member.NewValue() : member.GetValue(component), set));

    private static PropertyRow About(EditorApp editor, InspectableMember member, PropertyRow row) =>
        row.About(() => MemberDocs.Of(member, () => ScriptSources.Files(editor.ShellContext.Session.Project).Select(File.ReadAllText)));

    private static PropertyRow For(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?> set, int depth = 0)
    {
        ArgumentNullException.ThrowIfNull(editor);
        object? Get() => get();
        return member.Kind switch
        {
            MemberKind.Float => PropertyEditors.Number(name, () => (float)Get()!, v => set((float)v), 0.05),
            MemberKind.Int => PropertyEditors.Number(name, () => (int)Get()!, v => set((int)Math.Clamp(v, int.MinValue, int.MaxValue)), 1, integer: true),
            MemberKind.Bool => PropertyEditors.Switch(name, () => (bool)Get()!, v => set(v)),
            MemberKind.String => PropertyEditors.Text(name, () => (string?)Get() ?? "", v => set(v)),
            MemberKind.AssetPath => Assets.AssetField.PathRow(editor, name, Assets.AssetWish.For(member), () => (string?)Get(), set),
            MemberKind.Vector2 => PropertyEditors.Vector(name, 2, () => Two((Vector2)Get()!), v => set(new Vector2((float)v[0], (float)v[1])), 0.05),
            MemberKind.Vector3 => PropertyEditors.Vector(name, 3, () => Three((Vector3)Get()!), v => set(new Vector3((float)v[0], (float)v[1], (float)v[2])), 0.05),
            MemberKind.Rect => PropertyEditors.Vector(name, 4, () => Four((Rect)Get()!), v => set(new Rect((float)v[0], (float)v[1], (float)v[2], (float)v[3])), 1, ["X", "Y", "W", "H"]),
            MemberKind.Number => PropertyEditors.Number(name, () => Convert.ToDouble(Get(), System.Globalization.CultureInfo.InvariantCulture), v => Convertible(v, member.Type, set), 1),
            MemberKind.Object when depth < Deepest => Nested(editor, member, name, Get, set, depth),
            MemberKind.List => List(editor, member, name, Get, set, depth),
            MemberKind.Color => PropertyEditors.Color(name, () => (Mathematics.Color)Get()!, v => set(v)),
            MemberKind.Enum => PropertyEditors.Choice(name, Enum.GetNames(member.Type), () => Get()?.ToString() ?? "", v => set(Enum.Parse(member.Type, v))),
            MemberKind.AssetReference => Assets.AssetField.Row(editor, name, Assets.AssetWish.For(member), () => Get() is AssetRef asset ? asset : AssetRef.None, v => set(v)),
            MemberKind.GameObjectReference or MemberKind.ComponentReference =>
                PropertyEditors.Pick(name, () => editor.ShellReferenceChoices(member), () => editor.ShellDescribe(Get()), set, o => MemberInspector.ResolveReference(member, o)),
            _ => PropertyEditors.ReadOnly(name, () => Describe(Get()), "Not editable in Properties yet"),
        };
    }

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
    private static PropertyRow Nested(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?> set, int depth)
    {
        var (rows, body) = (new List<PropertyRow>(), new StackPanel { Margin = new Avalonia.Thickness(12, 0, 0, 0), IsVisible = false });
        var fold = new Button { FontSize = 12, MinHeight = 22, Padding = new Avalonia.Thickness(6, 0), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left, Background = Avalonia.Media.Brushes.Transparent, Focusable = false };
        var id = $"{member.Owner?.FullName}.{member.Name}.{name}.{depth}";
        fold.Click += (_, _) =>
        {
            if (get() is null)
            {
                set(member.NewValue());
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
                    var row = About(editor, part, For(editor, part, part.DisplayName, () => part.GetValue(get() ?? member.NewValue()!), value =>
                    {
                        if (part.ChangedIn(get() ?? member.NewValue()!, value) is { } changed)
                        {
                            set(changed);
                        }
                    }, depth + 1));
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

    /// <summary>A list: its entries under each other with a cross each, and a plus. Every change sets a new list, so undo and other objects never share one.</summary>
    private static PropertyRow List(EditorApp editor, InspectableMember member, string name, Func<object?> get, Action<object?> set, int depth)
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
        if (!wide)
        {
            body.Children.Add(entries);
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
                    var row = For(editor, element, $"{i}", () => Now() is var v && index < v.Count ? v[index] : element.NewValue(), value => Change(v =>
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
        entries.Margin = new Avalonia.Thickness(wide ? 12 : 0, 0, 0, 0);
        return wide ? whole.Below(entries) : whole;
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

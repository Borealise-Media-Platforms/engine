// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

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
    public static PropertyRow For(EditorApp editor, Component component, InspectableMember member, Action<object?> set)
    {
        ArgumentNullException.ThrowIfNull(editor);
        var name = member.DisplayName;
        object? Get() => member.GetValue(component);
        return member.Kind switch
        {
            MemberKind.Float => PropertyEditors.Number(name, () => (float)Get()!, v => set((float)v), 0.05),
            MemberKind.Int => PropertyEditors.Number(name, () => (int)Get()!, v => set((int)Math.Clamp(v, int.MinValue, int.MaxValue)), 1, integer: true),
            MemberKind.Bool => PropertyEditors.Switch(name, () => (bool)Get()!, v => set(v)),
            MemberKind.String => PropertyEditors.Text(name, () => (string?)Get() ?? "", v => set(v)),
            MemberKind.AssetPath => PropertyEditors.Text(name, () => (string?)Get() ?? "", v => set(v.Length == 0 ? null : v)),
            MemberKind.Vector2 => PropertyEditors.Vector(name, 2, () => Two((Vector2)Get()!), v => set(new Vector2((float)v[0], (float)v[1])), 0.05),
            MemberKind.Vector3 => PropertyEditors.Vector(name, 3, () => Three((Vector3)Get()!), v => set(new Vector3((float)v[0], (float)v[1], (float)v[2])), 0.05),
            MemberKind.Color => PropertyEditors.Color(name, () => (Mathematics.Color)Get()!, v => set(v)),
            MemberKind.Enum => PropertyEditors.Choice(name, Enum.GetNames(member.Type), () => Get()?.ToString() ?? "", v => set(Enum.Parse(member.Type, v))),
            MemberKind.GameObjectReference or MemberKind.ComponentReference or MemberKind.AssetReference =>
                PropertyEditors.Pick(name, () => editor.ShellReferenceChoices(member), () => editor.ShellDescribe(Get()), set),
            _ => PropertyEditors.ReadOnly(name, () => Describe(Get()), "Not editable in Properties yet"),
        };
    }

    private static double[] Two(Vector2 v) => [v.X, v.Y];

    private static double[] Three(Vector3 v) => [v.X, v.Y, v.Z];

    private static string Describe(object? value) => value switch
    {
        null => "none",
        System.Collections.ICollection items => $"{items.Count} items",
        _ => value.ToString() ?? "",
    };
}

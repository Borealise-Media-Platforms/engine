// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// One change for several selected objects: each gets what was changed on the one shown and keeps the rest of its own. Setting X of a vector
/// leaves everybody's Y, one setting inside another leaves its neighbours.
/// </summary>
public static class MemberChanges
{
    private const int Deepest = 6; // a class that holds itself ends somewhere

    /// <summary>What an object with <paramref name="own"/> gets when the shown one went from <paramref name="before"/> to <paramref name="after"/>.</summary>
    /// <returns>False when it keeps what it has: a list goes only to objects whose list was the same.</returns>
    public static bool For(InspectableMember member, object? before, object? after, object? own, out object? value) => For(member, before, after, own, "", out value);

    /// <summary>The same when it is known which part was given: every object gets it, also when the shown one had that value already.</summary>
    /// <param name="touched">The number of a vector ("0" is X), the name of a setting inside, or both ("Offset.1"); empty for the whole.</param>
    /// <param name="value">What it gets.</param>
    /// <returns>False when it keeps what it has.</returns>
    public static bool For(InspectableMember member, object? before, object? after, object? own, string touched, out object? value)
    {
        ArgumentNullException.ThrowIfNull(touched);
        ArgumentNullException.ThrowIfNull(member);
        value = own;
        switch (member.Kind)
        {
            case MemberKind.List:
                if (!Same(member, before, own))
                {
                    return false;
                }

                value = CopyOf(member, after);
                return true;
            case MemberKind.Object when touched.Length > 0 && after is not null && own is not null:
                var dot = touched.IndexOf('.', StringComparison.Ordinal);
                var name = dot < 0 ? touched : touched[..dot];
                if (member.Parts.FirstOrDefault(p => p.Name == name) is { } inside
                    && For(inside, before is null ? null : inside.GetValue(before), inside.GetValue(after), inside.GetValue(own), dot < 0 ? "" : touched[(dot + 1)..], out var given)
                    && inside.ChangedIn(own, given) is { } with)
                {
                    value = with;
                    return true;
                }

                return false;
            case MemberKind.Object when before is not null && after is not null && own is not null:
                foreach (var part in member.Parts)
                {
                    var (was, now) = (part.GetValue(before), part.GetValue(after));
                    if (!Same(part, was, now) && For(part, was, now, part.GetValue(value!), out var changed) && part.ChangedIn(value!, changed) is { } next)
                    {
                        value = next;
                    }
                }

                return true;
            case MemberKind.Object:
                value = CopyOf(member, after);
                return true;
            case MemberKind.Vector2 or MemberKind.Vector3 or MemberKind.Vector4 or MemberKind.Rect:
                var (from, to, mine) = (Numbers(before), Numbers(after), Numbers(own));
                for (var i = 0; i < mine.Length; i++)
                {
                    mine[i] = from[i].Equals(to[i]) && touched != Name(i) ? mine[i] : to[i];
                }

                value = member.Kind switch
                {
                    MemberKind.Vector2 => new Mathematics.Vector2(mine[0], mine[1]),
                    MemberKind.Vector3 => new Mathematics.Vector3(mine[0], mine[1], mine[2]),
                    MemberKind.Vector4 => new Mathematics.Vector4(mine[0], mine[1], mine[2], mine[3]),
                    _ => new Mathematics.Rect(mine[0], mine[1], mine[2], mine[3]),
                };
                return true;
            default:
                value = after;
                return true;
        }
    }

    private static string Name(int axis) => axis.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Whether two values of a member are the same to the eye: settings and lists by what is in them.</summary>
    public static bool Same(InspectableMember member, object? a, object? b)
    {
        ArgumentNullException.ThrowIfNull(member);
        return Same(member, a, b, 0);
    }

    private static bool Same(InspectableMember member, object? a, object? b, int depth)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        return member.Kind switch
        {
            MemberKind.String or MemberKind.AssetPath => (a as string ?? "") == (b as string ?? ""),
            MemberKind.Object when a is not null && b is not null && depth < Deepest => member.Parts.All(p => Same(p, p.GetValue(a), p.GetValue(b), depth + 1)),
            MemberKind.List when a is System.Collections.IList x && b is System.Collections.IList y =>
                x.Count == y.Count && Enumerable.Range(0, x.Count).All(i => Same(member.Element!, x[i], y[i], depth + 1)),
            _ => Equals(a, b),
        };
    }

    /// <summary>The numbers a vector or a rectangle is made of; empty for anything else.</summary>
    public static float[] Numbers(object? value) => value switch
    {
        Mathematics.Vector2 v => [v.X, v.Y],
        Mathematics.Vector3 v => [v.X, v.Y, v.Z],
        Mathematics.Vector4 v => [v.X, v.Y, v.Z, v.W],
        Mathematics.Rect r => [r.X, r.Y, r.Width, r.Height],
        _ => [],
    };

    /// <summary>The same value for another object: settings and lists are its own from then on.</summary>
    private static object? CopyOf(InspectableMember member, object? value, int depth = 0)
    {
        switch (member.Kind)
        {
            case MemberKind.List when value is System.Collections.IList list:
                return member.NewList([.. list.Cast<object?>().Select(v => CopyOf(member.Element!, v, depth + 1))]);
            case MemberKind.Object when value is not null && depth < Deepest:
                var copy = value;
                foreach (var part in member.Parts)
                {
                    copy = part.ChangedIn(copy, CopyOf(part, part.GetValue(copy), depth + 1)) ?? copy;
                }

                return copy;
            default:
                return value;
        }
    }
}

/// <summary>Editing a list by its entries.</summary>
public static class ListEdits
{
    /// <summary>Takes the entry at <paramref name="from"/> out and puts it in at <paramref name="to"/>, counted before it was taken out (the count: at the end). False when it stays where it is.</summary>
    public static bool Move<T>(IList<T> list, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (from < 0 || from >= list.Count || to < 0 || to > list.Count || to == from || to == from + 1)
        {
            return false;
        }

        var entry = list[from];
        list.RemoveAt(from);
        list.Insert(to > from ? to - 1 : to, entry);
        return true;
    }
}

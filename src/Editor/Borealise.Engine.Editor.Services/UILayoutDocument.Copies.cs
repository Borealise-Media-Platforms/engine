// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Services;

/// <summary>Elements that were copied, each with everything in it, as layouts are saved: they can go into another layout and outlive this one.</summary>
/// <param name="Parts">What was copied, and where it was seen.</param>
public sealed record UIClip(IReadOnlyList<(string Json, Rect Bounds)> Parts);

/// <summary>Copying elements within a layout and between layouts.</summary>
public sealed partial class UILayoutDocument
{
    private const float Aside = 16f;

    /// <summary>What is selected, for <see cref="Paste"/>; null when there is nothing but the root.</summary>
    public UIClip? Copy() => SelectedParts is { Count: > 0 } parts ? new UIClip([.. parts.Select(e => (UILayoutSerializer.Save(e, AssetOf), e.Bounds))]) : null;

    public UIClip? Cut()
    {
        var clip = Copy();
        if (clip is not null)
        {
            Delete();
        }

        return clip;
    }

    /// <summary>Puts copies beside the selected element, or into it, and selects them. In the root without a selection.</summary>
    /// <param name="inside">Into the selected element, or what holds it when it cannot hold others.</param>
    public IReadOnlyList<UIElement> Paste(UIClip clip, bool inside = false)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var beside = !inside && Selected is { Parent: not null } selected && selected != Root ? selected : null;
        var holder = beside is not null ? beside.Parent! : HolderOf(Selected ?? Root);
        var into = beside is null && holder is ScrollView scroll ? scroll.Content : holder;
        var after = beside is null ? into.Children.Count : Selection.Where(e => e.Parent == into).Max(e => IndexIn(into, e)) + 1;
        var added = Insert(clip, into, after);
        foreach (var element in added.Where(UIPlacement.IsFree))
        {
            StepAside(element);
        }

        return added;
    }

    /// <summary>Puts copies with their middle at a point of the preview, into what is there to hold them.</summary>
    public IReadOnlyList<UIElement> PasteAt(UIClip clip, Vector2 point)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var holder = HolderAt(point);
        var into = holder is ScrollView scroll ? scroll.Content : holder;
        var added = Insert(clip, into, into.Children.Count);
        if (into.Layout == LayoutMode.Absolute && clip.Parts.Count > 0)
        {
            var (left, top) = (clip.Parts.Min(p => p.Bounds.X), clip.Parts.Min(p => p.Bounds.Y));
            var (right, bottom) = (clip.Parts.Max(p => p.Bounds.X + p.Bounds.Width), clip.Parts.Max(p => p.Bounds.Y + p.Bounds.Height));
            for (var i = 0; i < added.Count; i++)
            {
                var was = clip.Parts[i].Bounds;
                added[i].Pivot = new Vector2(0.5f, 0.5f);
                MiddleAt(added[i], new Vector2(point.X + was.X + (was.Width / 2f) - ((left + right) / 2f), point.Y + was.Y + (was.Height / 2f) - ((top + bottom) / 2f)));
            }
        }

        return added;
    }

    /// <summary>Copies the selected elements (with their children), each right after itself, and selects the copies. Null when only the root is selected.</summary>
    public UIElement? Duplicate()
    {
        List<UIElement> copies = [];
        foreach (var original in SelectedParts)
        {
            var parent = original.Parent!;
            var copy = Load(UILayoutSerializer.Save(original, AssetOf));
            GiveNames(copy);
            parent.InsertChild(IndexIn(parent, original) + 1, copy);
            copies.Add(copy);
        }

        if (copies.Count == 0)
        {
            return null;
        }

        Select(copies);
        return copies[0];
    }

    private List<UIElement> Insert(UIClip clip, UIElement into, int index)
    {
        List<UIElement> added = [];
        foreach (var (json, _) in clip.Parts)
        {
            var element = Load(json);
            GiveNames(element);
            into.InsertChild(index + added.Count, element);
            added.Add(element);
        }

        Select(added);
        return added;
    }

    /// <summary>A copy right on top of what it was copied from looks as if nothing happened.</summary>
    private static void StepAside(UIElement element)
    {
        bool Covered() => element.Parent!.Children.Any(o => o != element && o.GetType() == element.GetType() && o.Left == element.Left && o.Top == element.Top && o.Anchor == element.Anchor && o.Pivot == element.Pivot);
        static bool Fixed(UIUnit unit) => unit.Kind != UIUnitKind.Percent;
        while (element.Right.IsAuto && element.Bottom.IsAuto && Fixed(element.Left) && Fixed(element.Top) && Fixed(element.Width) && Fixed(element.Height) && Covered()) // what fills its parent has nowhere to go
        {
            (element.Left, element.Top) = (UIUnit.Pixels(element.Left.Value + Aside), UIUnit.Pixels(element.Top.Value + Aside));
        }
    }

    /// <summary>Scripts look elements up by their names, so a copy whose name is taken gets the next free one: Play, Play2, Play3.</summary>
    private void GiveNames(UIElement added)
    {
        var used = Root.Descendants().Select(e => e.Name).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        foreach (var element in added.Descendants().Where(e => e.Name.Length > 0))
        {
            if (!used.Add(element.Name))
            {
                element.Name = Free(element.Name, used);
                used.Add(element.Name);
            }
        }
    }

    private static string Free(string name, HashSet<string> used)
    {
        var stem = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        stem = stem.Length == 0 ? name + "_" : stem;
        var next = int.TryParse(name[Math.Min(stem.Length, name.Length)..], System.Globalization.CultureInfo.InvariantCulture, out var number) && number < int.MaxValue ? number + 1 : 2;
        while (used.Contains($"{stem}{next}"))
        {
            next++;
        }

        return $"{stem}{next}";
    }

    private AssetRef? AssetOf(Font font) => _fontRefs.TryGetValue(font, out var asset) ? asset : null;
}

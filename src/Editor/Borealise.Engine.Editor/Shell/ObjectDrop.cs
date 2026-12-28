// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// Controls that take an object dragged from Structure. The drag is the tree's own (the pointer stays captured there), so the
/// control under it is looked for by its place in the window.
/// </summary>
internal static class ObjectDrop
{
    /// <summary>What the control does with an object; false when it cannot use it (then it is not lit either).</summary>
    public static readonly AttachedProperty<Func<GameObject, bool, bool>?> TargetProperty = AvaloniaProperty.RegisterAttached<Control, Func<GameObject, bool, bool>?>("Target", typeof(ObjectDrop));

    private static Control? _lit;

    /// <param name="accepts">Whether it can take the object.</param>
    /// <param name="take">Takes it.</param>
    public static void Allow(Control control, Func<GameObject, bool> accepts, Action<GameObject> take) => control.SetValue(TargetProperty, (dropped, now) =>
    {
        if (!accepts(dropped))
        {
            return false;
        }

        if (now)
        {
            take(dropped);
        }

        return true;
    });

    /// <summary>Lights the control under the pointer that can take the object; false when there is none.</summary>
    public static bool Over(PointerEventArgs e, Visual from, GameObject dragged) => Find(e, from, dragged, drop: false);

    /// <summary>Gives the object to the control under the pointer; false when there is none.</summary>
    public static bool Drop(PointerEventArgs e, Visual from, GameObject dragged) => Find(e, from, dragged, drop: true);

    public static void Unlight()
    {
        if (_lit is { } lit)
        {
            (_lit, lit.Opacity) = (null, 1);
        }
    }

    private static bool Find(PointerEventArgs e, Visual from, GameObject dragged, bool drop)
    {
        Unlight();
        if (TopLevel.GetTopLevel(from) is not { } window || window.InputHitTest(e.GetPosition(window)) is not Visual hit)
        {
            return false;
        }

        var target = hit.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => c.GetValue(TargetProperty) is not null);
        if (target?.GetValue(TargetProperty)?.Invoke(dragged, drop) != true)
        {
            return false;
        }

        if (!drop)
        {
            (_lit, target.Opacity) = (target, 0.55);
        }

        return true;
    }
}

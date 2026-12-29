// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>A field that takes a file dragged from the Project panel.</summary>
internal interface IAssetTarget
{
    /// <summary>Why it cannot take the file; null: it can.</summary>
    string? Refuses(ProjectEntry file);

    void Take(ProjectEntry file);

    /// <summary>A file is over it: it shows that it takes it, or why not.</summary>
    void Light(string? refusal);

    void Unlight();

    /// <summary>Where the file is on the screen, told before the others: for a target that is more than one place.</summary>
    void At(PixelPoint screen)
    {
    }
}

/// <summary>
/// Finds the field under a file being dragged. The drag is the panel's own (the pointer stays captured there), so the field is looked for by
/// its place, in the editor's other windows too.
/// </summary>
internal static class AssetDrop
{
    private static IAssetTarget? _lit;

    /// <summary>Lights the field under the pointer. Null: there is none; else whether it takes the file.</summary>
    public static bool? Over(PointerEventArgs e, Visual from, ProjectEntry file)
    {
        var target = Find(e, from);
        if (!ReferenceEquals(target, _lit))
        {
            Unlight();
        }

        if (target is null)
        {
            return null;
        }

        target.At(from.PointToScreen(e.GetPosition(from)));
        var refusal = target.Refuses(file);
        target.Light(refusal);
        _lit = target;
        return refusal is null;
    }

    /// <summary>Gives the file to the field under the pointer; false when there is no field, true also when it refused.</summary>
    public static bool Drop(PointerEventArgs e, Visual from, ProjectEntry file)
    {
        Unlight();
        if (Find(e, from) is not { } target)
        {
            return false;
        }

        target.At(from.PointToScreen(e.GetPosition(from)));
        if (target.Refuses(file) is null)
        {
            target.Take(file);
        }

        return true;
    }

    public static void Unlight()
    {
        _lit?.Unlight();
        _lit = null;
    }

    private static IAssetTarget? Find(PointerEventArgs e, Visual from)
    {
        if (TopLevel.GetTopLevel(from) is not Window own)
        {
            return null;
        }

        var screen = from.PointToScreen(e.GetPosition(from));
        var others = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.Where(w => w != own && w.IsVisible && w.WindowState != WindowState.Minimized).ToList() ?? [];
        foreach (var window in others.Where(w => w.Owner == own).Append(own).Concat(others.Where(w => w.Owner != own))) // its dialogs are always over it
        {
            var at = window.PointToClient(screen);
            if (!new Rect(window.ClientSize).Contains(at))
            {
                continue;
            }

            if ((window.InputHitTest(at) as Visual)?.GetSelfAndVisualAncestors().OfType<IAssetTarget>().FirstOrDefault() is { } target)
            {
                return target;
            }

            if (window.Owner == own)
            {
                return null; // it covers what is under it
            }
        }

        return null;
    }
}

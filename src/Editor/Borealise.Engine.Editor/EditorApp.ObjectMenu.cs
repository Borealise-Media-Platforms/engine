// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.CompilerServices;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor;

/// <summary>
/// The menu on objects: one list for the Scene view, the Structure and the GameObject menu, so the same thing is called the
/// same and stands in the same place everywhere.
/// </summary>
internal sealed partial class EditorApp
{
    /// <summary>Opens Add Component in Properties for the selection.</summary>
    internal Action? ShellAddComponent { get; set; }

    /// <summary>The Scene view's menu at <paramref name="mouse"/> (view pixels); an object there is selected first.</summary>
    internal IReadOnlyList<MenuEntry> ShellSceneEntries(Vector2 mouse)
    {
        var objects = _sceneView.ActOn(mouse);
        var place = _sceneView.PlaceAt(mouse);
        var under = _sceneView.Under(mouse);
        var paste = new MenuEntry("Paste here", "Ctrl+V", () => _context.PasteAt(place), _context.CanPaste);
        List<MenuEntry> entries = [];
        if (under.Count > 1)
        {
            entries.Add(MenuEntry.Submenu("Select", [.. under.Select(o => new MenuEntry(Name(o), Action: () => _context.Session.Selection.Select(o), Checked: objects.Contains(o)))]));
            entries.Add(MenuEntry.Separator);
        }

        if (objects.Count > 0)
        {
            entries.AddRange(ShellObjectEntries(objects, paste));
            return entries;
        }

        entries.AddRange([
            MenuEntry.Submenu("Create here", At(_hierarchy.CreateEntries(null), place)),
            paste,
            MenuEntry.Separator,
            new("Select All", "Ctrl+A", _context.SelectAll),
        ]);
        if (_context.Visibility.HiddenCount > 0)
        {
            entries.Add(new("Show hidden objects", Action: _context.Visibility.ShowAll));
        }

        return entries;

        string Name(GameObject o) => o.Name + (o.IsGroup ? "  (group)" : "") + (_context.Visibility.IsPickable(o) ? "" : "  (locked)");
    }

    /// <summary>What can be done with <paramref name="objects"/>, the selection. <paramref name="paste"/>: where pasting goes in this place.</summary>
    internal IReadOnlyList<MenuEntry> ShellObjectEntries(IReadOnlyList<GameObject> objects, MenuEntry paste)
    {
        var one = objects.Count == 1 ? objects[0] : null;
        List<MenuEntry> entries =
        [
            .. ArrangeEntries(objects),
            MenuEntry.Separator,
            new("Cut", "Ctrl+X", () =>
            {
                _context.Copy(objects);
                _context.Delete(objects);
            }),
            new("Copy", "Ctrl+C", () => _context.Copy(objects)),
            paste,
            new("Duplicate", "Ctrl+D", () => _context.Duplicate(objects)),
            MenuEntry.Separator,
            new("Add Component...", Action: () => ShellAddComponent?.Invoke()),
        ];
        if (!_context.Is3D && _sceneView.HasColliders)
        {
            entries.Add(new("Edit collider shape", Action: () => _sceneView.EditsColliders = !_sceneView.EditsColliders, Checked: _sceneView.EditsColliders));
        }

        if (one is not null)
        {
            if (!one.Prefab.IsNone)
            {
                var prefab = one.Prefab.Guid;
                entries.Add(new("Open the prefab", Action: () => _context.OpenPrefabRequest = prefab, Enabled: !_context.PlayMode.IsPlaying));
                entries.Add(new("Make a variant of the prefab", Action: () =>
                {
                    new Panels.ProjectActions(_context).CreatePrefab(one, "Prefabs", variant: true);
                    _context.Session.Selection.Select(one);
                }, Enabled: !_context.PlayMode.IsPlaying));
            }

            entries.Add(new(one.Prefab.IsNone ? "Make a prefab" : "Make a new prefab", Action: () =>
            {
                new Panels.ProjectActions(_context).CreatePrefab(one, "Prefabs");
                _context.Session.Selection.Select(one);
            }));
        }

        entries.AddRange([
            MenuEntry.Separator,
            new("Hidden in the Scene view", Action: () => Flip(_context.Visibility.IsHiddenSelf, _context.Visibility.Toggle), Checked: objects.All(_context.Visibility.IsHiddenSelf)),
            new("Locked", Action: () => Flip(_context.Visibility.IsLockedSelf, _context.Visibility.ToggleLock), Checked: objects.All(_context.Visibility.IsLockedSelf)),
            MenuEntry.Separator,
            new("Rename", "F2", () => _context.RenameRequest?.Invoke()),
            new("Delete", "Del", () => _context.Delete(objects)),
        ]);
        return entries;

        void Flip(Func<GameObject, bool> isOn, Action<GameObject> flip)
        {
            var on = objects.All(isOn);
            foreach (var each in objects.Where(o => isOn(o) == on))
            {
                flip(each);
            }
        }
    }

    /// <summary>Grouping, and in 2D the drawing order and lining up.</summary>
    private List<MenuEntry> ArrangeEntries(IReadOnlyList<GameObject> objects)
    {
        List<MenuEntry> entries =
        [
            new("Group", "Ctrl+G", () => _context.Group(objects), objects.Count > 0),
            new("Ungroup", "Ctrl+Shift+G", () => _context.Ungroup(objects), objects.Any(o => o.IsGroup)),
        ];
        if (!_context.Is3D)
        {
            entries.AddRange(FlatEntries(objects));
        }

        return entries;
    }

    [MethodImpl(MethodImplOptions.NoInlining)] // world.2d's types are compiled only in 2D projects
    private MenuEntry[] FlatEntries(IReadOnlyList<GameObject> objects)
    {
        var draws = objects.Any(DrawOrder.Draws);
        var top = GroupDrag.TopLevel(objects).Count;
        MenuEntry Order(string label, string shortcut, OrderStep step) => new(label, shortcut, () => _context.Order(objects, step), draws);
        MenuEntry Align(string label, AlignTo to) => new(label, Action: () => _context.Align(objects, to));
        return
        [
            MenuEntry.Submenu("Order",
            [
                Order("Bring to Front", "Ctrl+Shift+PageUp", OrderStep.Front),
                Order("Bring Forward", "Ctrl+PageUp", OrderStep.Forward),
                Order("Send Backward", "Ctrl+PageDown", OrderStep.Backward),
                Order("Send to Back", "Ctrl+Shift+PageDown", OrderStep.Back),
            ], draws),
            MenuEntry.Submenu("Align",
            [
                Align("Left", AlignTo.Left),
                Align("Center", AlignTo.Center),
                Align("Right", AlignTo.Right),
                MenuEntry.Separator,
                Align("Top", AlignTo.Top),
                Align("Middle", AlignTo.Middle),
                Align("Bottom", AlignTo.Bottom),
                MenuEntry.Separator,
                new("Distribute horizontally", Action: () => _context.Distribute(objects, vertically: false), Enabled: top > 2),
                new("Distribute vertically", Action: () => _context.Distribute(objects, vertically: true), Enabled: top > 2),
            ], top > 1),
        ];
    }

    /// <summary>The align menu of the Scene bar, for the selection as it is when it opens.</summary>
    internal IReadOnlyList<MenuEntry> ShellArrangeEntries() => ArrangeEntries(_context.SelectedAll);

    /// <summary>The same Create entries, with what they make put at <paramref name="place"/> in the same undo step.</summary>
    private IReadOnlyList<MenuEntry> At(IReadOnlyList<MenuEntry> entries, Vector3 place) =>
        [.. entries.Select(e => e.Children is { } children ? e with { Children = At(children, place) } : e.Action is not { } make ? e : e with
        {
            Action = () =>
            {
                var before = _context.Selected;
                make();
                if (_context.Selected is { } made && made != before)
                {
                    made.Transform.Position = _context.Is3D ? place : new Vector3(place.X, place.Y, made.Transform.Position.Z);
                }
            },
        })];
}

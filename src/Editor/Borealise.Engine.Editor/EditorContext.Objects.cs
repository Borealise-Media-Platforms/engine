// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor;

/// <summary>What the menus and shortcuts do with the selected objects: grouping, names, order, lining up. Each is one undo step.</summary>
internal sealed partial class EditorContext
{
    private Guid? _justGrouped; // its name, typed right away, belongs to the step that made it

    /// <summary>Asks for a new name of the selected object (the shell puts the keyboard in Properties' name field).</summary>
    public Action? RenameRequest { get; set; }

    public bool Is3D => Session.Project.Profile == Modules.ProjectProfile.ThreeD;

    /// <summary>Puts the objects in a new group, selects it and asks for its name.</summary>
    public void Group(IReadOnlyList<GameObject> objects)
    {
        var top = GroupDrag.TopLevel(objects);
        if (top.Count == 0 || ObjectGroups.Group(top, MiddleOf(top)) is not { } group)
        {
            return;
        }

        Session.Selection.Select(group);
        Changed("Group");
        _justGrouped = group.Id;
        RenameRequest?.Invoke();
    }

    /// <summary>Dissolves the groups among the objects and selects their parts.</summary>
    public void Ungroup(IReadOnlyList<GameObject> objects)
    {
        var left = new List<GameObject>();
        var changed = false;
        foreach (var gameObject in objects)
        {
            if (!gameObject.IsGroup)
            {
                left.Add(gameObject);
                continue;
            }

            if (!gameObject.Prefab.IsNone)
            {
                EditorLog.Warning(Logger, $"'{gameObject.Name}' is a copy of a prefab. Press Unlink in its Properties first, then ungroup it.");
                left.Add(gameObject);
                continue;
            }

            var (parts, bent) = ObjectGroups.Ungroup(gameObject);
            left.AddRange(gameObject.IsDestroyed || parts.Count > 0 ? parts : [gameObject]);
            changed = true;
            if (bent.Count > 0)
            {
                EditorLog.Warning(Logger, $"The group was stretched and turned: {string.Join(", ", bent.Select(b => $"'{b.Name}'"))} cannot keep that slant alone and may look a little different.");
            }
        }

        if (changed)
        {
            Session.Selection.Select(left);
            Changed("Ungroup");
        }
    }

    /// <summary>Names the objects; the name of a group made just before is a part of its making for undo.</summary>
    public void Rename(IReadOnlyList<GameObject> objects, string name)
    {
        var ofGroup = objects is [var only] && only.Id == _justGrouped;
        foreach (var gameObject in objects)
        {
            gameObject.Name = name;
        }

        Changed("Rename");
        if (ofGroup && !PlayMode.IsPlaying)
        {
            Session.History.CommitInto("Group");
        }
    }

    public void Order(IReadOnlyList<GameObject> objects, OrderStep step)
    {
        if (DrawOrder.Move(ActiveScene, objects, step))
        {
            Changed(step switch
            {
                OrderStep.Forward => "Bring Forward",
                OrderStep.Backward => "Send Backward",
                OrderStep.Front => "Bring to Front",
                _ => "Send to Back",
            });
        }
    }

    public void Align(IReadOnlyList<GameObject> objects, AlignTo to)
    {
        if (Arrange.Align(objects, to))
        {
            Changed("Align");
        }
    }

    public void Distribute(IReadOnlyList<GameObject> objects, bool vertically)
    {
        if (Arrange.Distribute(objects, vertically))
        {
            Changed("Distribute");
        }
    }

    /// <summary>Selects everything that shows in the scene and can be clicked, groups as a whole.</summary>
    public void SelectAll()
    {
        var all = ActiveScene.GameObjects.Where(o => o.ActiveInHierarchy && Visibility.IsPickable(o)).ToArray();
        Session.Selection.Select((Is3D ? all : [.. all.Where(o => SceneEditing.OwnRect(o) is not null)]).Select(o => ObjectGroups.Clicked(o, [])));
    }

    /// <summary>Pastes with the middle of what was copied at <paramref name="world"/>.</summary>
    public void PasteAt(Vector3 world)
    {
        if (!CanPaste)
        {
            return;
        }

        Paste();
        var pasted = SelectedAll;
        if (pasted.Count > 0)
        {
            var by = world - MiddleOf(pasted);
            foreach (var one in pasted)
            {
                one.Transform.Position += Is3D ? by : new Vector3(by.X, by.Y, 0f);
            }
        }
    }

    private Vector3 MiddleOf(IReadOnlyList<GameObject> objects) => Is3D ? ObjectGroups.MiddleOf(objects) : SceneEditing.Center(objects);
}

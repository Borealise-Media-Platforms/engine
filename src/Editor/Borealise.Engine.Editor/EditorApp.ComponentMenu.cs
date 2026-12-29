// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor;

/// <summary>A component's menu in Properties, and what is offered for one whose script is gone.</summary>
internal sealed partial class EditorApp
{
    private CopiedComponent? _copiedComponent;

    /// <summary>The depth and the other turns of a Transform show in a 2D project as well.</summary>
    internal bool ShellShows3D { get; private set; }

    internal bool ShellIs2D => _context?.Session.Project.Profile == Modules.ProjectProfile.TwoD;

    /// <summary>With several objects selected everything here but the order and the script goes to the same component of each.</summary>
    internal IReadOnlyList<MenuEntry> ShellComponentEntries(Component component)
    {
        var gameObject = component.GameObject;
        var missing = component is MissingComponent;
        var all = missing ? [component] : ShellSame(component);
        var at = gameObject.Components.ToList().IndexOf(component);
        var alone = _context.SelectedAll.Count == 1 && component is not Transform;
        List<MenuEntry> entries = [];
        if (!missing)
        {
            var copied = _copiedComponent;
            var newType = copied is not null && _context.Session.Registry.TryGetType(copied.TypeId, out var type) && type != typeof(Transform) ? type : null;
            var without = _context.SelectedAll.Where(o => newType is not null && o.Components.All(c => c.GetType() != newType)).ToArray();
            entries.AddRange([
                new("Copy", Action: () => _copiedComponent = ComponentValues.Copy(component)),
                new("Paste values", Action: () => PasteValues(all, copied!, "Paste Values"), Enabled: ComponentValues.Fits(copied, component)),
                new(copied is null || newType is null ? "Paste as new" : $"Paste {copied.Name} as new", Action: () => PasteValues([.. without.Select(o => o.AddComponent(newType!))], copied!, "Paste Component"), Enabled: without.Length > 0),
                MenuEntry.Separator,
            ]);
        }

        if (!missing && _context.PlayMode.CanKeep(gameObject))
        {
            var kept = _context.PlayMode.Kept.IsKept(component);
            entries.AddRange([new("Keep after Stop", Action: () => Keep(all, !kept), Checked: kept), MenuEntry.Separator]);
        }

        if (component is not Transform)
        {
            entries.AddRange([
                new("Move up", Action: () => Move(-1), Enabled: alone && at > 1),
                new("Move down", Action: () => Move(1), Enabled: alone && at < gameObject.Components.Count - 1),
                MenuEntry.Separator,
            ]);
        }

        if (component is Transform && ShellIs2D)
        {
            entries.Add(new("Show 3D values", Action: () => ShellShows3D = !ShellShows3D, Checked: ShellShows3D));
        }

        if (!missing)
        {
            entries.Add(new("Reset to defaults", Action: () => PasteValues(all, ComponentValues.Defaults(component.GetType()), "Reset")));
        }

        if (!missing && Borealise.Engine.Editor.Shell.Properties.ComponentCatalog.GroupOf(component.GetType()) == Borealise.Engine.Editor.Shell.Properties.ComponentCatalog.OwnGroup)
        {
            entries.Add(new("Edit script", Action: () => EditScript(component.GetType())));
        }

        if (component is not Transform)
        {
            entries.Add(new("Remove", Action: () =>
            {
                foreach (var one in all)
                {
                    one.Destroy();
                }

                _context.Changed("Remove Component");
            }));
        }

        return entries;

        void Move(int by)
        {
            if (gameObject.MoveComponent(component, by))
            {
                _context.Changed("Move Component");
            }
        }
    }

    private void PasteValues(IReadOnlyList<Component> to, CopiedComponent copied, string label)
    {
        foreach (var one in to)
        {
            foreach (var problem in ComponentValues.Paste(copied, one))
            {
                EditorLog.Warning(_logger, $"{label} on '{one.GameObject.Name}': {problem.Message}");
            }
        }

        _context.Changed(label, to.Count > 0 ? to[0].GetType() : null);
    }

    private void EditScript(Type type)
    {
        var id = ComponentRegistry.IdOf(type);
        if (ScriptSources.Classes(_context.Session.Project).FirstOrDefault(c => c.Id == id) is { } found)
        {
            EditScript(found.File, found.Line);
        }
        else
        {
            EditorLog.Warning(_logger, $"The file with the class {id} was not found among the project's scripts.");
        }
    }

    /// <summary>Opens a script at a line in the shell's Script Editor.</summary>
    internal void EditScript(string file, int line) => ShellOpenScriptAt?.Invoke(file, line);

    /// <summary>Opens the file a message of the Console is about, in the editor the preferences say.</summary>
    internal void ShellOpenPlace(LogPlace place)
    {
        if (_context.Preferences.OpenScriptsExternally && SyntaxHighlighter.LanguageOf(place.File) is not null)
        {
            _context.OpenExternally(place.File, place.Line);
        }
        else
        {
            EditScript(place.File, place.Line);
        }
    }

    internal Action<string, int>? ShellOpenScriptAt { get; set; }

    /// <summary>The project's types a missing component could be instead, the likeliest first; the engine's after the project's own.</summary>
    internal IReadOnlyList<Type> ShellInsteadOf(MissingComponent missing)
    {
        var present = missing.GameObject.Components.Select(c => c.GetType()).ToHashSet();
        var closest = MissingScripts.Closest(missing.TypeId, missing.Data, ShellComponentTypes.Select(t => t.Value).Where(t => !present.Contains(t)));
        return [.. closest.OrderBy(t => Borealise.Engine.Editor.Shell.Properties.ComponentCatalog.GroupOf(t) != Borealise.Engine.Editor.Shell.Properties.ComponentCatalog.OwnGroup)];
    }

    internal void ShellUseInstead(string typeId, Type type) => Shell(() =>
    {
        if (_context.PlayMode.IsPlaying)
        {
            return;
        }

        var (changed, left) = MissingScripts.Use(_context.Session, typeId, type);
        var done = $"{changed} missing '{typeId}' now {(changed == 1 ? "is" : "are")} {type.Name}, with the values that fit." + (left > 0 ? $" {left} left alone: the object has a {type.Name} already." : "");
        EditorLog.Info(_logger, done);
    });
}

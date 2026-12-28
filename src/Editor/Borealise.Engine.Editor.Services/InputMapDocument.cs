// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.InputActions;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// The project's input actions (<see cref="InputMap.File"/>) in the Input tool: what is changed of them, undo and redo by snapshots, and
/// saving (UI-free). Without a file it starts empty, and the file is made by the first save.
/// </summary>
public sealed class InputMapDocument
{
    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private string _committed;
    private string _saved;

    /// <exception cref="SerializationException">The file is there but holds no input actions.</exception>
    public InputMapDocument(string projectDirectory)
    {
        ArgumentNullException.ThrowIfNull(projectDirectory);
        FullPath = Path.Combine(projectDirectory, InputMap.File);
        var text = File.Exists(FullPath) ? File.ReadAllText(FullPath) : null;
        Map = text is null ? new InputMap() : InputMap.Parse(text, InputMap.File);
        Disk.Took(FullPath, text ?? "");
        _committed = _saved = Map.Serialize();
    }

    public string FullPath { get; }

    /// <summary>What is edited; another object after an undo.</summary>
    public InputMap Map { get; private set; }

    public bool IsDirty => _committed != _saved;

    /// <summary>What <see cref="Save"/> would write, as of the last <see cref="Commit"/>.</summary>
    public string Committed => _committed;

    /// <summary>The file as the editor last saw it.</summary>
    public DiskFile Disk { get; } = new();

    public InputActionDefinition? Find(string? name) => Map.Actions.Find(a => a.Name == name);

    /// <summary>Adds an action; a name that is taken gets a number.</summary>
    public InputActionDefinition Add(string name, InputActionKind kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var free = name;
        for (var i = 2; Find(free) is not null; i++)
        {
            free = $"{name}{i}";
        }

        var action = new InputActionDefinition { Name = free, Kind = kind };
        Map.Actions.Add(action);
        return action;
    }

    /// <summary>False when the name is empty or another action has it.</summary>
    public bool Rename(InputActionDefinition action, string name)
    {
        ArgumentNullException.ThrowIfNull(action);
        name = name?.Trim() ?? "";
        if (name.Length == 0 || (Find(name) is { } other && other != action))
        {
            return false;
        }

        action.Name = name;
        return true;
    }

    /// <summary>Another kind; bindings of a shape it has no use for go.</summary>
    public static void SetKind(InputActionDefinition action, InputActionKind kind)
    {
        ArgumentNullException.ThrowIfNull(action);
        action.Kind = kind;
        action.Bindings.RemoveAll(b => !InputBindingSet.ShapesFor(kind).Contains(b.Shape));
    }

    /// <summary>
    /// Puts a control in a binding. One of a stick or a movement puts in both of its directions, where the binding is made of two.
    /// </summary>
    public static void SetControl(InputBindingSet binding, int place, string device, string control)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(control);
        if (binding.Shape != InputBindingShape.Stick)
        {
            binding.Controls[place] = control.Length == 0 ? "" : $"{device}/{control}";
        }
        else if (control.Length > 1 && control[^1] is 'X' or 'Y')
        {
            (binding.Controls[0], binding.Controls[1]) = ($"{device}/{control[..^1]}X", $"{device}/{control[..^1]}Y");
        }
    }

    /// <summary>Move, jump and pause on the keys and gamepad buttons most games have them on, for a start.</summary>
    public void AddUsual()
    {
        void Usual(string name, InputActionKind kind, params InputBindingSet[] bindings)
        {
            if (Find(name) is null)
            {
                Map.Actions.Add(new InputActionDefinition { Name = name, Kind = kind, Bindings = [.. bindings] });
            }
        }

        static InputBindingSet One(string control) => new(InputBindingShape.One, control);
        Usual("move", InputActionKind.Vector,
            new(InputBindingShape.Directions, "keyboard/W", "keyboard/A", "keyboard/S", "keyboard/D"),
            new(InputBindingShape.Directions, "keyboard/Up", "keyboard/Left", "keyboard/Down", "keyboard/Right"),
            new(InputBindingShape.Stick, "gamepad/LeftX", "gamepad/LeftY"));
        Usual("jump", InputActionKind.Button, One("keyboard/Space"), One("gamepad/A"));
        Usual("interact", InputActionKind.Button, One("keyboard/E"), One("gamepad/X"));
        Usual("pause", InputActionKind.Button, One("keyboard/Escape"), One("gamepad/Start"));
    }

    /// <summary>Records one undo step if something changed since the last commit.</summary>
    public void Commit()
    {
        var json = Map.Serialize();
        if (json == _committed)
        {
            return;
        }

        _undo.Add(_committed);
        _redo.Clear();
        _committed = json;
    }

    public void Undo()
    {
        Commit();
        Step(_undo, _redo);
    }

    public void Redo() => Step(_redo, _undo);

    private void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0)
        {
            return;
        }

        to.Add(_committed);
        _committed = from[^1];
        from.RemoveAt(from.Count - 1);
        Map = InputMap.Parse(_committed, InputMap.File);
    }

    /// <summary>Looks whether something else changed the file, and takes that over when nothing is unsaved here.</summary>
    /// <exception cref="IOException">The file cannot be read now.</exception>
    public OutsideChange CheckDisk()
    {
        if (Disk.News(FullPath) is not { } text)
        {
            return OutsideChange.None;
        }

        if (IsDirty || Map.Serialize() != _committed)
        {
            return OutsideChange.KeptMine;
        }

        try
        {
            Map = InputMap.Parse(text, InputMap.File);
        }
        catch (SerializationException)
        {
            return OutsideChange.Broken;
        }

        _undo.Add(_committed);
        _redo.Clear();
        _committed = _saved = Map.Serialize();
        Disk.Took(FullPath, text);
        return OutsideChange.Reloaded;
    }

    public void Save()
    {
        Commit();
        Directory.CreateDirectory(Path.GetDirectoryName(FullPath)!);
        EditorFiles.WriteText(FullPath, _committed);
        Disk.Took(FullPath, _committed);
        _saved = _committed;
    }
}

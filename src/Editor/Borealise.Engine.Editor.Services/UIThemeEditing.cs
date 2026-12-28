// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Assets;
using Borealise.Engine.UI;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// The looks of the project's UI while they are edited: which one is shown, changes with undo, and the file (<see cref="UIThemeSet.FileName"/>),
/// which is made with the first change. The first look is the one a game starts with.
/// </summary>
public sealed class UIThemeEditing(AssetDatabase assets, string assetsDirectory)
{
    private const int StepsKept = 100;
    private readonly List<IReadOnlyList<UIThemeColors>> _undo = [];
    private readonly List<IReadOnlyList<UIThemeColors>> _redo = [];
    private List<UIThemeColors> _themes = [];
    private IReadOnlyList<UIThemeColors> _written = [];
    private int _shown;

    public IReadOnlyList<string> Names => [.. _themes.Select(t => t.Name)];

    /// <summary>The look the preview has; null in a project without any.</summary>
    public UIThemeColors? Shown => _shown < _themes.Count ? _themes[_shown] : null;

    public int Index
    {
        get => _shown;
        set => _shown = Math.Clamp(value, 0, Math.Max(0, _themes.Count - 1));
    }

    /// <summary>Changed since it was written.</summary>
    public bool IsDirty => !_themes.SequenceEqual(_written);

    public bool CanUndo => _undo.Count > 0 || IsDirty;

    /// <summary>Reads the project's file.</summary>
    /// <exception cref="Serialization.SerializationException">It is broken.</exception>
    public void Load()
    {
        _themes = File.Exists(FilePath) ? [.. UIThemeSet.Read(File.ReadAllText(FilePath), UIThemeSet.FileName)] : [];
        _written = [.. _themes];
        _undo.Clear();
        _redo.Clear();
        Index = _shown;
    }

    /// <summary>Adds a look and shows it: one to begin with, or a copy of the shown one.</summary>
    public void Add(UIThemeColors look)
    {
        ArgumentNullException.ThrowIfNull(look);
        _themes.Add(look with { Name = Free(look.Name) });
        _shown = _themes.Count - 1;
    }

    /// <summary>Changes the shown look; false for a name another one has, or none.</summary>
    public bool Change(Func<UIThemeColors, UIThemeColors> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (Shown is not { } now)
        {
            return false;
        }

        var next = change(now);
        if (next.Name.Trim().Length == 0 || (next.Name != now.Name && Names.Contains(next.Name)))
        {
            return false;
        }

        _themes[_shown] = next;
        return true;
    }

    public void Remove()
    {
        if (Shown is not null)
        {
            _themes.RemoveAt(_shown);
            Index = _shown;
        }
    }

    /// <summary>A game begins with the shown look.</summary>
    public void MakeFirst()
    {
        if (Shown is { } look)
        {
            _themes.RemoveAt(_shown);
            _themes.Insert(0, look);
            _shown = 0;
        }
    }

    /// <summary>Writes what changed: one step of undo. Without looks there is no file.</summary>
    public void Save()
    {
        if (!IsDirty)
        {
            return;
        }

        _undo.Add(_written);
        _redo.Clear();
        if (_undo.Count > StepsKept)
        {
            _undo.RemoveAt(0);
        }

        Write();
    }

    /// <summary>Goes back to before the last change.</summary>
    public void Undo()
    {
        Save(); // a change not written yet is a step like the others
        if (_undo.Count > 0)
        {
            _redo.Add(_written);
            _themes = [.. _undo[^1]];
            _undo.RemoveAt(_undo.Count - 1);
            Write();
        }

        Index = _shown;
    }

    /// <summary>Does again what <see cref="Undo"/> took back.</summary>
    public void Redo()
    {
        if (!IsDirty && _redo.Count > 0)
        {
            _undo.Add(_written);
            _themes = [.. _redo[^1]];
            _redo.RemoveAt(_redo.Count - 1);
            Write();
        }

        Index = _shown;
    }

    private string FilePath => UIThemeFiles.Find(assets) is { } found ? Path.Combine(assetsDirectory, found.Path.Replace('/', Path.DirectorySeparatorChar)) : Path.Combine(assetsDirectory, "UI", UIThemeSet.FileName);

    private void Write()
    {
        var file = FilePath;
        var isNew = !File.Exists(file);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        EditorFiles.WriteText(file, UIThemeSet.Write(_themes)); // an empty list is the same as no file
        _written = [.. _themes];
        if (isNew)
        {
            assets.Refresh();
        }
    }

    private string Free(string name)
    {
        var free = name;
        for (var i = 2; Names.Contains(free); i++)
        {
            free = $"{name} {i}";
        }

        return free;
    }
}

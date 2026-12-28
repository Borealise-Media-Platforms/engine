// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Undo/redo by snapshots: every step is the whole edit scene serialized the same way it is saved. Edits mark the
/// history as changed; <see cref="Commit"/> (called by the editor whenever no drag or text input is in progress)
/// turns everything since the last commit into one step, so a gizmo drag, a typed number or a tile stroke undoes as a
/// unit. Snapshot undo needs no per-command code, so every kind of edit is undoable, including ones added later.
/// </summary>
public sealed class UndoHistory(Func<string> capture, Action<string> restore, int capacity = 100)
{
    private readonly LinkedList<Step> _undo = new();
    private readonly Stack<Step> _redo = new();
    private string _baseline = "";
    private string? _pendingLabel;

    /// <summary>Most steps kept; older ones go with the next step.</summary>
    public int Capacity { get; set; } = capacity;

    public bool CanUndo => _undo.Count > 0 || _pendingLabel is not null;

    public bool CanRedo => _redo.Count > 0 && _pendingLabel is null;

    /// <summary>Label of the step <see cref="Undo"/> would revert.</summary>
    public string? UndoLabel => _pendingLabel ?? _undo.Last?.Value.Label;

    public string? RedoLabel => CanRedo ? _redo.Peek().Label : null;

    public int Count => _undo.Count;

    /// <summary>What <see cref="CommitWith"/> was given for the step <see cref="Undo"/> would revert.</summary>
    public object? UndoTag => _pendingLabel is null ? _undo.Last?.Value.Tag : null;

    public object? RedoTag => CanRedo ? _redo.Peek().Tag : null;

    /// <summary>The scene as of the last <see cref="Commit"/>: at hand without serializing it.</summary>
    public string Snapshot => _baseline;

    /// <summary>Forgets every step and takes the current scene as the starting point (new or opened scene).</summary>
    public void Reset()
    {
        _undo.Clear();
        _redo.Clear();
        _pendingLabel = null;
        _baseline = capture();
    }

    /// <summary>Records that the scene changed; the first label of a group names the step.</summary>
    public void MarkChanged(string label) => _pendingLabel ??= label;

    /// <summary>Closes the current group of changes as one step. Returns false if nothing actually changed.</summary>
    public bool Commit()
    {
        if (_pendingLabel is not { } label)
        {
            return false;
        }

        _pendingLabel = null;
        var current = capture();
        if (current == _baseline)
        {
            return false; // e.g. a field set to the value it already had
        }

        _undo.AddLast(new Step(_baseline, label));
        while (_undo.Count > Capacity)
        {
            _undo.RemoveFirst();
        }

        _redo.Clear();
        _baseline = current;
        return true;
    }

    /// <summary>
    /// Closes the current changes as a part of the last step when that is <paramref name="step"/> (the name typed for a group just
    /// made), else as a step of their own.
    /// </summary>
    public bool CommitInto(string step)
    {
        if (_pendingLabel is null || _undo.Last?.Value.Label != step)
        {
            return Commit();
        }

        _pendingLabel = null;
        _redo.Clear();
        _baseline = capture();
        return true;
    }

    /// <summary>
    /// Makes a step of everything since the last one that also did something outside the scene: <paramref name="undo"/> and
    /// <paramref name="redo"/> run before the scene is put back. The step is made also when the scene itself did not change.
    /// </summary>
    public void CommitWith(string label, Action undo, Action redo, object? tag = null)
    {
        _pendingLabel = null;
        _undo.AddLast(new Step(_baseline, label, undo, redo, tag));
        while (_undo.Count > Capacity)
        {
            _undo.RemoveFirst();
        }

        _redo.Clear();
        _baseline = capture();
    }

    public bool Undo()
    {
        Commit();
        if (_undo.Last is not { } last)
        {
            return false;
        }

        last.Value.Undo?.Invoke();
        _undo.RemoveLast();
        _redo.Push(last.Value with { Snapshot = _baseline });
        _baseline = last.Value.Snapshot;
        restore(_baseline);
        return true;
    }

    public bool Redo()
    {
        Commit();
        if (!_redo.TryPeek(out var step))
        {
            return false;
        }

        step.Redo?.Invoke();
        _redo.Pop();
        _undo.AddLast(step with { Snapshot = _baseline });
        _baseline = step.Snapshot;
        restore(_baseline);
        return true;
    }

    private sealed record Step(string Snapshot, string Label, Action? Undo = null, Action? Redo = null, object? Tag = null);
}

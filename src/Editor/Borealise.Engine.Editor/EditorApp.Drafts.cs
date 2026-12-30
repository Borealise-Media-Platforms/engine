// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor;

/// <summary>A file open in one of the editor's tabs (script, animator, UI layout) with changes that are not on the disk.</summary>
/// <param name="Save">Writes it; false when that failed, which its tab then says.</param>
/// <param name="File">Its full path.</param>
/// <param name="Text">What saving would write.</param>
internal sealed record Draft(string Name, Func<bool> Save, string File, Func<string> Text);

/// <summary>Files edited in the shell's tabs are not part of the scene: they are asked about too before they would be lost.</summary>
internal sealed partial class EditorApp
{
    private (IReadOnlyList<Draft> Drafts, Action After)? _pendingDrafts;

    /// <summary>The tabs that hold files, each asked for the ones with unsaved changes.</summary>
    internal List<Func<IEnumerable<Draft>>> ShellDrafts { get; } = [];

    /// <summary>The same tabs, told when a file was renamed or moved (full paths, old and new; also of a folder above it).</summary>
    internal List<Action<string, string>> ShellMoved { get; } = [];

    /// <summary>The tabs with a file something else may change: each looks at it when asked.</summary>
    internal List<Func<(string File, OutsideChange What)>> ShellDiskChecks { get; } = [];

    internal IReadOnlyList<Draft> ShellOpenDrafts => [.. ShellDrafts.SelectMany(d => d())];

    /// <summary>What the open question is about, for its window.</summary>
    internal IReadOnlyList<Draft> ShellAskedDrafts => _pendingDrafts?.Drafts ?? [];

    /// <summary>Runs <paramref name="action"/> now, or after the user decided about <paramref name="drafts"/>.</summary>
    internal void GuardDrafts(IReadOnlyList<Draft> drafts, Action action)
    {
        _uiEditor.SaveThemes(); // a color changed a moment ago: themes are written by themselves, never asked about
        if (drafts.Count == 0)
        {
            action();
            return;
        }

        _pendingDrafts = (drafts, action);
        if (ShellWindows?.Invoke("Unsaved Files") != true)
        {
            _pendingDrafts = null; // no shell to ask in: as before there was one
            action();
        }
    }

    /// <summary>The answer: save them all, or let them go. A file that cannot be saved stops what was asked for.</summary>
    internal void ShellFinishDrafts(bool save)
    {
        var pending = _pendingDrafts;
        _pendingDrafts = null;
        if (pending is var (drafts, after) && (!save || drafts.All(d => d.Save())))
        {
            after();
        }
    }

    private void CloseAsked() => GuardDrafts(ShellOpenDrafts, () => GuardUnsaved(() =>
    {
        if (!_build.IsBuilding || ShellWindows?.Invoke("Build Running") != true)
        {
            ShellCloseNow();
        }
    }, leaves: true));

    /// <summary>Closes the editor, and with it a build that still runs.</summary>
    internal void ShellCloseNow()
    {
        ForgetUnsavedWork();
        _context.Window.Close();
    }
}

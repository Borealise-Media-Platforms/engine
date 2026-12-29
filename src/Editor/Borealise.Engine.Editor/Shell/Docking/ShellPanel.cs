// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// A panel of the shell's docks, in place of an ImGui window of the same <see cref="Title"/> (which the editor then leaves
/// out, <see cref="EditorApp.ShellOwned"/>). <see cref="Show"/> runs a few times a second while its tab is the one shown,
/// on the thread that runs the frames, so it may read the editor's state directly; changes go through the editor's queue.
/// </summary>
internal abstract class ShellPanel : DockPanel
{
    /// <summary>The ImGui window it replaces, and its tab's title.</summary>
    public abstract string Title { get; }

    /// <summary>The tab's icon (a Lucide glyph).</summary>
    public abstract string Icon { get; }

    /// <summary>Follows the editor's state; only while the panel is shown.</summary>
    public abstract void Show();

    /// <summary>Every frame while the panel is shown, for what moves (meters); most panels need only <see cref="Show"/>.</summary>
    public virtual void Frame()
    {
    }

    /// <summary>Asked on each refresh, shown or not: true brings the tab to the front (a script stopping).</summary>
    public virtual bool WantsFront() => false;

    /// <summary>The files open in it, as full paths, the one in front last: they are opened again at the next start (<see cref="Reopen"/>).</summary>
    public virtual IReadOnlyList<Services.OpenFile> OpenFiles => [];

    /// <summary>Opens the files it had the last time; they exist.</summary>
    public virtual void Reopen(IReadOnlyList<Services.OpenFile> files)
    {
    }

    /// <summary>The open files with changes that are not saved: asked about before its tab closes.</summary>
    public virtual IReadOnlyList<Draft> Drafts => [];

    /// <summary>Lets its files go, saved or not, and is as it was at first: its tab was closed.</summary>
    public virtual void CloseFiles()
    {
    }

    /// <summary>It shows the settings of what is selected in it itself: the Properties of the scene's objects make room.</summary>
    public virtual bool HasOwnProperties => false;

    /// <summary>It edits things of its own: while the keyboard is in it, Ctrl+X, C, V, D, A, G and Z are never about the scene's objects.</summary>
    public virtual bool HasOwnObjects => false;
}

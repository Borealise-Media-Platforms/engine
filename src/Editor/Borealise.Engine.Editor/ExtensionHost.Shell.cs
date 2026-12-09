// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Editor.Extensions;

namespace Borealise.Engine.Editor;

/// <summary>
/// What the shell needs to draw the extensions with its own GUI (<c>Shell/Extensions</c>): the open windows, running a
/// window's or an inspector's GUI against any <see cref="IEditorGui"/>, closing a window, and which window was opened
/// last (its tab comes forward). A failing extension is caught and logged as in the ImGui windows.
/// </summary>
internal sealed partial class ExtensionHost
{
    /// <summary>Counts the extension reloads: the shell drops what it built for the old ones.</summary>
    public int Generation { get; private set; }

    /// <summary>The key of the window opened last, until the shell takes it.</summary>
    public string? ShellFront { get; set; }

    /// <summary>The open windows: key, title, and whether it failed.</summary>
    public IReadOnlyList<(string Key, string Title, bool Failed)> OpenWindows =>
        [.. _windows.Where(w => _open.Contains(w.Key)).Select(w => (w.Key, w.Value.Window.Title, _failed.Contains(w.Value.Window)))];

    public void RunWindow(string key, IEditorGui gui)
    {
        if (_windows.TryGetValue(key, out var entry) && !_failed.Contains(entry.Window))
        {
            Run(entry.Window, "OnGui", () => entry.Window.OnGui(gui));
        }
    }

    public void CloseWindow(string key) => SetOpen(key, false);

    /// <summary>Draws the sections the extensions add for <paramref name="component"/>.</summary>
    public void RunInspectors(Component component, IEditorGui gui)
    {
        foreach (var inspector in _inspectors.Where(i => i.ComponentType.IsInstanceOfType(component) && !_failed.Contains(i)))
        {
            Run(inspector, "OnInspectorGui", () => inspector.OnInspectorGui(gui, component));
        }
    }
}

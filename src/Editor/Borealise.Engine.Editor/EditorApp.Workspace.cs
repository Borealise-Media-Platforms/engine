// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor;

/// <summary>How the editor was left in this project (<see cref="WorkspaceMemory"/>), and what is kept of the running game.</summary>
internal sealed partial class EditorApp
{
    private WorkspaceMemory? _memory;
    private string? _cameraOf;
    private bool _memoryFailed;

    /// <summary>What to go back to at the start, and what to write down; null for an editor that a script runs for a few frames.</summary>
    internal WorkspaceMemory? ShellMemory => options.ExitAfterFrames is null && Hosted ? _memory ??= WorkspaceMemory.Load(project.RootDirectory) : null;

    /// <summary>The first scene is open (or there is none), and nothing is asked about an earlier editor's work.</summary>
    internal bool ShellStarted => _context is not null && _startupScene is null && _recovered is null && _frames > 0;

    /// <summary>The command line says what to show: the tabs and files of the last time stay out of its way.</summary>
    internal bool ShellShowsAsked => options.EditFile is not null || options.FocusWindow is not null;

    /// <summary>The scene the last editor had open, if it is still there; the project's first one otherwise.</summary>
    private string? FirstScene() =>
        !options.PlayOnStart && options.SelectOnStart is null && ShellMemory?.Scene is { Length: > 0 } last && ShellScenes().Contains(last, StringComparer.OrdinalIgnoreCase)
            ? last
            : project.StartupScene;

    /// <summary>Each scene is looked at from where it was the last time.</summary>
    private void FollowSceneCamera()
    {
        if (ShellMemory is not { } memory || _context.Session.ScenePath == _cameraOf)
        {
            return;
        }

        if (_cameraOf is { } before)
        {
            memory.Remember(before, _sceneView.Place);
        }

        _cameraOf = _context.Session.ScenePath;
        if (_cameraOf is { } now && memory.CameraOf(now) is { } camera)
        {
            _sceneView.Place = camera;
        }
        else if (_context.Session.InPrefab)
        {
            _sceneView.ShowAll();
        }
    }

    /// <summary>Writes down how the editor is now; the shell has filled in its own part.</summary>
    internal void ShellSaveMemory()
    {
        if (ShellMemory is not { } memory)
        {
            return;
        }

        if (_context.Session.SceneBelow is { } scene)
        {
            memory.Scene = scene;
        }

        if (_context.Session.ScenePath is { } open && open == _cameraOf)
        {
            memory.Remember(open, _sceneView.Place);
        }

        try
        {
            memory.Save(project.RootDirectory);
            _memoryFailed = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_memoryFailed) // it is tried every few seconds
            {
                EditorLog.ActionFailed(_logger, ex, "Remember the open tabs");
            }

            _memoryFailed = true;
        }
    }

    /// <summary>The Game view, for the bar over it.</summary>
    internal Panels.GameViewPanel ShellGameView => _gameView;

    internal KeptChanges ShellKept => _context.PlayMode.Kept;

    /// <summary>Marks a component of the running game to stay as it is after Stop, or takes the mark back.</summary>
    internal void ShellKeep(Component component, bool keep) => Shell(() => Keep(ShellSame(component), keep));

    private void Keep(IReadOnlyList<Component> components, bool keep)
    {
        foreach (var component in components.Where(c => !c.IsDestroyed && _context.PlayMode.CanKeep(c.GameObject)))
        {
            if (!keep)
            {
                _context.PlayMode.Kept.Forget(component);
                continue;
            }

            try
            {
                _context.PlayMode.Kept.Keep(component);
            }
            catch (Exception ex) when (ex is InvalidOperationException or Serialization.SerializationException)
            {
                EditorLog.ActionFailed(_logger, ex, $"Keep '{component.GameObject.Name}'");
            }
        }
    }
}

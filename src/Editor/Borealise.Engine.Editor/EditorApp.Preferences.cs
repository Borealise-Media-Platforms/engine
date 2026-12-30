// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Microsoft.Extensions.Logging;

namespace Borealise.Engine.Editor;

/// <summary>What the user's preferences (<see cref="EditorPreferences"/>) do to the running editor.</summary>
internal sealed partial class EditorApp
{
    private volatile bool _errorLogged;
    private bool _pausedInBackground;

    /// <summary>Most pictures a second now, 0 without a limit; the shell keeps to it.</summary>
    internal int ShellFrameRate(bool inFront) => _context?.Preferences.FramesNow(inFront, _context.PlayMode.IsPlaying) ?? 0;

    /// <summary>The scene bar's settings as they are now, before they are shown or saved.</summary>
    internal void ShellKeepSceneSettings() => _sceneView.Keep(_context.Preferences.Scene);

    private void StartPreferences()
    {
        TakePreferences();
        _context.PreferencesChanged += TakePreferences;
        _context.Logs.EntryAdded += entry => _errorLogged |= entry.Level >= LogLevel.Error; // from any thread
    }

    private void TakePreferences()
    {
        var preferences = _context.Preferences;
        _sceneView.Take(preferences.Scene);
        _scripts.CompilesOnSave = preferences.CompileOnSave;
        _scripts.InPlay = preferences.ReloadInPlay;
        _context.Session.History.Capacity = preferences.UndoSteps;
    }

    private void SaveSceneSettings()
    {
        ShellKeepSceneSettings();
        ShellSavePreferences();
    }

    /// <summary>Writes the preferences down; when that fails the Console says why, and they stay as chosen until the editor closes.</summary>
    internal void ShellSavePreferences()
    {
        try
        {
            _context.Preferences.Save(EditorPreferences.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorLog.ActionFailed(_logger, ex, "Save the preferences");
        }
    }

    /// <summary>Before Play: errors from before it do not count, and with the preference the Console starts empty.</summary>
    private void PreparePlay()
    {
        if (_context.Preferences.ClearConsoleOnPlay)
        {
            _context.Logs.Clear();
        }

        (_errorLogged, _pausedInBackground) = (false, false);
    }

    private void PauseOnError()
    {
        if (_errorLogged && _context.PlayMode.State == PlayState.Playing && _context.Preferences.PauseOnError)
        {
            _context.PlayMode.TogglePause();
        }

        _errorLogged = false;
    }

    /// <summary>The game waits while another program is in front, and goes on after; a pause the user made stays.</summary>
    internal void ShellPauseInBackground(bool inFront)
    {
        if (_context is null)
        {
            return;
        }

        var state = _context.PlayMode.State;
        if (!inFront && state == PlayState.Playing && _context.Preferences.PauseInBackground)
        {
            _context.PlayMode.TogglePause();
            _pausedInBackground = true;
        }
        else if (inFront && _pausedInBackground)
        {
            _pausedInBackground = false;
            if (state == PlayState.Paused)
            {
                _context.PlayMode.TogglePause();
            }
        }
    }
}

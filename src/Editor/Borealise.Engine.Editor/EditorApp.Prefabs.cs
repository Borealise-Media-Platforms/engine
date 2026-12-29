// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor;

/// <summary>A prefab open by itself: opening one, going back, and playing the scene it was opened from.</summary>
internal sealed partial class EditorApp
{
    private Guid? _prefabAfterPlay; // the one that was open when Play was pressed

    private void FollowPrefabs()
    {
        if (_context.OpenPrefabRequest is { } prefab)
        {
            _context.OpenPrefabRequest = null;
            OpenPrefab(prefab);
        }
        else if (_prefabAfterPlay is { } again && !_context.PlayMode.IsPlaying)
        {
            _prefabAfterPlay = null;
            if (!_context.Session.InPrefab)
            {
                TryOpenPrefab(again);
            }
        }
    }

    private void OpenPrefab(Guid prefab)
    {
        var session = _context.Session;
        if (_context.PlayMode.IsPlaying)
        {
            EditorLog.Warning(_logger, "Open prefab: stop the game first.");
            return;
        }

        if (session.InPrefab && session.PrefabGuid == prefab)
        {
            ShellShowScene?.Invoke();
            return;
        }

        var path = session.Assets.Get(prefab)?.Path;
        AfterPrefab(() =>
        {
            if (session.Below.Any(b => b.IsPrefab && b.Path == path))
            {
                session.LeavePrefab();
                OpenPrefab(prefab); // under this one: back to it, one by one
                return;
            }

            TryOpenPrefab(prefab);
        });
    }

    /// <summary>Goes back to the scene, or to the prefab this one was opened from; asks first about what is not saved.</summary>
    internal void ShellLeavePrefab() => Shell(() => AfterPrefab(_context.Session.LeavePrefab));

    /// <summary>Runs <paramref name="then"/> once the open prefab is saved, or is as it was before.</summary>
    private void AfterPrefab(Action then)
    {
        var session = _context.Session;
        if (!session.InPrefab || !session.IsDirty)
        {
            then();
            return;
        }

        _afterUnsavedPrompt = () =>
        {
            if (session.IsDirty)
            {
                var prefab = session.PrefabGuid;
                session.LeavePrefab();
                TryOpenPrefab(prefab);
            }

            then();
        };
        OpenWindow("Unsaved Changes", () => _openUnsavedPrompt = true);
    }

    private void TryOpenPrefab(Guid prefab)
    {
        try
        {
            var result = _context.Session.OpenPrefab(prefab);
            foreach (var diagnostic in result.Diagnostics.Where(d => d.Severity != DiagnosticSeverity.Info))
            {
                EditorLog.Warning(_logger, $"{_context.Session.ScenePath}: {diagnostic.Message}");
            }

            ShellShowScene?.Invoke();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SerializationException or Newtonsoft.Json.JsonException)
        {
            EditorLog.ActionFailed(_logger, ex, "Open prefab");
        }
    }

    /// <summary>Play runs the scene the prefab was opened from, with the prefab as it is now. False when the prefab cannot be saved.</summary>
    private bool PlayFromPrefab()
    {
        var session = _context.Session;
        if (!session.InPrefab)
        {
            return true;
        }

        if (session.IsDirty && !Save())
        {
            return false;
        }

        _prefabAfterPlay = session.PrefabGuid;
        while (session.InPrefab)
        {
            session.LeavePrefab();
        }

        return true;
    }
}

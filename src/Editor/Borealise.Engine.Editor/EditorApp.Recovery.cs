// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor;

/// <summary>Unsaved work is copied every minute (or as the preferences say) and before each Play, and offered at the next start when the editor went down (<see cref="RecoveryStore"/>).</summary>
internal sealed partial class EditorApp
{
    private RecoveryStore _recovery = null!;
    private RecoveredWork? _recovered;
    private double _keepAt = 10; // then every EditorPreferences.RecoverySeconds
    private bool _asking;

    /// <summary>What the question is about, for its window.</summary>
    internal RecoveredWork? ShellRecovered => _recovered;

    /// <summary>At the start, before the first scene opens: true while the user is asked about work an earlier editor left.</summary>
    private bool AsksAboutLostWork()
    {
        if (_asking)
        {
            return _recovered is not null;
        }

        _asking = true;
        _recovered = ShellWindows is null ? null : _recovery.Find();
        if (_recovered is not null && ShellWindows?.Invoke("Recover") != true)
        {
            _recovered = null;
        }

        return _recovered is not null;
    }

    internal void ShellFinishRecovery(bool putBack)
    {
        if (_recovered is not { } work)
        {
            return;
        }

        _recovered = null;
        try
        {
            if (putBack)
            {
                bool IsProject(UnsavedText file) => Path.Combine(project.RootDirectory, file.File) == project.ProjectFile;
                var written = _recovery.PutBack(work, f => !IsProject(f) || project.Check(f.Text).Count == 0); // half-typed settings would keep the project from opening
                _context.Session.Assets.Refresh();
                if (written.Any(IsProject))
                {
                    project.SaveSettings(File.ReadAllText(project.ProjectFile)); // it was read before the work came back
                }

                if (written.Count > 0)
                {
                    EditorLog.Warning(_logger, $"Unsaved work was put back into {string.Join(", ", written.Select(f => f.File))}. What was there before is in {_recovery.Before}.");
                }

                if (work.Files.Any(f => IsProject(f) && !written.Contains(f)))
                {
                    EditorLog.Warning(_logger, $"The unsaved project settings had a mistake in them and were not put back. They are in {_recovery.Refused}.");
                }

                if (work.Files.Select(f => InAssets(f.File)).FirstOrDefault(f => f?.EndsWith(".brls", StringComparison.OrdinalIgnoreCase) == true) is { } scene)
                {
                    _startupScene = scene; // go on where the work was
                }
            }
            else
            {
                _recovery.PutAside();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Serialization.SerializationException)
        {
            EditorLog.ActionFailed(_logger, ex, "Recover unsaved work");
        }
    }

    private void KeepUnsavedWork(double now)
    {
        if (now >= _keepAt)
        {
            _keepAt = now + _context.Preferences.RecoverySeconds;
            KeepUnsavedWork();
        }
    }

    private void KeepUnsavedWork()
    {
        if (_startupScene is not null || _recovered is not null)
        {
            return; // nothing was done yet, and what an earlier editor left is not to be written over
        }

        var root = _context.Session.Project.RootDirectory;
        string Relative(string full) => Path.GetRelativePath(root, full).Replace('\\', '/');
        var files = new List<UnsavedText>();
        var session = _context.Session;
        if (session.IsDirty)
        {
            files.Add(new UnsavedText(Relative(Path.Combine(session.Project.AssetsDirectory, session.ScenePath ?? "Scenes/Recovered.brls")), session.History.Snapshot));
        }

        files.AddRange(session.Below.Where(b => b.IsDirty).Select(b => new UnsavedText(Relative(Path.Combine(session.Project.AssetsDirectory, b.Path ?? "Scenes/Recovered.brls")), b.Text)));
        files.AddRange(ShellOpenDrafts.Select(d => new UnsavedText(Relative(d.File), d.Text())));
        try
        {
            _recovery.Keep(files);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorLog.ActionFailed(_logger, ex, "Keep a copy of unsaved work");
        }
    }

    /// <summary>The user closes the editor and was asked about everything.</summary>
    private void ForgetUnsavedWork()
    {
        try
        {
            _recovery.Clear();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorLog.ActionFailed(_logger, ex, "Clear the copy of unsaved work");
        }
    }

    /// <summary>Every two seconds: files that git or another program changed under the editor.</summary>
    private void FollowOutsideChanges()
    {
        var session = _context.Session;
        try
        {
            if (!_context.PlayMode.IsPlaying && session.ScenePath is { } scene && session.Disk.News(session.Project.ResolveAsset(scene)) is not null)
            {
                if (session.IsDirty)
                {
                    Tell(scene, OutsideChange.KeptMine);
                }
                else
                {
                    if (session.InPrefab)
                    {
                        var prefab = session.PrefabGuid;
                        session.LeavePrefab();
                        TryOpenPrefab(prefab);
                    }
                    else
                    {
                        TryOpenScene(scene);
                    }

                    Tell(scene, OutsideChange.Reloaded);
                }
            }

            foreach (var check in ShellDiskChecks)
            {
                var (file, what) = check();
                Tell(Path.GetFileName(file), what);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still being written: the next look sees it.
        }
    }

    private void Tell(string file, OutsideChange what)
    {
        if (what != OutsideChange.None)
        {
            EditorLog.Warning(_logger, what switch
            {
                OutsideChange.Reloaded => $"{file} was changed outside the editor and is loaded again.",
                OutsideChange.KeptMine => $"{file} was changed outside the editor, and you have unsaved changes in it. Yours stay. If you save, the other version is kept in Library/Recovery/Outside.",
                _ => $"{file} was changed outside the editor and cannot be read now. What you see here is how it was before.",
            });
        }
    }

    /// <summary>Before a file is written: a version of it the editor never saw is put aside.</summary>
    internal void KeepOutsideVersion(DiskFile disk, string path)
    {
        if (disk.KeepOther(path, _context.Session.Project.RootDirectory) is { } copy)
        {
            EditorLog.Warning(_logger, $"{Path.GetFileName(path)} had been changed outside the editor. That version is in {copy}.");
        }
    }

    private string? InAssets(string file)
    {
        var project = _context.Session.Project;
        var path = Path.GetRelativePath(project.AssetsDirectory, Path.Combine(project.RootDirectory, file)).Replace('\\', '/');
        return path.StartsWith("..", StringComparison.Ordinal) ? null : path;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Diagnostics;
using Newtonsoft.Json;

namespace Borealise.Engine.Editor.Services;

/// <summary>A file with changes that are not saved: where it belongs and what it would be.</summary>
/// <param name="File">Relative to the project's folder, with '/'.</param>
public sealed record UnsavedText(string File, string Text);

/// <summary>What an editor that did not close properly left behind.</summary>
public sealed record RecoveredWork(DateTime SavedAt, IReadOnlyList<UnsavedText> Files);

/// <summary>
/// Copies of unsaved work in <c>Library/Recovery</c>, for the next start when the editor or the computer goes down. The project's own
/// files are never touched by it, only by <see cref="PutBack"/>, which keeps what was there before.
/// </summary>
public sealed class RecoveryStore(string projectDirectory)
{
    private sealed record Kept(DateTime SavedAt, int Process, DateTime ProcessStarted, List<UnsavedText> Files);

    private IReadOnlyList<UnsavedText> _last = [];

    private string Folder => Path.Combine(projectDirectory, "Library", "Recovery");

    private string Current => Path.Combine(Folder, "unsaved.json");

    /// <summary>The last work that was not put back, until there is newer one.</summary>
    public string Older => Path.Combine(Folder, "unsaved.old.json");

    /// <summary>Files as they were before <see cref="PutBack"/> wrote over them.</summary>
    public string Before => Path.Combine(Folder, "Before");

    /// <summary>Work that <see cref="PutBack"/> was told not to write: its file could not be opened with it.</summary>
    public string Refused => Path.Combine(Folder, "Refused");

    /// <summary>Keeps these, in place of what was kept until now; none: everything is saved. True when something was written.</summary>
    /// <exception cref="IOException">The copy cannot be written.</exception>
    public bool Keep(IReadOnlyList<UnsavedText> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            Clear();
            return false;
        }

        if (files.SequenceEqual(_last))
        {
            return false;
        }

        Directory.CreateDirectory(Folder);
        using var me = Process.GetCurrentProcess();
        EditorFiles.WriteText(Current, JsonConvert.SerializeObject(new Kept(DateTime.UtcNow, me.Id, me.StartTime.ToUniversalTime(), [.. files])));
        _last = files;
        return true;
    }

    /// <summary>The editor closes and nothing is to be brought back.</summary>
    public void Clear()
    {
        if (_last.Count > 0)
        {
            File.Delete(Current);
            _last = [];
        }
    }

    /// <summary>What an earlier editor left; null when there is nothing, it cannot be read, or that editor still runs.</summary>
    public RecoveredWork? Find()
    {
        try
        {
            return File.Exists(Current) && JsonConvert.DeserializeObject<Kept>(File.ReadAllText(Current)) is { Files.Count: > 0 } kept && !Runs(kept) ? new RecoveredWork(kept.SavedAt, kept.Files) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the work into its files. What they held goes to <see cref="Before"/>. A path outside the project is left out.</summary>
    /// <exception cref="IOException">A file cannot be written; the work is still kept.</exception>
    /// <param name="fits">Whether a text can go into its file; one that cannot goes to <see cref="Refused"/>.</param>
    /// <returns>The files that were written.</returns>
    public IReadOnlyList<UnsavedText> PutBack(RecoveredWork work, Func<UnsavedText, bool>? fits = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        var root = Path.GetFullPath(projectDirectory);
        var written = new List<UnsavedText>();
        foreach (var file in work.Files)
        {
            var full = Path.GetFullPath(Path.Combine(root, file.File));
            var relative = Path.GetRelativePath(root, full);
            if (Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal))
            {
                continue;
            }

            if (fits?.Invoke(file) == false)
            {
                var aside = Path.Combine(Refused, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
                EditorFiles.WriteText(aside, file.Text);
                continue;
            }

            if (File.Exists(full))
            {
                var copy = Path.Combine(Before, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(full, copy, overwrite: true);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            EditorFiles.WriteText(full, file.Text);
            written.Add(file);
        }

        File.Delete(Current);
        return written;
    }

    /// <summary>The work is not wanted. It is put aside, not deleted: the answer may have been a slip.</summary>
    /// <exception cref="IOException">It cannot be moved.</exception>
    public void PutAside()
    {
        if (File.Exists(Current))
        {
            File.Move(Current, Older, overwrite: true);
        }
    }

    private static bool Runs(Kept kept)
    {
        try
        {
            using var process = Process.GetProcessById(kept.Process);
            return Math.Abs((process.StartTime.ToUniversalTime() - kept.ProcessStarted).TotalSeconds) < 2; // else another program got its number
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}

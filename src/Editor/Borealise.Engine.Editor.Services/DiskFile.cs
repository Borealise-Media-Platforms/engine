// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

namespace Borealise.Engine.Editor.Services;

/// <summary>What an open file was on the disk when the editor last read or wrote it: tells when something else (git, another program) changed it.</summary>
public sealed class DiskFile
{
    private string _text = "";
    private (DateTime, long) _stamp;

    // Two writes can have one time: the clocks of file systems are coarse.
    private static (DateTime, long) StampOf(string path) => new FileInfo(path) is { Exists: true } file ? (file.LastWriteTimeUtc, file.Length) : default;

    /// <summary>The editor read or wrote this text just now.</summary>
    public void Took(string path, string text) => (_text, _stamp) = (text, StampOf(path));

    /// <summary>The file's text when it is another than the editor knows; null when it is not, or the file is gone. Each change is told once.</summary>
    /// <exception cref="IOException">The file cannot be read now.</exception>
    public string? News(string path)
    {
        if (!File.Exists(path) || StampOf(path) is var stamp && stamp == _stamp)
        {
            return null;
        }

        var text = File.ReadAllText(path);
        _stamp = stamp;
        return text == _text ? null : text;
    }

    /// <summary>
    /// Before the editor writes over the file: what something else put there goes to <c>Library/Recovery/Outside</c> of the project.
    /// Returns the copy's path, or null when there was nothing to keep.
    /// </summary>
    /// <exception cref="IOException">The copy cannot be made.</exception>
    public string? KeepOther(string path, string projectDirectory)
    {
        if (!File.Exists(path) || File.ReadAllText(path) == _text)
        {
            return null;
        }

        var copy = Path.Combine(projectDirectory, "Library", "Recovery", "Outside", Path.GetFileName(path));
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(path, copy, overwrite: true);
        return copy;
    }
}

/// <summary>What became of an open file that something else changed.</summary>
public enum OutsideChange
{
    None,

    /// <summary>It was read again; undo goes back to what it was.</summary>
    Reloaded,

    /// <summary>It has unsaved changes here, which stay.</summary>
    KeptMine,

    /// <summary>What is in it now cannot be read.</summary>
    Broken,
}

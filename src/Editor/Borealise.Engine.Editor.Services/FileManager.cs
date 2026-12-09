// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Diagnostics;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// Shows a folder or a file in the system's file manager: Explorer on Windows (a file selected), the desktop's default
/// (<c>xdg-open</c>) elsewhere, which opens the file's folder since it cannot select.
/// </summary>
public static class FileManager
{
    /// <summary>The command that shows <paramref name="path"/>: a folder opened, a file in its folder.</summary>
    public static ProcessStartInfo Command(string path, bool windows)
    {
        ArgumentNullException.ThrowIfNull(path);
        var isFile = File.Exists(path);
        var start = new ProcessStartInfo(windows ? "explorer.exe" : "xdg-open") { UseShellExecute = false };
        if (windows)
        {
            // Explorer parses its own command line: /select needs the path right after the comma.
            start.Arguments = isFile ? $"/select,\"{path}\"" : $"\"{path}\"";
        }
        else
        {
            start.ArgumentList.Add(isFile ? Path.GetDirectoryName(path) ?? path : path);
        }

        return start;
    }

    /// <summary>Shows <paramref name="path"/>; returns the error when the file manager could not start.</summary>
    public static string? Show(string path)
    {
        try
        {
            Process.Start(Command(path, OperatingSystem.IsWindows()))?.Dispose();
            return null;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return ex.Message;
        }
    }
}

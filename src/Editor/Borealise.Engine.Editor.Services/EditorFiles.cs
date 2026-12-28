// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Text;

namespace Borealise.Engine.Editor.Services;

/// <summary>How the editor writes and follows the files it has open.</summary>
public static class EditorFiles
{
    /// <summary>
    /// Writes a text next to the file and swaps it in, so a crash or a full disk leaves the old file whole. UTF-8 without a mark.
    /// </summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static void WriteText(string path, string text)
    {
        var temp = path + ".tmp"; // the asset database leaves these out
        try
        {
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    /// <summary>Where <paramref name="path"/> is after <paramref name="from"/>, a file or a folder above it, became <paramref name="to"/>; null when it did not move.</summary>
    public static string? After(string path, string from, string to)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrEmpty(from);
        static string Plain(string p) => p.Replace('\\', '/').TrimEnd('/');
        var (at, old) = (Plain(path), Plain(from));
        if (string.Equals(at, old, StringComparison.OrdinalIgnoreCase))
        {
            return to;
        }

        return at.StartsWith(old + "/", StringComparison.OrdinalIgnoreCase) ? $"{to.TrimEnd('/', '\\')}{path[old.Length..]}" : null;
    }
}

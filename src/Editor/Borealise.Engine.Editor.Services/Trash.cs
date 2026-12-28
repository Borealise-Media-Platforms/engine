// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using System.Globalization;
using System.Runtime.InteropServices;

namespace Borealise.Engine.Editor.Services;

/// <summary>What is deleted in the editor goes to the system's trash (the Recycle Bin, or a Linux desktop's), where it can be brought back from.</summary>
public static partial class Trash
{
    /// <summary>Moves files or folders to the trash; paths that do not exist are left out. Where there is no trash they go to <paramref name="fallback"/>.</summary>
    /// <exception cref="IOException">One could not be moved; it is still where it was.</exception>
    public static void Move(IEnumerable<string> paths, string fallback)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (var path in paths.Select(Path.GetFullPath).Where(p => File.Exists(p) || Directory.Exists(p)))
        {
            if (OperatingSystem.IsWindows())
            {
                Recycle(path);
            }
            else if (!ToDesktopTrash(path))
            {
                Directory.CreateDirectory(fallback);
                MoveTo(path, Free(fallback, Path.GetFileName(path)));
            }
        }
    }

    /// <summary>The freedesktop.org trash of the user's home; false when it cannot take the file (it is on another disk).</summary>
    private static bool ToDesktopTrash(string path)
    {
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        var files = Path.Combine(data, "Trash", "files");
        var infos = Path.Combine(data, "Trash", "info");
        string? info = null;
        try
        {
            Directory.CreateDirectory(files);
            Directory.CreateDirectory(infos);
            var target = Free(files, Path.GetFileName(path));
            var record = Path.Combine(infos, Path.GetFileName(target) + ".trashinfo");
            File.WriteAllText(record, string.Create(CultureInfo.InvariantCulture,
                $"[Trash Info]\nPath={string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}\nDeletionDate={DateTime.Now:yyyy-MM-ddTHH:mm:ss}\n"));
            info = record;
            MoveTo(path, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (info is not null)
            {
                File.Delete(info);
            }

            return false;
        }
    }

    private static void MoveTo(string path, string target)
    {
        if (Directory.Exists(path))
        {
            Directory.Move(path, target);
        }
        else
        {
            File.Move(path, target);
        }
    }

    private static string Free(string folder, string name)
    {
        var free = Path.Combine(folder, name);
        for (var i = 2; File.Exists(free) || Directory.Exists(free); i++)
        {
            free = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} {i}{Path.GetExtension(name)}");
        }

        return free;
    }

    private static unsafe void Recycle(string path)
    {
        fixed (char* from = path + "\0\0") // a list, ended by an empty name
        {
            var operation = new FileOperation { Function = 3, From = from, Flags = 0x40 | 0x10 | 0x400 | 0x4 }; // delete: undoable, no questions, no errors, silent
            var result = SHFileOperation(ref operation);
            if (result != 0 || operation.Aborted != 0)
            {
                throw new IOException($"'{path}' could not be moved to the Recycle Bin (0x{result:x}). Is it open in another program?");
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct FileOperation
    {
        public nint Window;
        public uint Function;
        public char* From;
        public char* To;
        public ushort Flags;
        public int Aborted;
        public nint Mappings;
        public char* Title;
    }

    [LibraryImport("shell32.dll", EntryPoint = "SHFileOperationW")]
    private static partial int SHFileOperation(ref FileOperation operation);
}

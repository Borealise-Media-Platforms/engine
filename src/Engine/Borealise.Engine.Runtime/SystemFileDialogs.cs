// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Borealise.Engine.Runtime;

/// <summary>The file windows of Windows (comdlg32) and of Linux desktops (through zenity or kdialog, which every larger one has).</summary>
internal static partial class SystemFileDialogs
{
    /// <summary>Null where there is none.</summary>
    public static IFileDialogs? Find() =>
        OperatingSystem.IsWindows() ? new Windows()
        : !OperatingSystem.IsLinux() ? null
        : InPath("zenity") is { } zenity ? new Linux(zenity, isZenity: true)
        : InPath("kdialog") is { } kdialog ? new Linux(kdialog, isZenity: false)
        : null;

    /// <summary>The program's arguments; public to its tests, which have no desktop.</summary>
    internal static IReadOnlyList<string> Arguments(bool zenity, bool save, string title, string name, IReadOnlyList<FileKind> kinds)
    {
        static string Patterns(FileKind kind) => string.Join(' ', kind.Extensions.Select(e => "*." + e));
        return zenity
            ? ["--file-selection", $"--title={title}", .. save ? new[] { "--save", "--confirm-overwrite", $"--filename={name}" } : [], .. kinds.Select(k => $"--file-filter={k.Name} | {Patterns(k)}")]
            : ["--title", title, save ? "--getsavefilename" : "--getopenfilename", save ? name : ".", string.Join('\n', kinds.Select(k => $"{Patterns(k)}|{k.Name}"))];
    }

    internal static string WithExtension(string path, IReadOnlyList<FileKind> kinds) =>
        Path.HasExtension(path) || kinds is not [{ Extensions: [var first, ..] }, ..] ? path : $"{path}.{first}";

    private static string? InPath(string program) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Select(f => Path.Combine(f, program)).FirstOrDefault(File.Exists);

    private sealed class Linux(string program, bool isZenity) : IFileDialogs
    {
        public Task<string?> OpenAsync(string title, IReadOnlyList<FileKind> kinds) => AskAsync(save: false, title, "", kinds);

        public async Task<string?> SaveAsync(string title, string suggestedName, IReadOnlyList<FileKind> kinds) =>
            await AskAsync(save: true, title, suggestedName, kinds).ConfigureAwait(false) is { } path ? WithExtension(path, kinds) : null;

        private async Task<string?> AskAsync(bool save, string title, string name, IReadOnlyList<FileKind> kinds)
        {
            var start = new ProcessStartInfo(program, Arguments(isZenity, save, title, name, kinds)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using var process = Process.Start(start) ?? throw new InvalidOperationException($"'{program}' did not start.");
            var error = process.StandardError.ReadToEndAsync(); // GTK's notes: read, so that a full pipe does not stop it
            var path = (await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false)).TrimEnd('\n', '\r');
            await error.ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);
            return process.ExitCode == 0 && path.Length > 0 ? path : null;
        }
    }

    private sealed partial class Windows : IFileDialogs
    {
        private const int MaxPath = 32768;
        private const int HideReadOnly = 0x4, OverwritePrompt = 0x2, NoChangeDir = 0x8, PathMustExist = 0x800, FileMustExist = 0x1000, Explorer = 0x80000;

        public Task<string?> OpenAsync(string title, IReadOnlyList<FileKind> kinds) => OnItsOwnThread(() => Ask(save: false, title, "", kinds));

        public Task<string?> SaveAsync(string title, string suggestedName, IReadOnlyList<FileKind> kinds) => OnItsOwnThread(() => Ask(save: true, title, suggestedName, kinds) is { } path ? WithExtension(path, kinds) : null);

        /// <summary>The window has a message loop of its own and wants a single-threaded apartment; the app's frames go on.</summary>
        private static Task<string?> OnItsOwnThread(Func<string?> ask)
        {
            var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try
                {
                    done.SetResult(ask());
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    done.SetException(ex);
                }
            }) { IsBackground = true, Name = "File dialog" };
            if (OperatingSystem.IsWindows())
            {
                thread.SetApartmentState(ApartmentState.STA);
            }

            thread.Start();
            return done.Task;
        }

        private static string? Ask(bool save, string title, string name, IReadOnlyList<FileKind> kinds)
        {
            // "Pictures\0*.png;*.jpg\0\0", and room for the answer.
            var filter = Marshal.StringToHGlobalUni(string.Concat(kinds.Select(k => $"{k.Name}\0{string.Join(';', k.Extensions.Select(e => "*." + e))}\0")) + "\0");
            var caption = Marshal.StringToHGlobalUni(title);
            var answer = Marshal.AllocHGlobal(MaxPath * sizeof(char));
            try
            {
                var given = name.Length < MaxPath ? name : "";
                Marshal.Copy((given + "\0").ToCharArray(), 0, answer, given.Length + 1);
                var question = new OpenFileName
                {
                    Size = Marshal.SizeOf<OpenFileName>(), Filter = kinds.Count > 0 ? filter : 0, FilterIndex = 1, File = answer, MaxFile = MaxPath, Title = caption,
                    Flags = Explorer | HideReadOnly | NoChangeDir | PathMustExist | (save ? OverwritePrompt : FileMustExist),
                };
                return (save ? GetSaveFileName(ref question) : GetOpenFileName(ref question)) != 0 ? Marshal.PtrToStringUni(answer) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(filter);
                Marshal.FreeHGlobal(caption);
                Marshal.FreeHGlobal(answer);
            }
        }

        [LibraryImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW")]
        private static partial int GetOpenFileName(ref OpenFileName question);

        [LibraryImport("comdlg32.dll", EntryPoint = "GetSaveFileNameW")]
        private static partial int GetSaveFileName(ref OpenFileName question);

        /// <summary>OPENFILENAMEW.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct OpenFileName
        {
            public int Size;
            public nint Owner, Instance, Filter, CustomFilter;
            public int MaxCustomFilter, FilterIndex;
            public nint File;
            public int MaxFile;
            public nint FileTitle;
            public int MaxFileTitle;
            public nint InitialDirectory, Title;
            public int Flags;
            public short FileOffset, FileExtension;
            public nint DefaultExtension, CustomData, Hook, TemplateName, Reserved;
            public int Reserved2, FlagsEx;
        }
    }
}

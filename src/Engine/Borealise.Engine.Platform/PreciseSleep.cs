// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Runtime.InteropServices;

namespace Borealise.Engine.Platform;

/// <summary>
/// Sleeps for fractions of a millisecond without spinning. <see cref="Thread.Sleep(int)"/> counts whole milliseconds, and
/// on Windows it wakes on the system's 15.6 ms tick: too coarse to hold a frame rate. Used from one thread.
/// </summary>
internal sealed partial class PreciseSleep : IDisposable
{
    private const uint HighResolution = 0x2, TimerAllAccess = 0x1F0003; // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION: Windows 10 1803

    private nint _timer = OperatingSystem.IsWindows() ? CreateWaitableTimerExW(0, 0, HighResolution, TimerAllAccess) : 0;

    /// <summary>Sleeps about <paramref name="seconds"/>; a signal may end it early.</summary>
    public void Sleep(double seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            var time = new TimeSpec { Seconds = (nint)seconds, Nanoseconds = (nint)((seconds - Math.Floor(seconds)) * 1e9) };
            _ = NanoSleep(time, 0);
            return;
        }

        if (_timer != 0)
        {
            var due = -Math.Max(1L, (long)(seconds * 1e7)); // relative, in 100 ns
            if (SetWaitableTimer(_timer, due, 0, 0, 0, false))
            {
                _ = WaitForSingleObject(_timer, (uint)(seconds * 1000) + 100); // the timeout only guards against a timer that never fires
                return;
            }
        }

        Thread.Sleep(Math.Max(1, (int)(seconds * 1000))); // an older Windows, or macOS
    }

    public void Dispose()
    {
        if (_timer != 0)
        {
            CloseHandle(_timer);
            _timer = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TimeSpec
    {
        public nint Seconds;
        public nint Nanoseconds;
    }

    [LibraryImport("libc", EntryPoint = "nanosleep")]
    private static partial int NanoSleep(in TimeSpec duration, nint remaining);

    [LibraryImport("kernel32")]
    private static partial nint CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWaitableTimer(nint timer, in long due, int period, nint routine, nint argument, [MarshalAs(UnmanagedType.Bool)] bool resume);

    [LibraryImport("kernel32")]
    private static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace Borealise.Engine.Platform;

/// <summary>
/// Keeps a Windows game running while the player drags or resizes its window. Windows moves and sizes a window in a
/// modal loop of its own inside <c>DefWindowProc</c>, so the game's event pump does not return until the mouse is
/// let go and the game stands still. This subclasses the window: on <c>WM_ENTERSIZEMOVE</c> it starts a timer, and
/// each <c>WM_TIMER</c> inside the modal loop runs a frame; <c>WM_EXITSIZEMOVE</c> stops it. One game window per
/// process, as the engine runs one.
/// </summary>
internal static unsafe partial class WindowsMoveLoop
{
    private const int GwlpWndProc = -4;
    private const uint WmTimer = 0x0113, WmEnterSizeMove = 0x0231, WmExitSizeMove = 0x0232;
    private const nuint TimerId = 0x4D4F5645; // "MOVE"
    private const uint TimerMilliseconds = 1; // Windows clamps it to its minimum (about 10 ms): as often as it allows

    private static nint _window, _original;
    private static Action? _frame;
    private static bool _inFrame;
    private static ExceptionDispatchInfo? _failure;

    /// <summary>Runs <paramref name="frame"/> while <paramref name="window"/> (an HWND) is dragged or resized.</summary>
    public static void Attach(nint window, Action frame)
    {
        if (window == 0 || _window != 0)
        {
            return;
        }

        (_window, _frame) = (window, frame);
        _original = SetWindowLongPtrW(window, GwlpWndProc, (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WndProc);
    }

    /// <summary>Puts the window's own procedure back.</summary>
    public static void Detach()
    {
        if (_window != 0 && _original != 0)
        {
            KillTimer(_window, TimerId);
            SetWindowLongPtrW(_window, GwlpWndProc, _original);
        }

        (_window, _original, _frame) = (0, 0, null);
    }

    /// <summary>
    /// Rethrows, on the game's own loop, what a frame run inside the modal loop threw: an exception may not cross back
    /// into Windows' code (it would end the process without the crash handler).
    /// </summary>
    public static void ThrowIfFailed()
    {
        var failure = _failure;
        _failure = null;
        failure?.Throw();
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint window, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case WmEnterSizeMove:
                SetTimer(window, TimerId, TimerMilliseconds, 0);
                break;
            case WmExitSizeMove:
                KillTimer(window, TimerId);
                break;
            case WmTimer when (nuint)wParam == TimerId:
                if (!_inFrame && _failure is null && _frame is { } frame)
                {
                    _inFrame = true;
                    try
                    {
                        frame();
                    }
                    catch (Exception ex)
                    {
                        _failure = ExceptionDispatchInfo.Capture(ex); // thrown again by ThrowIfFailed
                        KillTimer(window, TimerId);
                    }
                    finally
                    {
                        _inFrame = false;
                    }
                }

                return 0;
        }

        return CallWindowProcW(_original, window, message, wParam, lParam);
    }

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    private static partial nint CallWindowProcW(nint previous, nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool KillTimer(nint window, nuint id);
}

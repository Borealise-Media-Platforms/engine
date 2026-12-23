// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Silk.NET.Core;
using Silk.NET.GLFW;
using Silk.NET.Maths;
using Silk.NET.Windowing;

namespace Borealise.Engine.Platform;

/// <summary>Runtime window properties: mode, size and limits, position, top-most, icon.</summary>
public sealed partial class GameWindow
{
    private WindowMode _mode;
    private Vector2D<int> _windowedPosition, _windowedSize;
    private int _frameRateLimit, _unfocusedFrameRateLimit;
    private int _displayRate;
    private long _displayRateAt = long.MinValue;

    public int FrameRateLimit
    {
        get => _frameRateLimit;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, FrameRate.Display);
            _frameRateLimit = value;
        }
    }

    public int UnfocusedFrameRateLimit
    {
        get => _unfocusedFrameRateLimit;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _unfocusedFrameRateLimit = value;
        }
    }

    /// <summary>
    /// Changes how the window occupies the screen. Leaving a fullscreen mode restores the last windowed position and size.
    /// The graphics device sees the new size through <see cref="IGameLoop.Resize"/> and recreates its swapchain.
    /// </summary>
    public WindowMode Mode
    {
        get => _mode;
        set
        {
            if (value == _mode)
            {
                return;
            }

            if (_mode is WindowMode.Windowed or WindowMode.Borderless)
            {
                (_windowedPosition, _windowedSize) = (_window.Position, _window.Size);
            }

            _mode = value;
            switch (value)
            {
                case WindowMode.Fullscreen:
                    _window.WindowState = WindowState.Fullscreen;
                    break;
                case WindowMode.BorderlessFullscreen:
                    _window.WindowState = WindowState.Normal;
                    _window.WindowBorder = WindowBorder.Hidden;
                    if (_window.Monitor is { } monitor)
                    {
                        _window.Position = monitor.Bounds.Origin;
                        _window.Size = monitor.Bounds.Size;
                    }

                    break;
                default:
                    _window.WindowState = WindowState.Normal;
                    _window.WindowBorder = value == WindowMode.Borderless ? WindowBorder.Hidden : _options.Resizable ? WindowBorder.Resizable : WindowBorder.Fixed;
                    if (_windowedSize.X > 0)
                    {
                        _window.Size = _windowedSize;
                        _window.Position = _windowedPosition;
                    }

                    break;
            }
        }
    }

    /// <summary>Whether the user can resize the window (windowed mode).</summary>
    public bool Resizable
    {
        get => _window.WindowBorder == WindowBorder.Resizable;
        set
        {
            if (_mode == WindowMode.Windowed)
            {
                _window.WindowBorder = value ? WindowBorder.Resizable : WindowBorder.Fixed;
            }
        }
    }

    public bool TopMost
    {
        get => _window.TopMost;
        set => _window.TopMost = value;
    }

    /// <summary>Top-left corner in screen coordinates.</summary>
    public (int X, int Y) Position
    {
        get => (_window.Position.X, _window.Position.Y);
        set => _window.Position = new Vector2D<int>(value.X, value.Y);
    }

    /// <summary>Resizes the client area (screen coordinates; ignored in fullscreen modes).</summary>
    public void SetSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (_mode is WindowMode.Windowed or WindowMode.Borderless)
        {
            _window.Size = new Vector2D<int>(width, height);
        }
    }

    /// <summary>Centers the window on its monitor.</summary>
    public void Center()
    {
        if (_window.Monitor is { } monitor)
        {
            var bounds = monitor.Bounds;
            _window.Position = bounds.Origin + ((bounds.Size - _window.Size) / 2);
        }
    }

    /// <summary>Sets the window and taskbar icon (several sizes let the platform pick the sharpest); empty restores the default.</summary>
    public void SetIcon(IReadOnlyList<WindowIcon> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        var raw = images.Select(i => new RawImage(i.Width, i.Height, i.Rgba)).ToArray();
        _window.SetWindowIcon(raw);
    }

    /// <summary>The Win32 window handle (HWND) on Windows, for native integrations such as a menu bar; 0 elsewhere.</summary>
    public nint Win32Handle => _window.Native?.Win32 is { } win32 ? win32.Hwnd : 0;

    /// <summary>Size limits in screen coordinates (0 = none). GLFW applies them to resizable windows.</summary>
    public unsafe void SetSizeLimits(int minWidth, int minHeight, int maxWidth, int maxHeight)
    {
        if (_window.Native?.Glfw is not { } handle)
        {
            return;
        }

        const int DontCare = -1;
        GlfwProvider.GLFW.Value.SetWindowSizeLimits(
            (WindowHandle*)handle,
            minWidth > 0 ? minWidth : DontCare,
            minHeight > 0 ? minHeight : DontCare,
            maxWidth > 0 ? maxWidth : DontCare,
            maxHeight > 0 ? maxHeight : DontCare);
    }

    /// <summary>
    /// Reads the refresh rate of the monitor the window is on (0: unknown), once a second: windows move and modes change.
    /// Only right after the events: GLFW drops an unplugged monitor there, and asked about one it has not dropped yet it
    /// crashes in native code on X11 and fails on Windows.
    /// </summary>
    private void ReadDisplayRate()
    {
        if (FrameRateLimit != FrameRate.Display || Environment.TickCount64 < _displayRateAt)
        {
            return;
        }

        _displayRateAt = Environment.TickCount64 + 1000;
        try
        {
            // Wayland does not say where a window is: the fastest monitor then, so that none shows fewer frames than it can.
            _displayRate = _window.Native?.Wayland is not null
                ? Silk.NET.Windowing.Monitor.GetMonitors(_window).Max(m => m.VideoMode.RefreshRate) ?? 0
                : _window.Monitor?.VideoMode.RefreshRate ?? 0;
        }
        catch (GlfwException)
        {
            // The monitor went away just now: the last rate stands until the next look.
        }
    }

    private void ApplyInitialState()
    {
        SetSizeLimits(_options.MinWidth, _options.MinHeight, _options.MaxWidth, _options.MaxHeight);
        if (_options.Icon.Count > 0)
        {
            SetIcon(_options.Icon);
        }

        if (_options.Position is { } position)
        {
            Position = position;
        }
        else
        {
            Center();
        }

        _mode = _options.Mode is WindowMode.Borderless ? WindowMode.Borderless : WindowMode.Windowed;
        Mode = _options.Mode;
    }
}

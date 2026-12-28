// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Silk.NET.GLFW;

namespace Borealise.Engine.Platform;

/// <summary>
/// The gamepads for a view in somebody else's window (the editor's): no window of GLFW's hands it on there, so GLFW is
/// started for its gamepads alone. Without GLFW, as on a system with no display for it, there simply is none.
/// </summary>
internal sealed class HostedGamepad : IDisposable
{
    private const int LookEvery = 60;

    private Glfw? _glfw;
    private GlfwGamepad? _pad;
    private bool _started;
    private int _look;

    public void Rumble(InputState input) => _pad?.Rumble(input);

    public void Dispose() => _pad?.Dispose();

    /// <summary>Once a frame, on the thread that runs the window's messages.</summary>
    public IReadOnlyList<GamepadReading?> Read()
    {
        if (!_started)
        {
            _started = true;
            try
            {
                _glfw = GlfwProvider.GLFW.Value;
                _pad = new GlfwGamepad(_glfw);
            }
            catch (Exception ex) when (ex is GlfwException or DllNotFoundException or FileNotFoundException)
            {
                return [];
            }
        }

        // Linux only sees gamepads come and go while GLFW handles its events. On Windows the host's own message loop does
        // that, and GLFW must not take the host's messages.
        if (_glfw is not null && OperatingSystem.IsLinux() && _look-- <= 0)
        {
            _look = LookEvery;
            _glfw.PollEvents();
        }

        return _pad?.Read() ?? [];
    }
}

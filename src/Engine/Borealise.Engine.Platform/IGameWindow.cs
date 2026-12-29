// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Timing;

namespace Borealise.Engine.Platform;

/// <summary>
/// The window a game runs in, whatever drives it: a desktop window (<see cref="GameWindow"/>, GLFW) or a browser
/// canvas. Runtime, UI and tools see only this; what a graphics backend needs from a particular window (a Vulkan
/// surface) it asks of that window's own type.
/// </summary>
public interface IGameWindow
{
    InputState Input { get; }

    GameClock Clock { get; }

    FixedTimestep FixedStep { get; }

    GameWindowOptions Options { get; }

    /// <summary>The system clipboard as text; null when the platform cannot read it.</summary>
    string? ClipboardText { get; set; }

    int FramebufferWidth { get; }

    int FramebufferHeight { get; }

    /// <summary>Client size in screen coordinates (mouse space). Differs from the framebuffer on high-DPI displays.</summary>
    int WindowWidth { get; }

    int WindowHeight { get; }

    /// <summary>What a phone takes from the edges of the window: a camera in the screen, round corners, the strip for gestures. In window pixels.</summary>
    Mathematics.ScreenInsets SafeInsets => default;

    /// <summary>
    /// Asked when the user closes the window. Return false to keep it open (e.g. to confirm unsaved changes);
    /// <see cref="Close"/> called from code is not intercepted.
    /// </summary>
    Func<bool>? CloseRequested { get; set; }

    string Title { get; set; }

    /// <summary>
    /// Runs the frame loop on <paramref name="game"/> until the window closes. A desktop window runs it on the calling
    /// thread and returns a completed task; a browser window returns at once, and the task completes when it closes.
    /// </summary>
    Task RunAsync(IGameLoop game);

    /// <summary>Requests the loop to exit after the current frame.</summary>
    void Close();

    WindowMode Mode { get; set; }

    bool Resizable { get; set; }

    /// <summary>Keeps the window above others (where the platform supports it).</summary>
    bool TopMost { get; set; }

    /// <summary>Top-left position in screen coordinates.</summary>
    (int X, int Y) Position { get; set; }

    void SetSize(int width, int height);

    void Center();

    /// <summary>Window and taskbar icon at one or more resolutions; empty restores the default.</summary>
    void SetIcon(IReadOnlyList<WindowIcon> images);

    /// <summary>Files were dropped on the window (full paths), while its events are handled. Only desktop windows raise it.</summary>
    event Action<IReadOnlyList<string>>? FilesDropped
    {
        add
        {
        }
        remove
        {
        }
    }

    /// <summary>Size limits in screen coordinates while resizable (0 = no limit).</summary>
    void SetSizeLimits(int minWidth, int minHeight, int maxWidth, int maxHeight);

    /// <summary>
    /// Most frames a second: a number, <see cref="FrameRate.Unlimited"/> (the default) or <see cref="FrameRate.Display"/>.
    /// Only a window that runs its own loop (<see cref="GameWindow"/>) follows it; elsewhere the host paces the frames.
    /// </summary>
    int FrameRateLimit
    {
        get => FrameRate.Unlimited;
        set
        {
        }
    }

    /// <summary>
    /// How long the last frame took to make, in seconds, without the wait for the next one's turn: what tells a slow
    /// computer from a low frame rate limit. 0 when unknown (the host paces the frames) or when nothing was drawn.
    /// </summary>
    double FrameWorkSeconds => 0d;

    /// <summary>The game's first scene runs from this frame on: a host that covers the window while the game starts uncovers it.</summary>
    void Started()
    {
    }

    /// <summary>Most frames a second while another window has the focus, on top of <see cref="FrameRateLimit"/>; 0 (the default) for no difference.</summary>
    int UnfocusedFrameRateLimit
    {
        get => 0;
        set
        {
        }
    }
}

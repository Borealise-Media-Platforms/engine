// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;

namespace Borealise.Engine;

/// <summary>The game window as game code sees it; implemented by the host (backend-independent).</summary>
public interface IApplicationWindow
{
    /// <summary>Title bar text; changes take effect immediately.</summary>
    string Title { get; set; }

    /// <summary>Client area in screen coordinates.</summary>
    int Width { get; }

    int Height { get; }

    /// <summary>Rendering resolution in pixels (larger than the client area on high-DPI displays).</summary>
    int FramebufferWidth { get; }

    int FramebufferHeight { get; }

    WindowMode Mode { get; set; }

    /// <summary>
    /// Frames wait for the display. On Linux with Wayland the system then stops the whole game loop while the window is
    /// covered or on another workspace: a game with <see cref="Application.RunInBackground"/> limits its frames with
    /// <see cref="FrameRateLimit"/> instead.
    /// </summary>
    bool VSync { get; set; }

    /// <summary>
    /// Most frames a second on a desktop: a number, <see cref="FrameRate.Display"/> for the monitor's own rate, or
    /// <see cref="FrameRate.Unlimited"/> (the default). The loop sleeps between frames. Does nothing on Android and in a
    /// browser, where the display paces the frames.
    /// </summary>
    int FrameRateLimit { get; set; }

    /// <summary>
    /// Most frames a second on a desktop while another window has the focus; 0 (the default) to change nothing then. A
    /// minimized window draws nothing whatever the limits, and updates 30 times a second.
    /// </summary>
    int UnfocusedFrameRateLimit { get; set; }

    /// <summary>
    /// How long the last frame took to make, in seconds, without the wait between frames: a game that lowers its
    /// graphics on slow computers looks at this, as frames also come late because of a limit. With
    /// <see cref="VSync"/> it includes the wait for the display. 0 when unknown (Android, a browser) or minimized.
    /// </summary>
    float FrameWorkSeconds => 0f;

    bool Resizable { get; set; }

    bool TopMost { get; set; }

    /// <summary>Top-left corner in screen coordinates.</summary>
    (int X, int Y) Position { get; set; }

    /// <summary>
    /// The device's main pointer is a finger: a phone or a tablet, in the Android app or a browser. Setting it makes a
    /// desktop window act as one (the mouse is then the finger), to try a phone's interface without a phone.
    /// </summary>
    bool TouchScreen { get; set; }

    /// <summary>What a phone takes from the screen's edges (<see cref="Screen.SafeArea"/>), in window pixels.</summary>
    Mathematics.ScreenInsets SafeInsets => default;

    /// <summary>Resizes the client area (windowed and borderless modes).</summary>
    void SetSize(int width, int height);

    void Center();

    /// <summary>Uses a texture asset (PNG) as the window and taskbar icon, at several resolutions.</summary>
    /// <exception cref="InvalidDataException">The asset is not a readable image.</exception>
    void SetIcon(AssetRef texture);
}

/// <summary>Process-wide application services for game code: the window and quitting.</summary>
public static class Application
{
    private static IApplicationWindow? _window;

    /// <summary>The game window.</summary>
    /// <exception cref="InvalidOperationException">No host window (tests, tools).</exception>
    public static IApplicationWindow Window => _window ?? throw new InvalidOperationException("There is no game window in this process.");

    /// <summary>True when a host window exists.</summary>
    public static bool HasWindow => _window is not null;

    /// <summary>
    /// The game runs on a touch screen (<see cref="IApplicationWindow.TouchScreen"/>): show touch controls and tap
    /// hints in place of keys. False without a window (the editor's Play Mode).
    /// </summary>
    public static bool TouchScreen => _window?.TouchScreen ?? false;

    /// <summary>
    /// Keeps the game updating (not drawing) while it is off the screen, where the platform would otherwise stop it:
    /// music, voice and the network go on. On Android the host then keeps the app alive with a media-playback
    /// notification. A desktop window updates while minimized anyway. Off by default: it costs battery.
    /// </summary>
    public static bool RunInBackground { get; set; }

    /// <summary>The name of the game, from its project. Set by the host.</summary>
    public static string GameName { get; set; } = "Game";

    /// <summary>The version of the game, from its project ("1.2.0"); empty when the project says none. Set by the host.</summary>
    public static string GameVersion { get; set; } = "";

    /// <summary>The address of the page the game runs in, with what stands behind the question mark; null outside a browser. Set by the host.</summary>
    public static Uri? Page { get; set; }

    /// <summary>Changes what stands in the browser's address line without loading anything. Set by the host; null elsewhere.</summary>
    public static Action<string>? PageHost { get; set; }

    /// <summary>
    /// Lets the page's address say where the player is, so that copying it brings somebody else there: what comes after the question
    /// mark. Does nothing outside a browser.
    /// </summary>
    public static void ShowInAddress(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (Page is { } page && PageHost is { } show)
        {
            Page = new UriBuilder(page) { Query = query }.Uri;
            show(Page.AbsoluteUri);
        }
    }

    private static bool _frameRequested;

    /// <summary>
    /// Files were dropped on the window, by their full paths. Runs in the scene, like a component's code. Take your handler away
    /// again in <c>OnDestroy</c>.
    /// </summary>
    public static event Action<IReadOnlyList<string>>? FilesDropped;

    /// <summary>For the host, inside the scene.</summary>
    public static void RaiseFilesDropped(IReadOnlyList<string> paths) => FilesDropped?.Invoke(paths);

    /// <summary>
    /// Draws the next frame although nothing in the interface changed. Only for an app (see <c>drawOnDemand</c>) that moves
    /// something else than its interface; ask again every frame as long as it moves.
    /// </summary>
    public static void RequestFrame() => Volatile.Write(ref _frameRequested, true);

    /// <summary>For the host: whether a frame was asked for since the last one.</summary>
    public static bool FrameRequested => Volatile.Read(ref _frameRequested);

    /// <summary>For the host, as it draws one.</summary>
    public static void FrameDrawn() => Volatile.Write(ref _frameRequested, false);

    /// <summary>Raised by <see cref="Quit"/>; the host closes the window at the end of the frame.</summary>
    public static event Action? QuitRequested;

    /// <summary>
    /// Seconds the audio takes to fade when <see cref="QuitAfterFade"/> asked for it: the window then closes once the
    /// fade is done, not at the end of this frame. 0 after <see cref="Quit"/>: at once.
    /// </summary>
    public static float QuitFadeSeconds { get; private set; }

    /// <summary>Ends the game after the current frame.</summary>
    public static void Quit()
    {
        QuitFadeSeconds = 0f;
        QuitRequested?.Invoke();
    }

    /// <summary>
    /// Ends the game after taking all audio down over <paramref name="seconds"/>, so a track is not cut mid-note: the
    /// scene's audio system (an <c>IQuitFade</c>) fades the mixer, and the window closes when it is silent.
    /// </summary>
    public static void QuitAfterFade(float seconds = 0.6f)
    {
        QuitFadeSeconds = MathF.Max(0f, seconds);
        QuitRequested?.Invoke();
    }

    /// <summary>
    /// Opens a web page in the player's default browser (a download page, a store, a help page). Only absolute http
    /// and https addresses: never files, programs or other schemes, so game data cannot launch anything else.
    /// </summary>
    /// <returns>False when the address is refused or no browser could be started.</returns>
    public static bool OpenUrl(Uri url)
    {
        if (!IsWebAddress(url))
        {
            return false;
        }

        if (UrlOpener is { } open)
        {
            return open(url);
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // no browser registered for the scheme
        }
        catch (PlatformNotSupportedException)
        {
            return false; // no processes here (the browser) and no UrlOpener
        }
    }

    /// <summary>
    /// Set by a host that opens pages itself instead of starting the system browser (the web host navigates its own tab).
    /// Gets only addresses <see cref="IsWebAddress"/> accepts.
    /// </summary>
    public static Func<Uri, bool>? UrlOpener { get; set; }

    /// <summary>Whether <see cref="OpenUrl"/> accepts <paramref name="url"/>.</summary>
    public static bool IsWebAddress(Uri? url) => url is { IsAbsoluteUri: true } && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp) && url.Host.Length > 0;

    /// <summary>Set by the game host when its window exists, and cleared when it closes.</summary>
    public static void SetHostWindow(IApplicationWindow? window) => _window = window;
}

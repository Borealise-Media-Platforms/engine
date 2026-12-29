// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Borealise.Engine.Core.Timing;

namespace Borealise.Engine.Platform.Web;

/// <summary>
/// A canvas on a web page as the game's window. Input comes from DOM events, drained once per frame; the browser's
/// <c>requestAnimationFrame</c> drives the frame loop, a worker timer while the tab is hidden (<see cref="RunAsync"/>
/// returns at once, the browser calls back). The
/// page owns layout: position, top-most, icon, size limits and resizability are the page's, and setting them does nothing.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class WebWindow : IGameWindow
{
    private readonly byte[] _events = new byte[(WebEvents.HeaderWords + (3 * 1024)) * 4];
    private IGameLoop? _game;
    private GameFrames? _frames;
    private TaskCompletionSource? _closed;
    private string _title;
    private bool _fullscreen;
    private bool _mouseHeld;
    private readonly GamepadRumbler _rumbler = new((place, motors) => WebInterop.Rumble(place, motors.Low, motors.High, motors.Seconds * 1000f));

    /// <summary>Hooks the canvas's events; brls.js must be imported (<see cref="ImportAsync"/>).</summary>
    /// <exception cref="InvalidOperationException">The page has no element with id <paramref name="canvasId"/>.</exception>
    public WebWindow(string canvasId, GameWindowOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!WebInterop.Init(canvasId, WebEvents.KeyCodes))
        {
            throw new InvalidOperationException($"The page has no canvas with id '{canvasId}'.");
        }

        (CanvasId, Options, _title) = (canvasId, options, options.Title);
        FixedStep = new FixedTimestep(options.FixedTimestep);
        Input.TouchScreen = WebInterop.TouchScreen();
        Poll(); // sizes are known before Load
        WebInterop.SetTitle(options.Title);
    }

    /// <summary>Imports brls.js from <paramref name="moduleUrl"/> (relative to <c>_framework/dotnet.js</c>).</summary>
    public static Task ImportAsync(string moduleUrl = "../brls.js") => JSHost.ImportAsync(WebInterop.Module, moduleUrl);

    /// <summary>The canvas's element id; the graphics device renders into it.</summary>
    public string CanvasId { get; }

    public InputState Input { get; } = new();

    public GameClock Clock { get; } = new();

    public FixedTimestep FixedStep { get; }

    public GameWindowOptions Options { get; }

    /// <summary>Text the user pasted last (browsers give it only in a paste event), or set from code.</summary>
    public string? ClipboardText
    {
        get => WebInterop.Clipboard();
        set => WebInterop.SetClipboard(value ?? "");
    }

    /// <summary>
    /// Goes to <paramref name="url"/> in this tab: a new tab is blocked unless opened in the click's own event, and the
    /// game asks after a frame (or an await). Leaving the page ends the game; the page it goes to links back.
    /// </summary>
    public static bool OpenUrl(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        WebInterop.OpenUrl(url.AbsoluteUri);
        return true;
    }

    public int FramebufferWidth { get; private set; }

    public int FramebufferHeight { get; private set; }

    public int WindowWidth { get; private set; }

    public int WindowHeight { get; private set; }

    /// <summary>The browser's safe-area-inset values.</summary>
    public Mathematics.ScreenInsets SafeInsets { get; private set; }

    /// <summary>Not asked: a page cannot ask the game before it closes.</summary>
    public Func<bool>? CloseRequested { get; set; }

    public string Title
    {
        get => _title;
        set => WebInterop.SetTitle(_title = value);
    }

    /// <summary>Windowed, or fullscreen (any other mode). Browsers enter fullscreen only from a click or key press.</summary>
    public WindowMode Mode
    {
        get => _fullscreen ? WindowMode.Fullscreen : WindowMode.Windowed;
        set => WebInterop.SetFullscreen(value != WindowMode.Windowed);
    }

    public bool Resizable { get; set; } = true;

    public bool TopMost { get; set; }

    public (int X, int Y) Position { get; set; }

    /// <summary>
    /// Starts the frame loop: <see cref="IGameLoop.Load"/> now, then a frame on each animation frame. The task completes
    /// after <see cref="Close"/> (and <see cref="IGameLoop.Unload"/>), or faults with the exception a frame threw.
    /// </summary>
    public Task RunAsync(IGameLoop game)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (_game is not null)
        {
            throw new InvalidOperationException("The window is already running.");
        }

        _game = game;
        _frames = new GameFrames(this, game);
        _closed = new TaskCompletionSource();
        game.Load(this);
        WebInterop.Start(Frame);
        return _closed.Task;
    }

    public void Close() => End(null);

    /// <summary>Uncovers the canvas: until now the page showed its own start screen over it.</summary>
    public void Started() => WebInterop.Started();

    /// <summary>Sets the canvas's CSS size; the page's layout may override it.</summary>
    public void SetSize(int width, int height) => WebInterop.SetSize(width, height);

    public void Center()
    {
    }

    public void SetIcon(IReadOnlyList<WindowIcon> images)
    {
    }

    public void SetSizeLimits(int minWidth, int minHeight, int maxWidth, int maxHeight)
    {
    }

    private void Frame(double nowMilliseconds)
    {
        if (_game is not { } game)
        {
            return;
        }

        try
        {
            if (_mouseHeld != Input.MouseIsHeld)
            {
                WebInterop.HoldMouse(_mouseHeld = Input.MouseIsHeld);
            }

            Input.BeginFrame();
            var (width, height) = (FramebufferWidth, FramebufferHeight);
            Poll();
            if ((FramebufferWidth, FramebufferHeight) != (width, height) && FramebufferWidth > 0 && FramebufferHeight > 0)
            {
                game.Resize(FramebufferWidth, FramebufferHeight);
            }

            _frames!.Run(nowMilliseconds / 1000.0);
            _rumbler.Frame(Input);
            WebInterop.SetTextEntry(Input.TextEntry, Input.TextEntryName, Input.TextEntryPassword, Input.TextEntryBounds.Y + Input.TextEntryBounds.Height); // set after the UI decided this frame; a tap then opens the keyboard
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            End(ex); // as a desktop loop does: unload, then the exception reaches whoever awaits the run
        }
    }

    private void End(Exception? error)
    {
        if (_game is not { } game)
        {
            return;
        }

        WebInterop.Stop();
        _game = null;
        try
        {
            game.Unload();
        }
        finally
        {
            if (error is null)
            {
                _closed!.TrySetResult();
            }
            else
            {
                _closed!.TrySetException(error);
            }
        }
    }

    private void Poll()
    {
        var count = WebInterop.Drain(_events);
        var words = MemoryMarshal.Cast<byte, int>(_events.AsSpan(0, count * 4));
        (FramebufferWidth, FramebufferHeight, WindowWidth, WindowHeight, _fullscreen) = (words[1], words[2], words[3], words[4], words[5] != 0);
        SafeInsets = new Mathematics.ScreenInsets(words[6], words[7], words[8], words[9]);
        WebEvents.Apply(words, Input);
    }
}

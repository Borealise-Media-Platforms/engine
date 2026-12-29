// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Diagnostics;
using System.Runtime.InteropServices;
using Borealise.Engine.Core.Timing;
using Silk.NET.Core.Contexts;
using Silk.NET.Core.Loader;
using Silk.NET.Core.Native;
using Silk.NET.GLFW;
using Silk.NET.Input;
using Silk.NET.Input.Glfw;
using Silk.NET.Maths;
using Silk.NET.Windowing;
using Silk.NET.Windowing.Glfw;

namespace Borealise.Engine.Platform;

public sealed record GameWindowOptions
{
    public string Title { get; init; } = "Borealise.Engine";
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 720;
    public bool VSync { get; init; } = true;
    public bool Resizable { get; init; } = true;

    /// <summary>Asks the graphics device for API validation (the Vulkan validation layer) so driver errors are logged. Costs performance.</summary>
    public bool GraphicsValidation { get; init; }

    public WindowMode Mode { get; init; } = WindowMode.Windowed;

    /// <summary>Size limits in screen coordinates while resizable (0 = no limit).</summary>
    public int MinWidth { get; init; }

    public int MinHeight { get; init; }

    public int MaxWidth { get; init; }

    public int MaxHeight { get; init; }

    /// <summary>Top-left position in screen coordinates; null centers the window on its monitor.</summary>
    public (int X, int Y)? Position { get; init; }

    /// <summary>Keeps the window above others (where the platform supports it).</summary>
    public bool TopMost { get; init; }

    /// <summary>Window and taskbar icon at one or more resolutions (the platform picks the closest); empty for the default.</summary>
    public IReadOnlyList<WindowIcon> Icon { get; init; } = [];

    /// <summary>Starts hidden; for automated runs that only read back pixels.</summary>
    public bool Hidden { get; init; }

    /// <summary>Creates an OpenGL 3.3 core context instead of leaving the window to Vulkan (the fallback device, <see cref="GameWindow.GLContext"/>).</summary>
    public bool OpenGL { get; init; }

    public float FixedTimestep { get; init; } = 1f / 60f;
}

/// <summary>Callbacks driven by <see cref="GameWindow.Run"/>.</summary>
public interface IGameLoop
{
    /// <summary>The window exists (a desktop one with its Vulkan surface source); create the graphics device and resources here.</summary>
    void Load(IGameWindow window);

    /// <summary>Zero or more times per frame at the fixed timestep. Physics and deterministic simulation.</summary>
    void FixedUpdate(float fixedDeltaTime);

    void Update(FrameTime time);

    /// <param name="interpolation">Fraction of a fixed step elapsed since the last <see cref="FixedUpdate"/>, for smoothing.</param>
    void Render(FrameTime time, float interpolation);

    /// <summary>
    /// After <see cref="Update"/>: the picture on the screen is still right and nothing moves. The frame is not drawn then, and a
    /// desktop window sleeps until something happens to it. Games never are, apps most of the time.
    /// </summary>
    bool Idle => false;

    /// <summary>The system lost the window's picture (another window lay over it): draw it again though nothing changed.</summary>
    void Exposed()
    {
    }

    /// <summary>Framebuffer size changed (pixels).</summary>
    void Resize(int width, int height);

    /// <summary>Release graphics resources here; the window and its surface still exist.</summary>
    void Unload();
}

/// <summary>
/// Native window (GLFW via Silk.NET) for Vulkan rendering, and the engine frame loop: pump events, advance
/// <see cref="Clock"/>, run fixed steps, update, render. The window has no graphics context: the graphics device creates
/// its surface from <see cref="VulkanSurface"/> and presents at the end of <see cref="IGameLoop.Render"/>.
/// </summary>
public sealed partial class GameWindow : IVulkanWindow, IDisposable
{
    private readonly IWindow _window;
    private readonly GameWindowOptions _options;
    private SilkInputBridge? _input;
    private GlfwGamepad? _gamepad;
    private bool _running;
    private bool _closeFromCode;
    private bool _focused = true;
    private unsafe GlfwCallbacks.WindowRefreshCallback? _refresh; // GLFW holds only its address
    private volatile bool _terminated;

    /// <exception cref="WindowCreationException">There is no display to open a window on.</exception>
    public GameWindow(GameWindowOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;

        // Explicit registration instead of reflection-based discovery, so trimming and single-file publish keep working.
        GlfwWindowing.RegisterPlatform();
        GlfwInput.RegisterPlatform();

        var silkOptions = WindowOptions.Default with
        {
            Title = options.Title,
            Size = new Vector2D<int>(options.Width, options.Height),
            VSync = options.VSync,
            WindowBorder = options.Mode is WindowMode.Borderless or WindowMode.BorderlessFullscreen ? WindowBorder.Hidden : options.Resizable ? WindowBorder.Resizable : WindowBorder.Fixed,
            TopMost = options.TopMost,
            IsVisible = !options.Hidden,
            // Vulkan: no GL context, VSync is the graphics device's present mode. GL: the context's swap interval.
            API = options.OpenGL ? new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3)) : GraphicsAPI.DefaultVulkan,
            ShouldSwapAutomatically = false,
            IsEventDriven = false,
        };

        try
        {
            _window = Window.Create(silkOptions);
        }
        catch (Exception ex) when (ex is GlfwException or FileNotFoundException or SymbolLoadingException or PlatformNotSupportedException)
        {
            throw new WindowCreationException($"No window can open here: {ex.Message}. The game needs a desktop session"
                + (OperatingSystem.IsLinux() ? " (X11 or Wayland) with its libraries (libX11, libXcursor, libXi, libXinerama, libXrandr), and glibc 2.34 or newer." : "."), ex);
        }

        Clock = new GameClock();
        FixedStep = new FixedTimestep(options.FixedTimestep);
    }

    public InputState Input { get; } = new();

    public GameClock Clock { get; }

    public FixedTimestep FixedStep { get; }

    public GameWindowOptions Options => _options;

    public double FrameWorkSeconds { get; private set; }

    /// <summary>
    /// Creates the window's Vulkan surface and names the instance extensions it needs. Available from
    /// <see cref="IGameLoop.Load"/>; null for an OpenGL window.
    /// </summary>
    public IVkSurface? VulkanSurface => _window.VkSurface;

    /// <summary>The OpenGL context when <see cref="GameWindowOptions.OpenGL"/> asked for one; available from <see cref="IGameLoop.Load"/>.</summary>
    public IGLContext? GLContext => _window.GLContext;

    /// <summary>The system clipboard as text (null before the window runs or without a keyboard).</summary>
    public string? ClipboardText
    {
        get => _input?.Clipboard;
        set
        {
            if (_input is not null)
            {
                _input.Clipboard = value;
            }
        }
    }

    public int FramebufferWidth => _window.FramebufferSize.X;

    public int FramebufferHeight => _window.FramebufferSize.Y;

    /// <summary>Client size in screen coordinates (mouse space). Differs from the framebuffer on high-DPI displays.</summary>
    public int WindowWidth => _window.Size.X;

    public int WindowHeight => _window.Size.Y;

    /// <summary>
    /// Asked when the user closes the window. Return false to keep it open (e.g. to confirm unsaved changes);
    /// <see cref="Close"/> called from code is not intercepted.
    /// </summary>
    public Func<bool>? CloseRequested { get; set; }

    public string Title
    {
        get => _window.Title;
        set => _window.Title = value;
    }

    /// <summary>Requests the loop to exit after the current frame.</summary>
    public void Close()
    {
        _closeFromCode = true;
        _window.Close();
    }

    /// <exception cref="WindowCreationException">The graphics driver has no OpenGL 3.3, or there is no Vulkan loader.</exception>
    public void Run(IGameLoop game)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (_running)
        {
            throw new InvalidOperationException("The window is already running.");
        }

        _running = true;
        if (_options.OpenGL)
        {
            ProbeOpenGL();
        }
        else if (!GlfwProvider.GLFW.Value.VulkanSupported())
        {
            throw new WindowCreationException("The Vulkan loader was not found. Install or update the graphics driver.");
        }

        _window.Initialize();
        ApplyInitialState();
        _input = new SilkInputBridge(_window.CreateInput(), Input);
        _gamepad = new GlfwGamepad(GlfwProvider.GLFW.Value);
        _window.FocusChanged += focused =>
        {
            _focused = focused;
            if (!focused)
            {
                Input.ReleaseAll();
            }
        };
        _window.FileDrop += paths => FilesDropped?.Invoke(paths);
        _window.FramebufferResize += size =>
        {
            if (size.X > 0 && size.Y > 0)
            {
                game.Resize(size.X, size.Y);
            }
        };

        game.Load(this);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var frames = new GameFrames(this, game);
            using var sleep = new PreciseSleep();
            var pacer = new FramePacer(() => stopwatch.Elapsed.TotalSeconds, sleep.Sleep);
            var hidden = false;
            var slept = 0d; // sleep that an event ended is not told to the game: what it starts moving would jump
            double Now() => stopwatch.Elapsed.TotalSeconds - slept;
            OnExposed(game.Exposed);

            // A logout or `kill` ends the game as closing its window does: it saves and tells its server it left.
            using var terminate = OperatingSystem.IsLinux() ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, Terminate) : null;
            using var interrupt = OperatingSystem.IsLinux() ? PosixSignalRegistration.Create(PosixSignal.SIGINT, Terminate) : null;
            if (OperatingSystem.IsWindows() && _window.Native?.Win32 is { } win32)
            {
                // Dragging or resizing the window holds DoEvents in Windows' modal loop: frames go on from inside it.
                WindowsMoveLoop.Attach(win32.Hwnd, () =>
                {
                    Input.BeginFrame();
                    frames.Run(Now());
                });
            }

            while (!_window.IsClosing)
            {
                var rate = DesktopFrameRate.Of(hidden, _focused, FrameRateLimit, UnfocusedFrameRateLimit, _displayRate);
                pacer.Wait(frames.Rested && rate is 0 or > MostIdleUpdates ? MostIdleUpdates : rate); // before the events, so the frame acts on fresh input
                _input?.HoldMouse();
                Input.BeginFrame();
                var began = stopwatch.Elapsed.TotalSeconds;
                if (frames.Rested && !hidden)
                {
                    GlfwProvider.GLFW.Value.WaitEventsTimeout(IdleSeconds);
                    var waited = stopwatch.Elapsed.TotalSeconds - began;
                    slept += waited < IdleSeconds * 0.95 ? Math.Max(0d, waited - (1d / 60d)) : 0d;
                    began += waited;
                }

                _window.DoEvents();
                Input.SetGamepads(_gamepad?.Read() ?? []);
                WindowsMoveLoop.ThrowIfFailed();
                ReadDisplayRate();
                if (_terminated)
                {
                    Close();
                }

                if (_window.IsClosing && !_closeFromCode && CloseRequested is { } ask && !ask())
                {
                    _window.IsClosing = false;
                }

                if (_window.IsClosing)
                {
                    break;
                }

                // X11 leaves a minimized window its size, so the framebuffer alone does not tell.
                hidden = !frames.Run(Now(), visible: _window.WindowState != WindowState.Minimized);
                _gamepad?.Rumble(Input);
                FrameWorkSeconds = hidden ? 0d : stopwatch.Elapsed.TotalSeconds - began;
            }
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                WindowsMoveLoop.Detach();
            }

            _gamepad?.Dispose();
            game.Unload();
            _running = false;
        }
    }

    /// <summary>Nothing drawn means no VSync to wait for: a mouse sends a thousand moves a second.</summary>
    private const int MostIdleUpdates = 120;

    /// <inheritdoc/>
    public event Action<IReadOnlyList<string>>? FilesDropped;

    /// <summary>An idle app still updates this often: clocks, a blinking caret, answers from the network.</summary>
    private const double IdleSeconds = 0.1;

    private unsafe void OnExposed(Action exposed)
    {
        if (_window.Native?.Glfw is { } handle)
        {
            _refresh = _ => exposed();
            GlfwProvider.GLFW.Value.SetWindowRefreshCallback((WindowHandle*)handle, _refresh);
        }
    }

    private void Terminate(PosixSignalContext signal)
    {
        if (_terminated)
        {
            return; // a second one ends the process at once
        }

        _terminated = true;

        // A loop stuck in a frame (VSync with its window hidden on Wayland) never gets to it: then the signal ends the process.
        signal.Cancel = SpinWait.SpinUntil(() => Volatile.Read(ref _closeFromCode), TimeSpan.FromSeconds(3));
    }

    /// <summary>
    /// Silk.NET goes on with the null window GLFW returns when the driver has no OpenGL 3.3, and the process dies in
    /// native code. A window that nobody sees asks first.
    /// </summary>
    private static void ProbeOpenGL()
    {
        if (OpenGLError() is { } error)
        {
            throw new WindowCreationException($"The graphics driver has no OpenGL 3.3: {error}. Install or update the graphics driver.");
        }
    }

    /// <summary>Whether a window can have the OpenGL 3.3 context of <see cref="GameWindowOptions.OpenGL"/> here.</summary>
    public static bool SupportsOpenGL() => OpenGLError() is null;

    private static unsafe string? OpenGLError()
    {
        var glfw = GlfwProvider.GLFW.Value;
        glfw.DefaultWindowHints();
        glfw.WindowHint(WindowHintBool.Visible, false);
        glfw.WindowHint(WindowHintInt.ContextVersionMajor, 3);
        glfw.WindowHint(WindowHintInt.ContextVersionMinor, 3);
        glfw.WindowHint(WindowHintBool.OpenGLForwardCompat, true);
        glfw.WindowHint(WindowHintOpenGlProfile.OpenGlProfile, OpenGlProfile.Core);
        var probe = glfw.CreateWindow(64, 64, "", null, null);
        if (probe is null)
        {
            glfw.GetError(out var description);
            glfw.DefaultWindowHints();
            return SilkMarshal.PtrToString((nint)description) ?? "no reason given";
        }

        glfw.DestroyWindow(probe);
        glfw.DefaultWindowHints();
        return null;
    }

    /// <summary>Runs <see cref="Run"/>; the task is complete when it returns.</summary>
    public Task RunAsync(IGameLoop game)
    {
        Run(game);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _input?.Dispose();
        _window.Dispose();
    }
}

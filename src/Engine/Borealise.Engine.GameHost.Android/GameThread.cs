// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Borealise.Engine.Core.Logging;
using Borealise.Engine.Graphics.OpenGL;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Platform;

namespace Borealise.Engine.GameHost;

/// <summary>
/// The game's own thread: it starts the game once the first window exists and runs a frame after another. Android
/// takes the window away whenever the app leaves the screen; <see cref="WindowDestroyed"/> waits until this thread has
/// let go of it (<see cref="VulkanGraphicsDevice.ReleaseSurface"/>, <see cref="EglContext.ReleaseWindow"/> on OpenGL ES), and the game pauses until the next window comes,
/// or with <see cref="Application.RunInBackground"/> goes on updating without drawing (a framebuffer of no area).
/// </summary>
internal sealed class GameThread(Func<string> prepare, AndroidInput input, GameView view, Action<int> exited)
{
    private readonly object _lock = new(); // with Monitor.Wait, so not a Lock
    private readonly Thread _thread = new(static state => ((GameThread)state!).Run()) { Name = "Game", IsBackground = true };
    private nint _window; // ANativeWindow*, owned by the activity
    private int _width, _height;
    private (int Left, int Top, int Right, int Bottom) _insets; // the screen's pixels
    private bool _windowChanged, _sizeChanged, _release, _holdsWindow, _quit;
    private VulkanGraphicsDevice? _device;

    private const int BackgroundFrameMs = 50; // 20 updates a second off the screen: enough to stream music and keep the session

    public void Start() => _thread.Start(this);

    public void WindowCreated(nint window)
    {
        lock (_lock)
        {
            (_window, _windowChanged) = (window, true);
            Monitor.PulseAll(_lock);
        }
    }

    public void WindowResized(int width, int height)
    {
        lock (_lock)
        {
            (_width, _height, _sizeChanged) = (width, height, true);
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>What the camera and the corners take from the window's edges.</summary>
    public void SafeInsets(int left, int top, int right, int bottom)
    {
        lock (_lock)
        {
            (_insets, _sizeChanged) = ((left, top, right, bottom), true);
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>Returns once the game no longer uses the window, so the activity may release it.</summary>
    public void WindowDestroyed()
    {
        lock (_lock)
        {
            _windowChanged = false; // one the game has not taken yet is gone too
            _release = _holdsWindow;
            Monitor.PulseAll(_lock);
            while (_release && _thread.IsAlive)
            {
                Monitor.Wait(_lock, 100);
            }

            _window = 0;
        }
    }

    /// <summary>Waits for the game to end after <see cref="Quit"/>.</summary>
    public void Join(TimeSpan timeout) => _thread.Join(timeout);

    public void Quit()
    {
        lock (_lock)
        {
            _quit = true;
            Monitor.PulseAll(_lock);
        }
    }

    private void Run()
    {
        // Here, not on the UI thread: the first start and every update copy the whole game out of the APK. Before the
        // window, so that leaving the app meanwhile has nothing to wait for.
        string baseDirectory;
        try
        {
            baseDirectory = prepare();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Android.Util.Log.Error(LogcatSink.Tag, $"The game's files could not be copied (is the phone full?): {ex.Message}");
            exited(1);
            return;
        }

        // Wait for the first window and its size: the device is made on it.
        nint window;
        lock (_lock)
        {
            while ((_window == 0 || _width == 0) && !_quit)
            {
                Monitor.Wait(_lock);
            }

            if (_quit)
            {
                return;
            }

            (window, _windowChanged, _sizeChanged, _holdsWindow) = (_window, false, false, true);
        }

        using var hub = new LogHub().AddSink(new LogcatSink());
        using var sentry = GameHost.SentryReporting.Start(hub); // also Sentry's Android SDK: Java and native crashes
        using var surface = new NativeWindowSurface(window);
        HostedWindow? hosted = null;
        EglContext? egl = null; // instead of Vulkan on phones without Vulkan 1.3
        var exitCode = 0;
        Task<int>? game = null;
        try
        {
            game = GameStartup.RunAsync([], baseDirectory, hub, tools: null, _ => surface,
                options =>
                {
                    hosted = new HostedWindow(options, surface);
                    hosted.Input.TouchScreen = true;
                    hosted.CloseAsked += Quit;
                    hosted.ClipboardWritten += view.Copy;
                    Resize(hosted);
                    return hosted;
                },
                device => _device = device,
                gameWindow =>
                {
                    egl = new EglContext(window);
                    return OpenGLGraphicsDevice.Create(egl.GetProcAddress, egl.SwapBuffers, gameWindow.FramebufferWidth, gameWindow.FramebufferHeight);
                });
            if (!game.IsCompleted && hosted is not null)
            {
                Frames(hosted, surface, egl);
                hosted.Stop();
            }

            exitCode = game.GetAwaiter().GetResult();
        }
        finally
        {
            egl?.Dispose();
            lock (_lock)
            {
                (_release, _holdsWindow) = (false, false); // nothing holds the window any more
                Monitor.PulseAll(_lock);
            }

            exited(game is null ? 1 : exitCode);
        }
    }

    /// <summary>The window in density-independent pixels, as a HiDPI desktop window: the UI and touch use those.</summary>
    private void Resize(HostedWindow hosted)
    {
        hosted.Resize((int)MathF.Round(_width / input.Density), (int)MathF.Round(_height / input.Density), _width, _height);
        hosted.SafeInsets = new Mathematics.ScreenInsets(_insets.Left / input.Density, _insets.Top / input.Density, _insets.Right / input.Density, _insets.Bottom / input.Density);
    }

    private void Frames(HostedWindow hosted, NativeWindowSurface surface, EglContext? egl)
    {
        var clock = Stopwatch.StartNew();
        var paused = false;
        while (true)
        {
            lock (_lock)
            {
                if (_release)
                {
                    _device?.ReleaseSurface();
                    egl?.ReleaseWindow();
                    hosted.Resize(0, 0, 0, 0); // as a minimized desktop window: updates go on, nothing renders or lays out
                    (_release, _holdsWindow, paused) = (false, false, true);
                    Monitor.PulseAll(_lock);
                }

                while (paused && !_windowChanged && !_quit)
                {
                    if (Application.RunInBackground)
                    {
                        Monitor.Wait(_lock, BackgroundFrameMs);
                        break; // a frame that updates without drawing
                    }

                    Monitor.Wait(_lock);
                }

                if (_quit)
                {
                    return;
                }

                if (_windowChanged)
                {
                    (surface.Window, _windowChanged, _holdsWindow, paused) = (_window, false, true, false);
                    egl?.SetWindow(_window);
                    _sizeChanged = true; // the framebuffer had no area while away
                }

                if (_sizeChanged)
                {
                    Resize(hosted);
                    _sizeChanged = false;
                }
            }

            input.Drain(hosted);
            hosted.Frame(clock.Elapsed.TotalSeconds);
            input.Rumble(hosted.Input);
            view.ShowKeyboard(hosted.Input.TextEntry, hosted.Input.TextEntryPassword, (hosted.Input.TextEntryBounds.Y + hosted.Input.TextEntryBounds.Height) * input.Density);
        }
    }
}

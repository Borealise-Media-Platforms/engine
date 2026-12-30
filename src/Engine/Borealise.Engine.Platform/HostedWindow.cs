// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Timing;
using Silk.NET.Core.Contexts;

namespace Borealise.Engine.Platform;

/// <summary>
/// A game view inside someone else's window: a UI toolkit (the editor's Avalonia shell) owns the native window, its
/// events and the frame pacing, and drives the game through this. The host reports input as it comes
/// (<see cref="Post"/>; applied at the start of the next frame, as <see cref="GameWindow"/> pumps its events), the
/// view's size (<see cref="Resize"/>) and calls <see cref="Frame"/> when it wants one. Window placement belongs to the
/// host, so <see cref="Mode"/>, size and position changes are ignored here.
/// </summary>
public sealed class HostedWindow(GameWindowOptions options, IVkSurface? surface) : IVulkanWindow
{
    private readonly List<Action<InputState>> _events = [];
    private HostedGamepad? _gamepad;
    private IGameLoop? _game;
    private GameFrames? _frames;
    private TaskCompletionSource? _stopped;
    private string _title = options.Title;

    public InputState Input { get; } = new();

    public GameClock Clock { get; } = new();

    public FixedTimestep FixedStep { get; } = new(options.FixedTimestep);

    public GameWindowOptions Options => options;

    public IVkSurface? VulkanSurface => surface;

    /// <summary>The host's clipboard text, as the host last read it; setting it raises <see cref="ClipboardWritten"/>.</summary>
    public string? ClipboardText
    {
        get => HostClipboard;
        set
        {
            HostClipboard = value;
            ClipboardWritten?.Invoke(value ?? "");
        }
    }

    /// <summary>What the host's clipboard holds (it refreshes this, e.g. before passing on a paste shortcut).</summary>
    public string? HostClipboard { get; set; }

    public event Action<string>? ClipboardWritten;

    public int FramebufferWidth { get; private set; }

    public int FramebufferHeight { get; private set; }

    public int WindowWidth { get; private set; }

    public int WindowHeight { get; private set; }

    /// <summary>Told by the host.</summary>
    public Mathematics.ScreenInsets SafeInsets { get; set; }

    public Func<bool>? CloseRequested { get; set; }

    /// <summary>The game asked to close (<see cref="Close"/>): the host closes its window.</summary>
    public event Action? CloseAsked;

    public event Action<string>? TitleChanged;

    public string Title
    {
        get => _title;
        set
        {
            _title = value;
            TitleChanged?.Invoke(value);
        }
    }

    public bool IsRunning => _game is not null;

    public WindowMode Mode { get => WindowMode.Windowed; set { } }

    public bool Resizable { get => true; set { } }

    public bool TopMost { get => false; set { } }

    public (int X, int Y) Position { get => (0, 0); set { } }

    /// <summary>The view's size: <paramref name="width"/> by <paramref name="height"/> in mouse coordinates, the framebuffer in pixels.</summary>
    public void Resize(int width, int height, int framebufferWidth, int framebufferHeight)
    {
        var changed = framebufferWidth != FramebufferWidth || framebufferHeight != FramebufferHeight;
        (WindowWidth, WindowHeight, FramebufferWidth, FramebufferHeight) = (width, height, framebufferWidth, framebufferHeight);
        if (changed && _game is not null && framebufferWidth > 0 && framebufferHeight > 0)
        {
            _game.Resize(framebufferWidth, framebufferHeight);
        }
    }

    /// <summary>A desktop host whose window hands on no gamepad (the editor's): one is read here, through GLFW.</summary>
    public bool ReadsGamepad { get; init; }

    /// <summary>An input event from the host (a key, the mouse, text), applied at the start of the next frame.</summary>
    public void Post(Action<InputState> inputEvent) => _events.Add(inputEvent);

    /// <summary>Loads <paramref name="game"/>; the host then calls <see cref="Frame"/>. The task completes at <see cref="Stop"/>.</summary>
    public Task RunAsync(IGameLoop game)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (_game is not null)
        {
            throw new InvalidOperationException("The view is already running.");
        }

        _stopped = new TaskCompletionSource();
        game.Load(this);
        (_game, _frames) = (game, new GameFrames(this, game));
        return _stopped.Task;
    }

    /// <summary>Runs one frame at <paramref name="nowSeconds"/> (a monotonic clock); false when nothing was rendered.</summary>
    public bool Frame(double nowSeconds)
    {
        if (_frames is null)
        {
            return false;
        }

        Input.BeginFrame();
        foreach (var inputEvent in _events)
        {
            inputEvent(Input);
        }

        _events.Clear();
        if (ReadsGamepad)
        {
            Input.SetGamepads((_gamepad ??= new HostedGamepad()).Read());
        }

        var ran = _frames.Run(nowSeconds);
        _gamepad?.Rumble(Input);
        return ran;
    }

    /// <summary>The host's window is closing: asks <see cref="CloseRequested"/>; false keeps it open.</summary>
    public bool MayClose() => CloseRequested?.Invoke() ?? true;

    /// <summary>Unloads the game (its graphics resources); the native window must still exist.</summary>
    public void Stop()
    {
        if (_game is { } game)
        {
            (_game, _frames) = (null, null);
            _gamepad?.Dispose();
            game.Unload();
            _stopped?.TrySetResult();
        }
    }

    public void Close() => CloseAsked?.Invoke();

    public void SetSize(int width, int height)
    {
    }

    public void Center()
    {
    }

    public void SetIcon(IReadOnlyList<WindowIcon> images)
    {
    }

    public void SetSizeLimits(int minWidth, int minHeight, int maxWidth, int maxHeight)
    {
    }
}

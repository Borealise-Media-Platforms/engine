// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-30.

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using MNVTEngine.Graphics.Vulkan;
using MNVTEngine.Platform;

namespace MNVTEngine.Editor.Shell;

/// <summary>
/// The editor's main window: the shell's own parts around the engine's view (<see cref="EngineView"/>), which runs the
/// ImGui workspace. The engine starts when the view's native window exists and is unloaded before it goes; frames come
/// with the shell's animation frames, so the UI thread draws both.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The surface lives from the view's native window to its destruction (Start, Stop).")]
internal sealed class ShellWindow : Window
{
    private readonly IGameLoop _game;
    private readonly GameWindowOptions _options;
    private readonly EngineView _view = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private NativeWindowSurface? _surface;
    private HostedWindow? _engine;
    private bool _closing;

    public ShellWindow(IGameLoop game, GameWindowOptions options)
    {
        (_game, _options) = (game, options);
        Title = options.Title;
        (Width, Height) = (options.Width, options.Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _view;
        _view.NativeCreated += Start;
        _view.NativeDestroying += Stop;
        _view.ReadClipboard = async () => Clipboard is { } clipboard ? await clipboard.TryGetTextAsync().ConfigureAwait(true) : null;
    }

    /// <summary>Graphics could not start: the reason, for the caller to report.</summary>
    public Exception? StartFailure { get; private set; }

    private void Start(nint native)
    {
        try
        {
            _surface = new NativeWindowSurface(native);
            _engine = new HostedWindow(_options, _surface);
            _view.Engine = _engine;
            _view.UpdateSize();
            _engine.TitleChanged += title => Title = title;
            _engine.CloseAsked += () =>
            {
                _closing = true;
                Close();
            };
            _engine.ClipboardWritten += text => _ = Clipboard?.SetTextAsync(text);
            _ = _engine.RunAsync(_game);
            RequestAnimationFrame(Frame);
        }
        catch (MNVTEngine.Graphics.GraphicsInitializationException ex)
        {
            StartFailure = ex;
            _closing = true;
            Close();
        }
    }

    private void Frame(TimeSpan _)
    {
        if (_engine is not { IsRunning: true } engine)
        {
            return;
        }

        engine.Frame(_clock.Elapsed.TotalSeconds);
        RequestAnimationFrame(Frame);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!_closing && _engine is { } engine && !engine.MayClose())
        {
            e.Cancel = true; // unsaved changes: the editor asks first, and closes itself when told to
        }
    }

    private void Stop()
    {
        _engine?.Stop();
        _view.Engine = null;
        _surface?.Dispose();
        _surface = null;
    }
}

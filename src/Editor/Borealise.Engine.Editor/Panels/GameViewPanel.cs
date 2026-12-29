// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using ImGuiNET;
using Microsoft.Extensions.Logging;
using Borealise.Engine.DebugUI;
using Borealise.Engine.DebugUI.ImGuiBackend;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// The active scene through its main camera, as the player would see it. While playing, keyboard and mouse are
/// forwarded to the game only when this panel has focus; mouse coordinates are relative to the view.
/// In Play Mode the game's debug overlay (its own ImGui context) draws into the view: F1-F6 while the view has focus.
/// </summary>
internal sealed class GameViewPanel : IDisposable
{
    private readonly EditorContext _context;
    private readonly ViewTarget _view;
    private Vector2 _origin;
    private float _scale = 1f; // the surface's pixels to a unit of its mouse
    private GameFrame _frame = GameScreen.Free.Fit(1, 1);
    private bool _focused;
    private bool _hovered;
    private bool _visible;
    private int _focusFrames;
    private DebugOverlay? _overlay;
    private DebugTextRenderer? _debugText;
    private UI.UIContext? _phone;
    private readonly InputState _noInput = new();

    public GameViewPanel(EditorContext context)
    {
        _context = context;
        _view = new ViewTarget(context, "GameView");
    }

    /// <summary>The screen the game is shown on.</summary>
    public GameScreen Screen { get; set; } = GameScreen.Free;

    /// <summary>How it fits into the view now.</summary>
    public GameFrame Frame => _frame;

    public void Draw()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, System.Numerics.Vector2.Zero);
        var visible = ImGui.Begin(EditorWindows.Title("Game"));
        ImGui.PopStyleVar();
        _visible = visible;
        _focused = visible && ImGui.IsWindowFocused();
        _context.CenterDockId = ImGui.GetWindowDockID();
        if (visible)
        {
            var size = ImGui.GetContentRegionAvail();
            _view.Request((int)size.X, (int)size.Y);
            (_frame, _scale) = (GameScreen.Free.Fit((int)size.X, (int)size.Y), 1f);
            _origin = ImGui.GetCursorScreenPos().ToEngine();
            Gui.Image(_view.Id, _view.Target, size);
            _hovered = ImGui.IsItemHovered();
            if (_context.PlayMode.IsPlaying && !_focused)
            {
                ImGui.SetCursorScreenPos(_origin.ToSys() + new System.Numerics.Vector2(8f, 8f));
                Gui.Muted("Click to give the game keyboard focus");
            }
        }

        ImGui.End();
    }

    /// <summary>
    /// The shell's Game tab: the view fills the engine's surface (no ImGui window); it has focus when the surface has.
    /// </summary>
    public void DrawDirect(int width, int height, bool focused)
    {
        (_visible, _focused, _hovered, _origin) = (true, focused, focused, Vector2.Zero);
        _scale = _context.Window.WindowWidth > 0 ? (float)width / _context.Window.WindowWidth : 1f;
        _frame = Screen.Fit(width, height, _scale);
        _view.Request(_frame.Width, _frame.Height, smooth: !_frame.IsExact);
    }

    /// <summary>Another shell tab is shown: the view is not rendered and the game gets no input.</summary>
    public void Hide() => _visible = _focused = _hovered = false;

    /// <summary>The rendered view, for the shell's Game tab to show.</summary>
    public Graphics.RenderTarget2D Target => _view.Target;

    /// <summary>True once after <see cref="Focus"/> (Play pressed): the shell brings its Game tab forward.</summary>
    public bool TakeFocusRequest()
    {
        var requested = _focusFrames > 0;
        _focusFrames = 0;
        return requested;
    }

    /// <summary>Copies window input into the game's input state, then lets the debug overlay take its share. Call before ticking Play Mode.</summary>
    public void FeedInput()
    {
        var game = _context.PlayMode.Input;
        game.BeginFrame();
        _context.PlayMode.ViewportSize = _frame.Window;
        _context.PlayMode.PixelsPerPoint = _frame.PixelsPerPoint;
        _context.PlayMode.SafeInsets = Screen.Insets;
        if (_context.PlayMode.PlayScene is { } scene)
        {
            foreach (var camera in scene.World.Pool<Borealise.Engine.Camera>().Components)
            {
                camera.PixelsPerPoint = _frame.PixelsPerPoint; // as the game's own window does
            }
        }

        UpdateOverlay();
        if (!_context.PlayMode.IsPlaying || !_focused)
        {
            game.ReleaseAll();
            CopyRumble(game);
            _overlay?.BeginFrame();
            return;
        }

        CopyInput(game);
        CopyRumble(game);
        _overlay?.BeginFrame();
    }

    /// <summary>The overlay lives exactly as long as a play session with diagnostics.</summary>
    private void UpdateOverlay()
    {
        var diagnostics = _context.PlayMode.Diagnostics;
        if (_overlay is not null && (diagnostics is null || !ReferenceEquals(_overlay.Diagnostics, diagnostics)))
        {
            _overlay.Dispose();
            _overlay = null;
        }

        if (_overlay is null && diagnostics is not null)
        {
            _overlay = new DebugOverlay(_context.Logger);
            _overlay.Load(new RuntimeOverlayContext(
                _context.Device, _context.Renderer, diagnostics, _context.PlayMode.Input,
                () => new OverlayDisplay(Math.Max(1, (int)_frame.Window.X), Math.Max(1, (int)_frame.Window.Y), _frame.PixelsPerPoint),
                () => _context.PlayMode.PlayScene,
                Platform.SystemFonts.Text,
                _context.Logs,
                Path.Combine(_context.Session.Project.RootDirectory, "Library", "Editor", "game-debug-ui.ini")));
        }
    }

    /// <summary>The window has the gamepads, and the game says how they shake.</summary>
    private void CopyRumble(InputState game)
    {
        for (var place = 0; place < InputState.MaxGamepads; place++)
        {
            var motors = game.Gamepads[place].Motors;
            _context.Window.Input.Gamepads[place].Rumble(motors.Low, motors.High, motors.Seconds);
        }
    }

    private void CopyInput(InputState game)
    {
        var window = _context.Window.Input;
        foreach (var key in Enum.GetValues<Key>())
        {
            game.SetKey(key, window.IsKeyDown(key));
        }

        foreach (var button in Enum.GetValues<MouseButton>())
        {
            game.SetMouseButton(button, window.IsMouseButtonDown(button));
        }

        game.SetGamepads(window.GamepadReadings);
        game.SetMousePosition(_frame.ToGame((window.MousePosition - _origin) * _scale));
        if (_hovered)
        {
            game.AddScroll(window.ScrollDelta);
        }

        foreach (var c in window.TextInput)
        {
            game.AddText(c);
        }
    }

    public void Render()
    {
        if (!_visible)
        {
            return; // tab hidden behind another panel
        }

        _view.EnsureSize();
        if (_context.PlayMode.TakeFreshScene())
        {
            _context.Device.SetRenderTarget(_view.Target);
            _context.Device.Clear(Color.Black); // the play scene switched this frame and has not run yet
            return;
        }

        var diagnostics = _context.PlayMode.Diagnostics;
        var gpu = diagnostics?.GpuTimer;
        diagnostics?.SceneRendering();
        using (new Graphics.GpuScope(gpu, "Scene"))
        {
            if (_context.PlayMode.IsPlaying || !_context.Session.InPrefab) // a prefab open by itself has no camera to be seen by
            {
                _context.SceneRenderer.Render(_context.ActiveScene, _view.Target.Width, _view.Target.Height, _view.Target);
            }
            else
            {
                _context.Device.SetRenderTarget(_view.Target);
                _context.Device.Clear(Color.Black);
            }
        }

        if (_context.PlayMode.PlayScene is { } playing && UI.UISystem.For(playing) is { } ui)
        {
            using var sample = Core.Diagnostics.Profiler.Sample("UI");
            _context.Device.SetRenderTarget(_view.Target);
            ui.Render(_context.GameUI, _view.Target.Width, _view.Target.Height);
        }

        DrawPhone();
        if (diagnostics is not null)
        {
            var view = _context.ActiveScene.MainCamera is { } main ? SceneRenderer.CreateView(main, _view.Target.Width, _view.Target.Height) : null;
            (_debugText ??= new DebugTextRenderer(_context.Renderer)).Render(diagnostics.DrawBuffer.Commands, view, _view.Target.Width, _view.Target.Height, _view.Target);
        }

        diagnostics?.SceneRendered();
        if (_overlay is not null)
        {
            using var sample = Core.Diagnostics.Profiler.Sample("Debug Overlay");
            using var gpuScope = new Graphics.GpuScope(gpu, "Debug Overlay");
            var camera = _context.ActiveScene.MainCamera is { } main ? SceneRenderer.CreateView(main, _view.Target.Width, _view.Target.Height) : null;
            _overlay.Render(camera, _view.Target);
        }
    }

    /// <summary>The camera in the shown phone's screen and its strip for gestures, over everything, as they are there.</summary>
    private void DrawPhone()
    {
        if (Screen.Insets == default || _context.PlayMode.UIServices is null)
        {
            return;
        }

        var (window, upright) = (_frame.Window, _frame.Window.Y > _frame.Window.X);
        if (_phone is null)
        {
            _phone = new UI.UIContext(_context.PlayMode.UIServices!.DefaultFont);
            _phone.Root.AddChild(new UI.UIElement { Name = "Camera", BackgroundColor = Color.Black, CornerRadius = 12f, Width = 24f, Height = 24f });
            _phone.Root.AddChild(new UI.UIElement { Name = "Strip", BackgroundColor = new Color(1f, 1f, 1f, 0.6f), CornerRadius = 2f, Width = 130f, Height = 4f });
        }

        var (camera, strip) = (_phone.Root.Children[0], _phone.Root.Children[1]);
        (camera.Left, camera.Top) = upright ? ((window.X / 2f) - 12f, 9f) : (9f, (window.Y / 2f) - 12f);
        (strip.Left, strip.Top) = ((window.X / 2f) - 65f, window.Y - 10f);
        _phone.Update(_noInput.ForUI, window, _frame.PixelsPerPoint, 0f);
        _context.Device.SetRenderTarget(_view.Target);
        _context.GameUI.Render(_phone, _view.Target.Width, _view.Target.Height);
    }

    /// <summary>Ends the play session's diagnostics frame (after the Game view rendered, even when it is hidden).</summary>
    public void EndDiagnosticsFrame()
    {
        if (_context.PlayMode is { Diagnostics: { } diagnostics, AdvancedThisFrame: true } play)
        {
            diagnostics.EndFrame(play.Time);
        }
    }

    /// <summary>Brings the Game tab to front on its next draw (works even before the window first exists).</summary>
    public void Focus() => _focusFrames = 5;

    /// <summary>
    /// Applies a pending <see cref="Focus"/>. Call after all panels are drawn: focusing by name selects the docked tab.
    /// Repeated for a few frames because on startup new windows take focus as they appear and docking settles later.
    /// </summary>
    public void ApplyPendingFocus()
    {
        if (_focusFrames > 0)
        {
            ImGui.SetWindowFocus(EditorWindows.Id("Game"));
            _focusFrames--;
        }
    }

    public void Dispose()
    {
        _overlay?.Dispose();
        _debugText?.Dispose();
        _phone?.Dispose();
        _view.Dispose();
    }
}

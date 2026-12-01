// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using MNVTEngine.Graphics.Vulkan;
using MNVTEngine.Platform;

namespace MNVTEngine.Editor.Shell;

/// <summary>
/// The editor's main window: the menus and the toolbar on top, the layout tabs down the left, the status line at the
/// bottom, and in the middle the engine's view (<see cref="EngineView"/>), which runs the ImGui panels. The shell's parts
/// follow the editor's state a few times a second. The engine starts when the view's native window exists and is unloaded before it goes; frames come
/// from the dispatcher below input (<see cref="NextFrame"/>), so the UI thread draws both.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The surface lives from the view's native window to its destruction (Start, Stop).")]
internal sealed class ShellWindow : Window
{
    private const double ChromeSeconds = 0.1;

    private readonly EditorApp _game;
    private readonly Dictionary<string, Window> _dialogs = [];
    private readonly GameWindowOptions _options;
    private readonly EngineView _view = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly ShellToolbar _toolbar;
    private readonly LayoutTabs _layouts;
    private readonly StatusBar _status = new();
    private readonly Properties.PropertiesPanel _properties;
    private readonly Structure.StructurePanel _structure;
    private readonly TransformBar _transform;
    private readonly Docking.PanelTabs _bottom = new();
    private readonly Docking.CenterTabs _center;
    private readonly Docking.SceneBar _sceneBar;
    private string _layout = "Default";
    private double _chromeAt;
    private NativeWindowSurface? _surface;
    private HostedWindow? _engine;
    private bool _closing;

    public ShellWindow(EditorApp game, GameWindowOptions options)
    {
        (_game, _options) = (game, options);
        game.Hosted = true;
        // Scene and Game fill the engine's surface; Tools is the ImGui workspace with the editors not yet in the shell.
        _center = new Docking.CenterTabs(
            _view,
            [(Icons.Box, "Scene", ShellSurface.Scene), (Icons.Gamepad2, "Game", ShellSurface.Game), (Icons.LayoutTemplate, "Tools", ShellSurface.Workspace)],
            surface => game.ShellSurfaceView = surface,
            _sceneBar = new Docking.SceneBar(game));
        var scripts = new Code.ScriptEditorView(game);
        _center.Add(scripts);
        _center.Add(new Animator.AnimatorView(game));
        _center.Add(new UIEditor.UIEditorView(game));
        _center.Add(new Extensions.ExtensionWindowsView(game));
        game.ShellOpenScript = scripts.Open;
        _bottom.Add(new Assets.ProjectView(game, _view));
        _bottom.Add(new Logs.ConsoleView(game));
        _bottom.Add(new Diagnostics.ProfilerView(game));
        _bottom.Add(new Mixing.MixerView(game));
        _bottom.Add(new Diagnostics.ScriptDebuggerView(game));
        if (game.ShellFocus is { } focus && !_bottom.Focus(focus) && !_center.Focus(focus))
        {
            Opened += (_, _) => ShowDialog(focus);
        }

        game.ShellWindows = ShowDialog;
        game.ShellOwned.UnionWith(["Scene", "Hierarchy", "Game", .. _bottom.Panels.Select(p => p.Title), .. _center.Panels.Select(p => p.Title)]); // before the editor loads its layout
        Title = options.Title;
        (Width, Height) = (options.Width, options.Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = ShellTheme.ChromeDark;
        _toolbar = new ShellToolbar(game);
        _properties = new Properties.PropertiesPanel(game);
        _structure = new Structure.StructurePanel(game);
        _transform = new TransformBar(game);
        _layouts = new LayoutTabs(name =>
        {
            _layout = name;
            game.ShellLayout(name);
        });
        var root = new DockPanel();
        var menu = ShellMenu.Build(game.ShellMenus, game.Shell);
        DockPanel.SetDock(menu, Dock.Top);
        DockPanel.SetDock(_toolbar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        DockPanel.SetDock(_layouts, Dock.Left);
        DockPanel.SetDock(_properties, Dock.Right);
        DockPanel.SetDock(_structure, Dock.Left);
        DockPanel.SetDock(_transform, Dock.Bottom);
        // The engine's view over the bottom dock, with a splitter between them.
        var center = new Grid { RowDefinitions = new RowDefinitions("*,4,240") };
        var splitter = new GridSplitter { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Rows };
        Grid.SetRow(splitter, 1);
        Grid.SetRow(_bottom, 2);
        center.Children.AddRange([_center, splitter, _bottom]);
        root.Children.AddRange([menu, _toolbar, _status, _transform, _layouts, _structure, _properties, center]);
        Content = root;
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
            NextFrame();
        }
        catch (MNVTEngine.Graphics.GraphicsInitializationException ex)
        {
            StartFailure = ex;
            _closing = true;
            Close();
        }
    }

    /// <summary>
    /// The engine's frames run on their own, not on the shell's animation frames: those wait for Avalonia's compositor,
    /// which with the engine's present in the same tick came only every other vblank (30 fps). A frame is queued below
    /// input, so the shell's input, layout and drawing go first, and the engine's vsync'd present paces the loop.
    /// </summary>
    private void NextFrame() => Avalonia.Threading.Dispatcher.UIThread.Post(Frame, Avalonia.Threading.DispatcherPriority.Background);

    private void Frame()
    {
        if (_engine is not { IsRunning: true } engine)
        {
            return;
        }

        var now = _clock.Elapsed.TotalSeconds;
        _game.ShellEngineFocused = _view.IsKeyboardFocusWithin;
        engine.Frame(now);
        if (_game.ShellTakeGameFocus())
        {
            _center.Focus(ShellSurface.Game);
        }

        _bottom.FrameSelected();
        _center.FrameSelected();
        if (now >= _chromeAt && _game.ShellState is { } state)
        {
            _chromeAt = now + ChromeSeconds;
            _toolbar.Show(state);
            _status.Show(state);
            _properties.Show();
            _structure.Show();
            _transform.Show(state);
            _layouts.Show(_game.ShellLayouts, _layout);
            _bottom.ShowSelected();
            _center.Refresh();
            if (_sceneBar.IsVisible)
            {
                _sceneBar.Show();
            }
        }

        NextFrame();
    }

    /// <summary>The shell's own windows, one of each: a second request brings the open one forward.</summary>
    private bool ShowDialog(string name)
    {
        if (_dialogs.TryGetValue(name, out var open))
        {
            open.Activate();
            return true;
        }

        Window? dialog = name switch
        {
            "About" => new Dialogs.AboutDialog(),
            "Preferences" => new Dialogs.PreferencesDialog(_game.ShellContext),
            "Diagnostics" => new Dialogs.DiagnosticsDialog(_game.ShellContext),
            "Build Settings" => new Dialogs.BuildDialog(_game),
            "Import Package" => new Dialogs.PackageDialog(_game.ShellPackageSession()),
            _ => null,
        };
        if (dialog is null)
        {
            return false;
        }

        _dialogs[name] = dialog;
        dialog.Closed += (_, _) => _dialogs.Remove(name);
        dialog.Show(this);
        return true;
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

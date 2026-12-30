// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Borealise.Engine.Graphics.Vulkan;
using Borealise.Engine.Platform;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The editor's main window: the menus and the toolbar on top, the side panels down the left (<see cref="Docking.SideTabs"/>),
/// Properties on the right, the status line at the bottom, and in the middle the centre tabs over the engine's view
/// (<see cref="EngineView"/>) with the bottom dock under them. The shell's parts
/// follow the editor's state a few times a second. The engine starts when the view's native window exists and is unloaded before it goes; frames come
/// from the dispatcher below input (<see cref="NextFrame"/>), so the UI thread draws both.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The surface lives from the view's native window to its destruction (Start, Stop).")]
internal sealed partial class ShellWindow : Window, Docking.ICommitsTyped
{
    private const double ChromeSeconds = 0.1;

    private readonly EditorApp _game;
    private readonly Dictionary<string, Window> _dialogs = [];
    private readonly GameWindowOptions _options;
    private readonly EngineView _view = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Border _keyboardRest = new() { Focusable = true, Height = 0 }; // where the keyboard goes for a moment, see CommitTyped
    private readonly ShellToolbar _toolbar;
    private readonly Docking.SideTabs _side = new();
    private readonly StatusBar _status = new();
    private readonly Properties.PropertiesPanel _properties;
    private readonly Docking.PanelTabs _bottom = new();
    private readonly Docking.CenterTabs _center;
    private readonly Docking.SceneBar _sceneBar;
    private readonly Docking.GameBar _gameBar;
    private readonly Border _playFrame; // the view is a native window: a sign can only be around it
    private readonly Grid _middle = new() { ClipToBounds = true, RowDefinitions = new RowDefinitions("*,4,240") };
    private readonly GridSplitter _splitter = new() { Background = ShellTheme.Line, ResizeDirection = GridResizeDirection.Rows };
    private Control _menu = null!;
    private double _chromeAt;
    private NativeWindowSurface? _surface;
    private HostedWindow? _engine;
    private bool _closing;
    private IDisposable? _wait; // for the next frame, with fewer of them than the screen shows (EditorPreferences.FramesNow)

    public ShellWindow(EditorApp game, GameWindowOptions options)
    {
        (_game, _options) = (game, options);
        game.Hosted = true;
        // Scene and Game fill the engine's surface.
        _center = new Docking.CenterTabs(
            _view,
            [(Icons.Box, "Scene", ShellSurface.Scene), (Icons.Gamepad2, "Game", ShellSurface.Game)],
            surface => game.ShellSurfaceView = surface,
            _sceneBar = new Docking.SceneBar(game),
            _gameBar = new Docking.GameBar(game))
        {
            Preferences = () => game.ShellContext?.Preferences,
            Shortcut = RunShortcut,
            Guard = (drafts, close) => game.GuardDrafts(drafts, close),
        };
        var scripts = new Code.ScriptEditorView(game);
        _center.Add(scripts);
        _center.Add(new Animator.AnimatorView(game));
        _center.Add(new Conversations.ConversationView(game));
        _center.Add(new UIEditor.UIEditorView(game));
        _center.Add(new Tiles.TileSetView(game));
        _center.Add(new Sheets.SpriteCutView(game));
        _center.Add(new Sprites.SpriteAnimationView(game));
        _center.Add(new InputMaps.InputActionsView(game));
        game.ShellFocusScene = () => _view.Focus();
        game.ShellShowScene = () => _center.Focus(ShellSurface.Scene);
        game.ShellOpenScript = scripts.Open;
        game.ShellOpenScriptAt = scripts.Open;
        _bottom.Add(new Assets.ProjectView(game, _view));
        _bottom.Add(new Logs.ConsoleView(game));
        _bottom.Add(new Timeline.TimelineView(game));
        _bottom.Add(new Mixing.MixerView(game));
        _bottom.Add(new Diagnostics.ScriptDebuggerView(game));
        _side.Add(new Structure.StructurePanel(game));
        _side.Add(new Extensions.ExtensionWindowsView(game));
        _side.Add(new Diagnostics.ProfilerView(game));
        if (game.ShellFocus is { } focus && !_bottom.Focus(focus) && !_center.Focus(focus) && !_side.Focus(focus))
        {
            Opened += (_, _) => ShowDialog(focus);
        }

        game.ShellPanels = () => [.. _bottom.Panels.Select(p => (p.Title, p.Icon, (Action)(() => _bottom.Focus(p.Title)))), .. _side.Panels.Select(p => (p.Title, p.Icon, (Action)(() => _side.Focus(p.Title))))];
        game.ShellTools = () => _center.Tools(all: true);
        game.ShellResetLayout = ResetLayout;
        game.ShellWindows = ShowDialog;
        game.ShellOwned.UnionWith(["Scene", "Hierarchy", "Game", .. _bottom.Panels.Select(p => p.Title), .. _center.Panels.Select(p => p.Title), .. _side.Panels.Select(p => p.Title)]); // before the editor loads its layout
        Title = options.Title;
        (Width, Height, MinWidth, MinHeight) = (options.Width, options.Height, Services.WindowPlace.LeastWidth, Services.WindowPlace.LeastHeight);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = ShellTheme.ChromeDark;
        _toolbar = new ShellToolbar(game, ToggleLayout);
        _properties = new Properties.PropertiesPanel(game);
        var root = new DockPanel();
        var menu = _menu = ShellMenu.Build(game.ShellMenus, game.Shell);
        DockPanel.SetDock(menu, Dock.Top);
        DockPanel.SetDock(_toolbar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        DockPanel.SetDock(_side, Dock.Left);
        DockPanel.SetDock(_properties, Dock.Right);
        // The engine's view over the bottom dock, with a splitter between them.
        Grid.SetRow(_splitter, 1);
        Grid.SetRow(_bottom, 2);
        _playFrame = new Border { Child = _center, BorderThickness = new Avalonia.Thickness(2), BorderBrush = ShellTheme.Chrome };
        _middle.Children.AddRange([_playFrame, _splitter, _bottom]);
        DockPanel.SetDock(_keyboardRest, Dock.Top);
        root.Children.AddRange([_keyboardRest, menu, _toolbar, _status, _side, _properties, _middle]);
        Content = root;
        PlaceAsBefore();
        FollowHand();
        FitPanels();
        if (game.ShellFocus is { } asked)
        {
            Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = _bottom.Focus(asked) || _side.Focus(asked), Avalonia.Threading.DispatcherPriority.Background); // also where its dock has folded in a small window
        }

        SizeChanged += (_, _) => FitPanels();
        KeyDown += (_, e) => e.Handled = e.Handled || ((!_view.IsFocused || game.ShellTakesShortcuts || e.Key == Avalonia.Input.Key.P) && // Play, Pause and Next Frame also while the game has the keyboard
             e.KeyModifiers != KeyModifiers.None && RunShortcut(e));
        KeyDown += (_, e) =>
        {
            if (!e.Handled && e is { Key: Avalonia.Input.Key.F1, KeyModifiers: KeyModifiers.None } && (!_view.IsFocused || game.ShellTakesShortcuts))
            {
                game.ShellHelp(_properties.ComponentAt(e.Source as Avalonia.Visual));
                e.Handled = true;
            }
        };
        _toolbar.AddHandler(PointerPressedEvent, (_, _) => CommitTyped(), Avalonia.Interactivity.RoutingStrategies.Tunnel); // its buttons take no focus
        _view.MenuAsked += mouse => OnScene(() => OpenSceneMenu(mouse));
        _view.DoubleClicked += mouse => OnScene(() => _game.ShellSceneView.GoInside(mouse));
        _view.NativeCreated += Start;
        _view.NativeDestroying += Stop;
        _view.ReadClipboard = async () => Clipboard is { } clipboard ? await clipboard.TryGetTextAsync().ConfigureAwait(true) : null;
    }

    /// <summary>
    /// Applies what is typed in a field and not yet entered: fields do that when they lose the keyboard, which a shortcut or
    /// a toolbar button does not make them do. Without it Ctrl+S would save the scene without the number just typed.
    /// </summary>
    public void CommitTyped()
    {
        if (FocusManager?.GetFocusedElement() is TextBox field)
        {
            _keyboardRest.Focus();
            field.Focus();
        }
    }

    private bool RunShortcut(KeyEventArgs e) => ShellMenu.RunShortcut(_game.ShellMenus, e, action =>
    {
        CommitTyped();
        _game.Shell(action);
    });

    /// <summary>Runs in the next frame when the engine's surface shows the scene (the game keeps its clicks).</summary>
    private void OnScene(Action run)
    {
        if (_game.ShellSurfaceView == ShellSurface.Scene)
        {
            _game.Shell(run);
        }
    }

    private void OpenSceneMenu(Mathematics.Vector2 mouse)
    {
        var entries = _game.ShellSceneEntries(mouse);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => ShellMenu.Open(_view, entries, _game.Shell, atPointer: true)); // not inside the engine's frame
    }

    /// <summary>Graphics could not start: the reason, for the caller to report.</summary>
    public Exception? StartFailure { get; private set; }

    private void Start(nint native)
    {
        try
        {
            _surface = new NativeWindowSurface(native);
            _game.View = native;
            _engine = new HostedWindow(_options, _surface) { ReadsGamepad = true };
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
        catch (Borealise.Engine.Graphics.GraphicsInitializationException ex)
        {
            StartFailure = ex;
            _closing = true;
            Console.Error.WriteLine($"Graphics could not start: {ex.Message}");
            Avalonia.Threading.Dispatcher.UIThread.Post(ShowStartFailure); // not now: the window is still being put together
        }
    }

    /// <summary>Says why there is no editor: started from a menu it has no console, and a window that only vanishes tells nobody anything.</summary>
    private void ShowStartFailure()
    {
        var close = new Button { Content = "Close", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Spacing = 14, MaxWidth = 560, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "The editor cannot draw on this computer", FontSize = 20 },
                new TextBlock { Text = "It needs a graphics card and driver with Vulkan 1.3 or OpenGL 3.3. Nearly every card made since 2010 has the second: install the newest driver from the maker of the card (Intel, AMD or NVIDIA), not the one Windows brings, and start the editor again. In a virtual machine or over remote desktop there may be none at all.", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new SelectableTextBlock { Text = StartFailure?.Message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = ShellTheme.Muted },
                close,
            },
        };
    }

    /// <summary>
    /// The engine's frames run on their own, not on the shell's animation frames: those wait for Avalonia's compositor,
    /// which with the engine's present in the same tick came only every other vblank (30 fps). A frame is queued below
    /// input, so the shell's input, layout and drawing go first, and the engine's vsync'd present paces the loop.
    /// </summary>
    private void NextFrame()
    {
        _wait?.Dispose(); // the view was made anew during a wait: one loop, not two
        _wait = null;
        Avalonia.Threading.Dispatcher.UIThread.Post(Frame, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void Frame()
    {
        if (_engine is not { IsRunning: true } engine)
        {
            return;
        }

        var now = _clock.Elapsed.TotalSeconds;
        var inFront = Avalonia.Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop || desktop.Windows.Any(w => w.IsActive);
        _game.ShellPauseInBackground(inFront);
        _game.ShellEngineFocused = _view.IsKeyboardFocusWithin;
        _game.TakeGraphics();
        engine.Frame(now);
        if (_game.ShellTakeGameFocus())
        {
            _center.PlayStarted();
        }
        else if (_game.ShellContext?.PlayMode.IsPlaying == false)
        {
            _center.PlayEnded();
        }

        _bottom.FrameSelected();
        _center.FrameSelected();
        _side.FrameSelected();
        if (now >= _chromeAt && _game.ShellState is { } state)
        {
            _chromeAt = now + ChromeSeconds;
            _toolbar.Show(state);
            _status.Show(state);
            _properties.Show();
            _side.ShowSelected();
            _bottom.ShowSelected();
            _center.Refresh();
            if (_foldLater && !state.Playing)
            {
                FitPanels();
            }

            _playFrame.BorderBrush = state.Playing ? ShellTheme.Playing : ShellTheme.Chrome;
            _properties.IsVisible = !_testLayout && !_center.HasOwnProperties;
            FollowMemory(now);
            if (_gameBar.IsVisible)
            {
                _gameBar.Show();
            }

            if (_sceneBar.IsVisible)
            {
                _sceneBar.Show();
            }
        }

        var rate = _game.ShellFrameRate(inFront);
        var rest = rate == 0 ? 0 : (1d / rate) - (_clock.Elapsed.TotalSeconds - now);
        if (rest < 0.001)
        {
            NextFrame();
        }
        else
        {
            _wait = Avalonia.Threading.DispatcherTimer.RunOnce(Frame, TimeSpan.FromSeconds(rest), Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    /// <summary>The shell's own windows, one of each: a second request brings the open one forward.</summary>
    private bool ShowDialog(string name)
    {
        if (_dialogs.TryGetValue(name, out var open))
        {
            open.Activate();
            (open as Dialogs.HelpDialog)?.ShowAsked();
            return true;
        }

        Window? dialog = name switch
        {
            "About" => new Dialogs.AboutDialog(),
            "Search" => new Dialogs.CommandPalette(_game),
            "Help" => new Dialogs.HelpDialog(_game),
            "Preferences" => new Dialogs.PreferencesDialog(_game, _center),
            "Project Settings" => Dialogs.ProjectSettingsDialog.For(_game),
            "Diagnostics" => new Dialogs.DiagnosticsDialog(_game.ShellContext),
            "Build Settings" => new Dialogs.BuildDialog(_game),
            "Publish for the Browser" => new Dialogs.WebPublishDialog(_game),
            "Publish for Android" => new Dialogs.AndroidPublishDialog(_game),
            "Run on a Phone" => new Dialogs.PhoneDialog(_game),
            "Open Scene" => new Dialogs.OpenSceneDialog(_game),
            "Save Scene As" => new Dialogs.SaveSceneDialog(_game, _game.ShellTakeAfterSave()),
            "Unsaved Changes" => new Dialogs.UnsavedDialog(_game),
            "Recover" => new Dialogs.RecoverDialog(_game),
            "Debug C#" => new Dialogs.DebugCodeDialog(_game),
            "Build Running" => new Dialogs.BuildRunningDialog(_game),
            "Unsaved Files" => new Dialogs.UnsavedFilesDialog(_game),
            "Import Package" => new Dialogs.PackageDialog(_game.ShellPackageSession()),
            _ => null,
        };
        if (dialog is null)
        {
            return false;
        }

        _dialogs[name] = dialog;
        dialog.Closed += (_, _) => _dialogs.Remove(name);
        if (name is "Open Scene" or "Save Scene As" or "Unsaved Changes" or "Unsaved Files" or "Build Running" or "Recover")
        {
            _ = dialog.ShowDialog(this); // questions: the scene must not change behind them
        }
        else
        {
            dialog.Show(this);
        }

        return true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!_closing && _engine is { } engine && !engine.MayClose())
        {
            e.Cancel = true; // unsaved changes: the editor asks first, and closes itself when told to
        }
        else
        {
            // Closing the window does not destroy the engine's view through Avalonia (NativeDestroying never comes):
            // unload now, while the native window exists, or the process ends with the Vulkan device alive and fails fast.
            Stop();
        }
    }

    private void Stop()
    {
        if (_engine is { IsRunning: true })
        {
            Remember();
        }

        _game.TakeGraphics();
        _engine?.Stop();
        _view.Engine = null;
        _surface?.Dispose();
        _surface = null;
    }
}

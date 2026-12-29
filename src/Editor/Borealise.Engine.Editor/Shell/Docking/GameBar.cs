// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>
/// The Game view's own bar, over the engine's surface while the Game tab shows: the screen the game is shown on
/// (<see cref="GameScreen"/>), a button that turns it, and mute.
/// </summary>
internal sealed class GameBar : Border
{
    private readonly EditorApp _editor;
    private readonly Button _screen = new() { FontSize = 12, Padding = new Thickness(8, 2), MinHeight = 24, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _turn;
    private readonly ToggleButton _mute;
    private readonly Button _camera;
    private readonly TextBox _width = Field(), _height = Field();
    private readonly StackPanel _own;
    private readonly TextBlock _label = new() { FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0), TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private bool _started;

    public GameBar(EditorApp editor)
    {
        _editor = editor;
        ToolTip.SetTip(_screen, "The screen the game is shown on");
        _screen.Click += (_, _) => ShellMenu.Open(_screen, Screens(), _editor.Shell);
        _turn = ShellTheme.IconButton(Icons.RotateCw, "Turn the screen: upright or on its side", () => Choose(View.Screen.Turned), 26);
        _mute = ShellTheme.Toggle(Icons.VolumeX, "Mute the game in the editor", () =>
        {
            _editor.ShellContext.Preferences.MuteGame = !_editor.ShellContext.Preferences.MuteGame;
            _editor.ShellSavePreferences();
        }, 26);
        _own = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        _own.Children.AddRange([_width, new TextBlock { Text = "x", FontSize = 12, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center }, _height]);
        foreach (var field in new[] { _width, _height })
        {
            field.LostFocus += (_, _) => TakeOwn();
            field.KeyDown += (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Enter)
                {
                    TakeOwn();
                    e.Handled = true;
                }
            };
        }

        _camera = new Button { Content = "No camera in the scene: add one", FontSize = 12, Padding = new Thickness(8, 2), MinHeight = 24, Focusable = false, Foreground = ShellTheme.Warning, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        ToolTip.SetTip(_camera, "Without a camera the game shows only its interface");
        _camera.Click += (_, _) => _editor.Shell(() => _editor.ShellContext.CreateGameObject("Main Camera", null).AddComponent<Camera>());
        var row = new ToolBar(4) { Margin = new Thickness(2, 2, 6, 2) }
            .Add(_screen, ToolFit.Always).Add(_own, ToolFit.Always).Add(_turn, rank: 2).Add(_mute, rank: 3).Add(_camera, rank: 4).Add(_label, rank: 1, least: 60);
        (Background, BorderBrush, BorderThickness, Child, IsVisible) = (ShellTheme.Chrome, ShellTheme.Line, new Thickness(0, 0, 0, 1), row, false);
    }

    private Panels.GameViewPanel View => _editor.ShellGameView;

    private static bool IsOwn(GameScreen screen) => screen is { Kind: GameScreenKind.Pixels } && screen.Name == GameScreen.Own(1, 1).Name;

    /// <summary>Takes the screen chosen the last time, once the editor is there.</summary>
    public void Start()
    {
        if (!_started && _editor.ShellContext is not null)
        {
            _started = true;
            View.Screen = _editor.ShellMemory?.ChosenScreen() ?? GameScreen.Free;
        }
    }

    public void Show()
    {
        var screen = View.Screen;
        _screen.Content = screen.Name;
        _turn.IsEnabled = !ReferenceEquals(screen.Turned, screen);
        _mute.Show(_editor.ShellContext.Preferences.MuteGame);
        _own.IsVisible = IsOwn(screen);
        _camera.IsVisible = !_editor.ShellContext.PlayMode.IsPlaying && _editor.ShellContext.Session.Project.Profile != Modules.ProjectProfile.App && _editor.ShellScene is { MainCamera: null };
        if (_own.IsVisible && !_width.IsFocused && !_height.IsFocused)
        {
            (_width.Text, _height.Text) = (screen.Width.ToString(CultureInfo.InvariantCulture), screen.Height.ToString(CultureInfo.InvariantCulture));
        }

        var frame = View.Frame;
        var size = string.Create(CultureInfo.InvariantCulture, $"{frame.Window.X:0} x {frame.Window.Y:0}");
        var shown = screen.Kind == GameScreenKind.Pixels && (int)frame.Place.Width != frame.Width ? string.Create(CultureInfo.InvariantCulture, $", shown at {100f * frame.Place.Width / frame.Width:0}%") : "";
        _label.Text = size + shown + (_editor.ShellContext.PlayMode.IsPlaying && !_editor.ShellEngineFocused ? "   Click the game to give it the keyboard" : "");
    }

    private List<MenuEntry> Screens()
    {
        var now = View.Screen;
        List<MenuEntry> entries = [];
        GameScreenKind? kind = null;
        foreach (var screen in GameScreen.All)
        {
            if (kind is not null && kind != screen.Kind)
            {
                entries.Add(MenuEntry.Separator);
            }

            kind = screen.Kind;
            var label = screen.Kind == GameScreenKind.Device ? $"{screen.Name} ({screen.Width} x {screen.Height})" : screen.Name;
            entries.Add(new MenuEntry(label, Action: () => Choose(screen), Checked: screen == now));
        }

        var (width, height) = _editor.ShellMemory is { } memory ? (memory.GameWidth, memory.GameHeight) : (800, 600);
        entries.AddRange([MenuEntry.Separator, new MenuEntry("Own size", Action: () => Choose(GameScreen.Own(width, height)), Checked: IsOwn(now))]);
        return entries;
    }

    private void Choose(GameScreen screen)
    {
        View.Screen = screen;
        if (_editor.ShellMemory is { } memory)
        {
            memory.GameScreen = screen.Name;
            if (IsOwn(screen))
            {
                (memory.GameWidth, memory.GameHeight) = (screen.Width, screen.Height);
            }
        }
    }

    private void TakeOwn()
    {
        if (IsOwn(View.Screen) && int.TryParse(_width.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var width) && int.TryParse(_height.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var height))
        {
            Choose(GameScreen.Own(width, height));
        }
    }

    private static TextBox Field() => new() { FontSize = 12, Width = 56, MinWidth = 0, MinHeight = 24, Padding = new Thickness(6, 2), Background = ShellTheme.ChromeDark, BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center };
}

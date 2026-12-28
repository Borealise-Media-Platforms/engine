// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>A window with fields in it, which take what is typed when they lose the keyboard.</summary>
internal interface ICommitsTyped
{
    /// <summary>Applies what is typed in a field and not yet entered: before a save, an undo.</summary>
    void CommitTyped();
}

/// <summary>
/// One tool of the shell in a window of its own, beside the main one: on a second screen, or over it. Closing it only hides it, what
/// is open in the tool stays. Where it stood is remembered (<see cref="EditorPreferences.Tools"/>).
/// </summary>
internal sealed class PanelWindow : Window, ICommitsTyped
{
    private readonly ToolPlace _place;
    private readonly Action _save;
    private readonly DockPanel _content = new();
    private readonly Border _keyboardRest = new() { Focusable = true, Height = 0 };

    /// <param name="shortcut">Runs the main window's menu entry for a key the tool does not take.</param>
    /// <param name="back">Makes it a tab again.</param>
    public PanelWindow(ShellPanel panel, ToolPlace place, Action save, Func<KeyEventArgs, bool> shortcut, Action back)
    {
        (Panel, _place, _save) = (panel, place, save);
        Title = panel.Title;
        (MinWidth, MinHeight, Width, Height) = (360, 240, Math.Max(360, place.Width), Math.Max(240, place.Height));
        Background = ShellTheme.ChromeDark;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (place is { X: { } x, Y: { } y } && Screens.All.Any(s => s.WorkingArea.Contains(new PixelPoint(x + 40, y + 10))))
        {
            (WindowStartupLocation, Position) = (WindowStartupLocation.Manual, new PixelPoint(x, y)); // a screen may be gone since
        }

        var tab = ShellTheme.IconButton(Icons.PanelTop, "Back to a tab of the main window", back, 24);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Background = ShellTheme.Chrome, Children = { tab } };
        DockPanel.SetDock(_keyboardRest, Dock.Top);
        DockPanel.SetDock(bar, Dock.Top);
        panel.Focusable = true; // keys belong to the tool from the start, not to the scene's menus
        panel.IsVisible = true;
        _content.Children.AddRange([_keyboardRest, bar, panel]);
        Content = _content;
        Activated += (_, _) =>
        {
            if (FocusManager?.GetFocusedElement() is null)
            {
                panel.Focus();
            }
        };
        KeyDown += (_, e) => e.Handled = e.Handled || (e.KeyModifiers != KeyModifiers.None && shortcut(e));
    }

    public ShellPanel Panel { get; }

    public void CommitTyped()
    {
        if (FocusManager?.GetFocusedElement() is TextBox field)
        {
            _keyboardRest.Focus();
            field.Focus();
        }
    }

    /// <summary>Shows it, or brings it before the others.</summary>
    public void Front()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    /// <summary>Gives the tool back and goes away for good.</summary>
    public void Release()
    {
        Remember();
        _content.Children.Remove(Panel);
        _released = true;
        Close();
    }

    private bool _released;

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnClosing(e);
        if (!_released)
        {
            Remember();
        }

        if (!_released && e.CloseReason is WindowCloseReason.WindowClosing or WindowCloseReason.Undefined)
        {
            e.Cancel = true;
            Hide();
        }
    }

    private void Remember()
    {
        if (WindowState == WindowState.Normal && IsVisible)
        {
            (_place.X, _place.Y, _place.Width, _place.Height) = (Position.X, Position.Y, ClientSize.Width, ClientSize.Height);
        }

        _save();
    }
}

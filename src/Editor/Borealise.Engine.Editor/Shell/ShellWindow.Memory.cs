// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell;

/// <summary>The window comes back as it was left in this project (<see cref="WorkspaceMemory"/>): its place, the panels' sizes, the tabs and the files open in them.</summary>
internal sealed partial class ShellWindow
{
    private const double RememberSeconds = 3;

    private double _rememberAt;
    private int _settling = -1; // refreshes until the files that open have opened; -1 before the first scene is there

    /// <summary>What does not need the engine: where the window is, how wide the panels are and which of them are in front.</summary>
    private void PlaceAsBefore()
    {
        if (_game.ShellMemory is not { } memory)
        {
            return;
        }

        if (memory.Window?.On(Screens.All.Select(s => (s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling))) is { } place)
        {
            (WindowStartupLocation, Position) = (WindowStartupLocation.Manual, new PixelPoint(place.X, place.Y));
            (Width, Height) = (place.Width, place.Height);
            WindowState = place.Maximized ? WindowState.Maximized : WindowState.Normal;
        }
        else
        {
            OpenFirst();
        }

        (_side.Chosen, _properties.Chosen, _bottomWish) = (memory.LeftWidth, memory.RightWidth, memory.BottomHeight);
        _foldWish = (memory.LeftFolded, memory.BottomFolded);

        if (!_game.ShellShowsAsked)
        {
            _side.BringBack(memory.LeftTab ?? "");
            _bottom.BringBack(memory.BottomTab ?? "");
        }
    }

    /// <summary>Nothing says where the window was: it fills a screen it is too large for.</summary>
    private void OpenFirst()
    {
        if ((Screens.Primary ?? Screens.All.ElementAtOrDefault(0)) is { } screen)
        {
            var place = WindowPlace.First(Width, Height, (screen.WorkingArea.Width, screen.WorkingArea.Height, screen.Scaling));
            (Width, Height, WindowState) = (place.Width, place.Height, place.Maximized ? WindowState.Maximized : WindowState.Normal);
        }
    }

    /// <summary>On each refresh: opens the files of the last time once the first scene is there, and after that writes down what changes.</summary>
    private void FollowMemory(double now)
    {
        _gameBar.Start();
        if (_game.ShellMemory is not { } memory || !_game.ShellStarted)
        {
            return;
        }

        if (_settling < 0)
        {
            _settling = 0;
            if (!_game.ShellShowsAsked)
            {
                Reopen(memory);
            }
        }
        else if (_settling > 0)
        {
            _settling--;
            _center.Quiet = _settling > 0;
        }
        else if (now >= _rememberAt)
        {
            _rememberAt = now + RememberSeconds;
            Remember();
        }
    }

    private void Reopen(WorkspaceMemory memory)
    {
        (_center.Quiet, _settling) = (true, 5);
        var root = _game.ShellContext.Session.Project.RootDirectory;
        foreach (var panel in _center.Panels)
        {
            if (memory.FilesOf(panel.Title, root) is { Count: > 0 } files)
            {
                panel.Reopen(files);
            }
        }

        _center.Chosen = memory.Tabs;
        foreach (var window in memory.Windows)
        {
            _center.OpenWindow(window);
        }

        if (!_game.ShellContext.PlayMode.IsPlaying)
        {
            _center.BringBack(memory.CenterTab ?? "");
        }
    }

    private void Remember()
    {
        if (_settling != 0 || _game.ShellMemory is not { } memory)
        {
            return; // the last time is not back yet, and must not be forgotten for it
        }

        if (WindowState == WindowState.Normal)
        {
            memory.Window = new WindowPlace { X = Position.X, Y = Position.Y, Width = Bounds.Width, Height = Bounds.Height };
        }
        else if (memory.Window is { } window)
        {
            window.Maximized = WindowState == WindowState.Maximized || (window.Maximized && WindowState == WindowState.Minimized);
        }

        (memory.LeftWidth, memory.RightWidth, memory.BottomHeight) = (_side.Chosen, _properties.Chosen, _bottomWish);
        (memory.LeftFolded, memory.BottomFolded) = _foldWish;
        memory.Tabs = [.. _center.Chosen];
        (memory.LeftTab, memory.BottomTab, memory.CenterTab) = (_side.Front, _bottom.Front, _center.Front ?? memory.CenterTab);
        memory.Windows = [.. _center.OpenWindows];
        var root = _game.ShellContext.Session.Project.RootDirectory;
        memory.Files = _center.Panels.Where(p => p.OpenFiles.Count > 0).ToDictionary(p => p.Title, p => p.OpenFiles.Select(f => f with { File = Path.GetRelativePath(root, f.File).Replace('\\', '/') }).ToList());
        _game.ShellSaveMemory();
    }
}

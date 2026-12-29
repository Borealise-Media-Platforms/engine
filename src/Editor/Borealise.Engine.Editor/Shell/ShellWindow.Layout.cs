// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell;

/// <summary>The window's two layouts: the editor, and the test layout for trying the game.</summary>
internal sealed partial class ShellWindow
{
    private bool _testLayout;
    private double? _bottomWish;
    private (bool Left, bool Bottom) _foldWish; // folded by the user, not for want of room
    private (bool Left, bool Bottom) _folds;
    private bool _foldLater; // the window changed its size while the game played

    private bool Playing => _game.ShellContext?.PlayMode.IsPlaying == true;

    private PanelWishes Wishes => new(_side.Chosen, _properties.Chosen, _bottomWish, _foldWish.Left, _foldWish.Bottom);

    /// <summary>
    /// The window has another size (or opens): the panels share it with the scene (<see cref="ShellFit"/>). While a game plays nothing folds or
    /// opens by itself, that waits for Stop.
    /// </summary>
    private void FitPanels()
    {
        _foldLater = Playing;
        Arrange(Playing ? _folds : null);
    }

    private void Arrange((bool Left, bool Bottom)? folds)
    {
        var (width, height) = (ClientSize.Width > 0 ? ClientSize.Width : Width, ClientSize.Height > 0 ? ClientSize.Height : Height);
        var sizes = ShellFit.Of(width, height, Wishes, folds);
        _folds = (sizes.LeftFolded, sizes.BottomFolded);
        _side.Fit(sizes.Left, sizes.LeftFolded);
        _properties.Fit(sizes.Right);
        _bottom.Folded = sizes.BottomFolded;
        var (line, dock) = (_middle.RowDefinitions[1], _middle.RowDefinitions[2]);
        line.Height = new GridLength(_testLayout ? 0 : 4);
        dock.Height = _testLayout ? new GridLength(0) : sizes.BottomFolded ? GridLength.Auto : new GridLength(sizes.Bottom);
        _splitter.IsEnabled = !sizes.BottomFolded;
    }

    /// <summary>Folding and dragging by hand, which is remembered as the user's wish.</summary>
    private void FollowHand()
    {
        _side.Most = () => ShellFit.MostOfSide(ClientSize.Width, _properties.Width);
        _properties.Most = () => ShellFit.MostOfSide(ClientSize.Width, _side.Wide);
        _side.FoldAsked += fold =>
        {
            _foldWish.Left = fold;
            Arrange((fold, _folds.Bottom));
        };
        _bottom.FoldAsked += fold =>
        {
            _foldWish.Bottom = fold;
            Arrange((_folds.Left, fold));
        };
        _splitter.DragCompleted += (_, _) =>
        {
            var height = _middle.RowDefinitions[2].ActualHeight;
            if (height < LeastDragged)
            {
                _foldWish.Bottom = true; // dragged away: its tabs stay, and the height it had
                Arrange((_folds.Left, true));
            }
            else
            {
                _bottomWish = height;
            }
        };
    }

    private const double LeastDragged = 70;

    /// <summary>Window > Reset Layout: the usual sizes and the first tabs. Open files and tools in windows of their own stay.</summary>
    private void ResetLayout()
    {
        if (_testLayout)
        {
            ToggleLayout();
        }

        (_side.Chosen, _properties.Chosen, _bottomWish, _foldWish) = (null, null, null, default);
        _side.BringBack("Structure");
        _bottom.BringBack("Project");
        _center.Focus(ShellSurface.Scene);
        Arrange(Playing ? (false, false) : null);
    }

    /// <summary>
    /// Switches between the editor layout and the test layout for trying the game: only the Scene and Game tabs and the
    /// toolbar's Play, Pause and Step; the docks, the menus and the editors' tabs are hidden, and come back as they were.
    /// </summary>
    private void ToggleLayout()
    {
        _testLayout = !_testLayout;
        var edit = !_testLayout;
        Arrange(_folds);
        _menu.IsVisible = _side.IsVisible = _properties.IsVisible = _bottom.IsVisible = _splitter.IsVisible = _status.IsVisible = edit;
        _center.SurfacesOnly = _testLayout;
        _toolbar.ShowLayout(_testLayout);
    }
}

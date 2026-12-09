// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia.Controls;

namespace Borealise.Engine.Editor.Shell;

/// <summary>The window's two layouts: the editor, and the test layout for trying the game.</summary>
internal sealed partial class ShellWindow
{
    private GridLength _bottomHeight;
    private bool _testLayout;

    /// <summary>
    /// Switches between the editor layout and the test layout for trying the game: only the Scene and Game tabs and the
    /// toolbar's Play, Pause and Step; the docks, the menus and the editors' tabs are hidden, and come back as they were.
    /// </summary>
    private void ToggleLayout()
    {
        _testLayout = !_testLayout;
        var edit = !_testLayout;
        if (_testLayout)
        {
            _bottomHeight = _middle.RowDefinitions[2].Height;
        }

        _middle.RowDefinitions[2].Height = edit ? _bottomHeight : new GridLength(0);
        _middle.RowDefinitions[1].Height = new GridLength(edit ? 4 : 0);
        _menu.IsVisible = _side.IsVisible = _properties.IsVisible = _bottom.IsVisible = _splitter.IsVisible = _status.IsVisible = edit;
        _center.SurfacesOnly = _testLayout;
        _toolbar.ShowLayout(_testLayout);
    }
}

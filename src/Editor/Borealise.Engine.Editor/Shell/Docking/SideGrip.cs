// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Borealise.Engine.Editor.Shell.Docking;

/// <summary>The edge of a side panel towards the scene: dragged, it makes the panel wider or narrower.</summary>
internal sealed class SideGrip : Border
{
    public const double Narrowest = 160, Widest = 640;

    private readonly Control _panel;
    private readonly Dock _edge;
    private double? _from;
    private bool _chosen;

    /// <param name="edge">The panel's side it lies on.</param>
    public SideGrip(Control panel, Dock edge)
    {
        (_panel, _edge) = (panel, edge);
        (Width, Background, Cursor) = (4, ShellTheme.Line, new Cursor(StandardCursorType.SizeWestEast));
        ToolTip.SetTip(this, "Drag to change the width");
    }

    public static double Dragged(double width, double by, Dock edge) => Math.Clamp(width + (edge == Dock.Right ? by : -by), Narrowest, Widest);

    /// <summary>The width the window has for the panel; a width chosen by hand stays.</summary>
    public void Fit(double width)
    {
        if (!_chosen)
        {
            _panel.Width = width;
        }
    }

    /// <summary>The width chosen by hand; null while it follows the window.</summary>
    public double? Chosen
    {
        get => _chosen ? _panel.Width : null;
        set => (_panel.Width, _chosen) = value is { } width ? (Math.Clamp(width, Narrowest, Widest), true) : (_panel.Width, false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _from = At(e);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_from is { } from)
        {
            var at = At(e);
            (_panel.Width, _from, _chosen) = (Dragged(_panel.Width, at - from, _edge), at, true);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _from = null;
        e.Pointer.Capture(null);
    }

    /// <summary>In the window, not in the grip: that moves along.</summary>
    private double At(PointerEventArgs e) => e.GetPosition(TopLevel.GetTopLevel(this)).X;
}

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

    /// <param name="edge">The panel's side it lies on.</param>
    public SideGrip(Control panel, Dock edge)
    {
        (_panel, _edge) = (panel, edge);
        (Width, Background, Cursor) = (4, ShellTheme.Line, new Cursor(StandardCursorType.SizeWestEast));
        ToolTip.SetTip(this, "Drag to change the width");
    }

    public static double Dragged(double width, double by, Dock edge) => Math.Clamp(width + (edge == Dock.Right ? by : -by), Narrowest, Widest);

    /// <summary>The width the window has for the panel now: less than was chosen, in a small one.</summary>
    public void Fit(double width) => _panel.Width = width;

    /// <summary>The width chosen by hand, kept also while a small window shows less of it; null while it follows the window.</summary>
    public double? Chosen
    {
        get;
        set => field = value is { } width ? Math.Clamp(width, Narrowest, Widest) : null;
    }

    /// <summary>The most it can be dragged to now, so that the scene keeps its room.</summary>
    public Func<double> Most { get; set; } = () => Widest;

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
            (_panel.Width, _from) = (Math.Min(Dragged(_panel.Width, at - from, _edge), Math.Max(Narrowest, Most())), at);
            Chosen = _panel.Width;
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

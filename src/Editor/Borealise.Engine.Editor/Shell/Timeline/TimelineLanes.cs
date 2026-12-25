// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Borealise.Engine.Editor.Shell.Timeline;

/// <summary>
/// The steps of a cutscene as bars over a ruler of seconds, one under the other. Drag a bar to another moment, its right edge to another
/// length; drag in the ruler to look at a moment, for as long as the button is held. The wheel zooms, Shift+wheel and middle-drag go along.
/// Moments snap to tenths, with Ctrl they do not.
/// </summary>
internal sealed class TimelineLanes : Control
{
    private const double Names = 190, Ruler = 24, Lane = 24, Handle = 7;
    private static readonly IBrush Ground = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x1E, 0x20, 0x25));
    private static readonly IBrush Odd = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x23, 0x26, 0x2B));
    private static readonly Pen Grid = new(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x2F, 0x33, 0x3A)), 1);
    private double _scale = 90, _left;
    private double _grabbed;
    private Point? _pan;
    private (CutsceneStep Step, bool Length)? _drag;
    private bool _looks;

    public TimelineLanes() => (Focusable, ClipToBounds) = (true, true);

    public Cutscene? Cutscene { get; set; }

    public CutsceneStep? Selected { get; private set; }

    /// <summary>The moment that is shown in the scene, or null.</summary>
    public float? Moment { get; set; }

    public Action? SelectionChanged { get; set; }

    /// <summary>A bar was dragged: called while it moves.</summary>
    public Action? Edited { get; set; }

    /// <summary>A moment to show in the scene; null when the button is let go.</summary>
    public Action<float?>? Looks { get; set; }

    public static double HeightOf(int steps) => Ruler + (Math.Max(1, steps) * Lane) + 4;

    /// <summary>All of the cutscene at once, if there is room.</summary>
    public void Fit()
    {
        _left = 0;
        _scale = Cutscene is { Length: > 0 } cutscene && Bounds.Width > Names + 60 ? Math.Clamp((Bounds.Width - Names - 40) / Math.Max(3, cutscene.Length), 8, 200) : 90;
    }

    public void Select(CutsceneStep? step)
    {
        if (Selected != step)
        {
            Selected = step;
            SelectionChanged?.Invoke();
        }

        InvalidateVisual();
    }

    /// <summary>What a step is, for its row: who, and what they do.</summary>
    public static string NameOf(Cutscene cutscene, CutsceneStep step)
    {
        ArgumentNullException.ThrowIfNull(cutscene);
        ArgumentNullException.ThrowIfNull(step);
        var who = step.Action switch
        {
            CutsceneAction.Say or CutsceneAction.Remember or CutsceneAction.Tell => step.Text.Length == 0 ? "..." : step.Text,
            CutsceneAction.Camera => step.Target?.Name ?? "a place",
            _ => cutscene.TargetOf(step)?.Name ?? "nobody",
        };
        return $"{step.Action}: {who}";
    }

    public static Avalonia.Media.Color ColorOf(CutsceneAction action) => action switch
    {
        CutsceneAction.Camera => Avalonia.Media.Color.FromRgb(0xB0, 0x7A, 0x2E),
        CutsceneAction.Say or CutsceneAction.Tell => Avalonia.Media.Color.FromRgb(0x4E, 0x8F, 0x5A),
        CutsceneAction.Sound => Avalonia.Media.Color.FromRgb(0x8C, 0x5A, 0xA8),
        CutsceneAction.Show or CutsceneAction.Hide or CutsceneAction.Fade => Avalonia.Media.Color.FromRgb(0x4A, 0x84, 0x90),
        _ => Avalonia.Media.Color.FromRgb(0x35, 0x74, 0xB5),
    };

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var size = Bounds.Size;
        context.FillRectangle(Ground, new Rect(size));
        if (Cutscene is not { IsDestroyed: false } cutscene)
        {
            return;
        }

        for (var i = 0; i < cutscene.Steps.Count; i++)
        {
            var row = new Rect(0, Ruler + (i * Lane), size.Width, Lane);
            if (i % 2 == 1)
            {
                context.FillRectangle(Odd, row);
            }

            if (cutscene.Steps[i] == Selected)
            {
                context.FillRectangle(ShellTheme.AccentSoft, row.WithWidth(Names));
            }

            using (context.PushClip(new Rect(0, row.Y, Names - 6, Lane)))
            {
                context.DrawText(Text(NameOf(cutscene, cutscene.Steps[i]), ShellTheme.Text), new Point(8, row.Y + 4));
            }
        }

        using (context.PushClip(new Rect(Names, 0, Math.Max(0, size.Width - Names), size.Height)))
        {
            var every = _scale >= 60 ? 1 : _scale >= 25 ? 2 : _scale >= 12 ? 5 : 10;
            for (var second = Math.Max(0, (int)(_left / every) * every); X(second) < size.Width; second += every)
            {
                context.DrawLine(Grid, new Point(X(second), 0), new Point(X(second), size.Height));
                context.DrawText(Text($"{second} s", ShellTheme.Muted), new Point(X(second) + 4, 4));
            }

            for (var i = 0; i < cutscene.Steps.Count; i++)
            {
                var step = cutscene.Steps[i];
                context.DrawRectangle(new SolidColorBrush(ColorOf(step.Action)), step == Selected ? new Pen(Brushes.White, 2) : null, Bar(i, step), 3, 3);
            }

            context.DrawLine(new Pen(ShellTheme.Muted, 1, DashStyle.Dash), new Point(X(cutscene.Length), Ruler), new Point(X(cutscene.Length), size.Height));
            if (Moment is { } moment)
            {
                context.DrawLine(new Pen(ShellTheme.Warning, 2), new Point(X(moment), 0), new Point(X(moment), size.Height));
            }
        }

        context.DrawLine(Grid, new Point(Names, 0), new Point(Names, size.Height));
        context.DrawLine(Grid, new Point(0, Ruler), new Point(size.Width, Ruler));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        if (Cutscene is not { IsDestroyed: false } cutscene)
        {
            return;
        }

        var (at, buttons) = (e.GetPosition(this), e.GetCurrentPoint(this).Properties);
        if (buttons.IsMiddleButtonPressed)
        {
            _pan = at;
        }
        else if (at.Y < Ruler && at.X >= Names)
        {
            _looks = true;
            Looks?.Invoke(Snapped(at.X, e.KeyModifiers));
        }
        else
        {
            var index = (int)((at.Y - Ruler) / Lane);
            var step = at.Y >= Ruler && index < cutscene.Steps.Count ? cutscene.Steps[index] : null;
            Select(step);
            if (step is not null && buttons.IsLeftButtonPressed && at.X >= Names && Bar(index, step) is var bar && at.X >= bar.X - 4 && at.X <= bar.Right + 4)
            {
                _drag = (step, step.Lasts && at.X > bar.Right - Handle);
                _grabbed = at.X - bar.X;
                Properties.PropertyRow.Scrubbing = true; // the whole drag is one undo step
            }
        }

        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (_pan is { } pan)
        {
            _left = Math.Max(0, _left - ((at.X - pan.X) / _scale));
            _pan = at;
        }
        else if (_looks)
        {
            Looks?.Invoke(Snapped(at.X, e.KeyModifiers));
        }
        else if (_drag is { } drag)
        {
            var before = (drag.Step.At, drag.Step.Seconds);
            if (drag.Length)
            {
                drag.Step.Seconds = Math.Max(0f, Snapped(at.X, e.KeyModifiers) - drag.Step.At);
            }
            else
            {
                drag.Step.At = Snapped(at.X - _grabbed, e.KeyModifiers);
            }

            if (before != (drag.Step.At, drag.Step.Seconds))
            {
                Edited?.Invoke();
            }
        }
        else
        {
            return;
        }

        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        LetGo();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        LetGo();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _left = Math.Max(0, _left - ((e.Delta.Y + e.Delta.X) * 60 / _scale));
        }
        else
        {
            var at = Math.Max(Names, e.GetPosition(this).X);
            var under = _left + ((at - Names) / _scale);
            _scale = Math.Clamp(_scale * Math.Pow(1.2, e.Delta.Y), 8, 600);
            _left = Math.Max(0, under - ((at - Names) / _scale)); // what is under the pointer stays there
        }

        e.Handled = true;
        InvalidateVisual();
    }

    private void LetGo()
    {
        if (_looks)
        {
            Looks?.Invoke(null);
        }

        if (_drag is not null)
        {
            Properties.PropertyRow.Scrubbing = false;
        }

        (_looks, _drag, _pan) = (false, null, null);
    }

    private double X(double seconds) => Names + 6 + ((seconds - _left) * _scale);

    private float Snapped(double x, KeyModifiers keys)
    {
        var seconds = Math.Max(0, _left + ((x - Names - 6) / _scale));
        return (float)(keys.HasFlag(KeyModifiers.Control) ? Math.Round(seconds, 3) : Math.Round(seconds, 1));
    }

    private Rect Bar(int index, CutsceneStep step) => new(X(step.At), Ruler + (index * Lane) + 3, step.Lasts ? Math.Max(Handle, step.Seconds * _scale) : Handle, Lane - 6);

    private static FormattedText Text(string text, IBrush brush) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, brush);
}

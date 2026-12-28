// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;
using EngineVector2 = Borealise.Engine.Mathematics.Vector2;

namespace Borealise.Engine.Editor.Shell.Animator;

/// <summary>
/// An animator controller's graph: states as nodes (the default one orange, a playing one green with its progress),
/// "Any State", transitions as arrows. Click selects, drag moves a node, middle-drag or Alt+drag pans; right-click
/// offers Add State, Make Transition, Set as Default and Delete; Delete removes the selected transition.
/// </summary>
internal sealed class AnimatorGraph : Control
{
    public const double NodeWidth = 160, NodeHeight = 46;
    private static readonly IBrush Background = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x21, 0x24, 0x29));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x2B, 0x2E, 0x33)), 1);
    private static readonly IBrush NodeFill = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x33, 0x36, 0x3D));
    private static readonly IBrush NodeBorder = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x3D, 0x42, 0x4C));
    private static readonly IBrush DefaultBorder = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xD9, 0x80, 0x26));
    private static readonly IBrush AnyBorder = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x29, 0x8C, 0xA6));
    private static readonly IBrush PlayingBorder = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0x40, 0xBF, 0x59));
    private static readonly IBrush Arrow = new SolidColorBrush(Avalonia.Media.Color.FromRgb(0xCC, 0xD1, 0xDB));
    private static readonly IBrush Selected = Brushes.White;
    private readonly AnimatorSelection _selection;
    private readonly Func<IReadOnlyList<AnimatorClip>> _clips;
    private Point _pan = new(20, 20);
    private Point? _last;
    private (bool Node, bool Pan) _drag;
    private (bool Active, string? From) _connecting;
    private Point _mouse;

    public AnimatorGraph(AnimatorSelection selection, Func<IReadOnlyList<AnimatorClip>> clips)
    {
        (_selection, _clips, Focusable, ClipToBounds) = (selection, clips, true, true);
    }

    public AnimatorControllerDocument? Document { get; set; }

    /// <summary>Called after an edit ends (a drag released, a menu command): one undo step.</summary>
    public Action? Edited { get; set; }

    /// <summary>The state names playing in Play Mode, with how far (in clip lengths).</summary>
    public IReadOnlyDictionary<string, float> Playing { get; set; } = new Dictionary<string, float>();

    /// <summary>Pans so the top-left node sits at the top-left corner, with a margin.</summary>
    public void Frame()
    {
        if (Document is not { } document)
        {
            return;
        }

        var positions = document.States.Select(s => s.Position).Append(document.AnyStatePosition).ToList();
        _pan = new Point(20 - positions.Min(p => p.X), 20 - positions.Min(p => p.Y));
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var size = Bounds.Size;
        context.FillRectangle(Background, new Rect(size));
        for (var x = _pan.X % 32; x < size.Width; x += 32)
        {
            context.DrawLine(GridPen, new Point(x, 0), new Point(x, size.Height));
        }

        for (var y = _pan.Y % 32; y < size.Height; y += 32)
        {
            context.DrawLine(GridPen, new Point(0, y), new Point(size.Width, y));
        }

        if (Document is not { } document)
        {
            return;
        }

        foreach (var t in document.Transitions)
        {
            if (AnimatorGraphGeometry.Segment(document, t, _pan) is { } segment)
            {
                AnimatorGraphGeometry.DrawArrow(context, segment, ReferenceEquals(t, _selection.Transition) ? Selected : Arrow, t.From == t.To);
            }
        }

        DrawNode(context, document.AnyStatePosition, "Any State", "", AnyBorder, _selection.Any, null);
        foreach (var state in document.States)
        {
            var playing = Playing.TryGetValue(state.Name, out var progress);
            var border = playing ? PlayingBorder : state.Name == document.DefaultState ? DefaultBorder : NodeBorder;
            DrawNode(context, state.Position, state.Name, Label(state.Clip), border, ReferenceEquals(state, _selection.State), playing ? progress : null);
        }

        if (_connecting.Active)
        {
            var from = _connecting.From is null ? document.AnyStatePosition : document.FindState(_connecting.From)?.Position ?? document.AnyStatePosition;
            context.DrawLine(new Pen(Selected, 2), Screen(from) + new Point(NodeWidth / 2, NodeHeight / 2), _mouse);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        if (Document is not { } document)
        {
            return;
        }

        var at = e.GetPosition(this);
        var point = e.GetCurrentPoint(this).Properties;
        var (state, any) = NodeAt(document, at);
        _last = at;
        if (point.IsMiddleButtonPressed || (point.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Alt)))
        {
            _drag = (false, true);
        }
        else if (point.IsRightButtonPressed)
        {
            _connecting = default;
            _selection.Select(state, any, null);
            Menu(document, state, any, at).Open(this);
        }
        else if (_connecting.Active)
        {
            if (state is not null)
            {
                _selection.Select(null, false, document.AddTransition(_connecting.From, state.Name));
                Edited?.Invoke();
            }

            _connecting = default;
        }
        else
        {
            var transition = state is null && !any ? document.Transitions.FirstOrDefault(t => AnimatorGraphGeometry.Segment(document, t, _pan) is { } s && AnimatorGraphGeometry.Hits(s, at, t.From == t.To)) : null;
            _selection.Select(state, any, transition);
            _drag = (state is not null || any, false);
        }

        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerMoved(e);
        _mouse = e.GetPosition(this);
        if (_last is { } last && Document is { } document)
        {
            var delta = _mouse - last;
            if (_drag.Pan)
            {
                _pan += delta;
            }
            else if (_drag.Node && _selection.State is { } state)
            {
                state.Position += new EngineVector2((float)delta.X, (float)delta.Y);
            }
            else if (_drag.Node && _selection.Any)
            {
                document.AnyStatePosition += new EngineVector2((float)delta.X, (float)delta.Y);
            }

            _last = _mouse;
        }

        if (_last is not null || _connecting.Active)
        {
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag.Node)
        {
            Edited?.Invoke();
        }

        (_last, _drag) = (null, default);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        if (e.Key == Avalonia.Input.Key.Escape)
        {
            _connecting = default;
            InvalidateVisual();
        }
        else if (e.Key == Avalonia.Input.Key.Delete && _selection.Transition is { } transition && Document is { } document)
        {
            document.Transitions.Remove(transition);
            _selection.Select(null, false, null);
            Edited?.Invoke();
            InvalidateVisual();
        }
    }

    private ContextMenu Menu(AnimatorControllerDocument document, AnimatorGraphState? state, bool any, Point at)
    {
        MenuItem Item(string header, Action click)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) =>
            {
                click();
                Edited?.Invoke();
                InvalidateVisual();
            };
            return item;
        }

        var menu = new ContextMenu();
        if (state is null && !any)
        {
            void Add(string name, string clip)
            {
                var added = document.AddState(new EngineVector2((float)(at.X - _pan.X - (NodeWidth / 2)), (float)(at.Y - _pan.Y - (NodeHeight / 2))), name);
                added.Clip = clip;
                _selection.Select(added, false, null);
            }

            var clips = _clips();
            menu.Items.Add(Item("Add State", () => Add("State", clips.Count > 0 ? clips[0].Value : "")));
            if (clips.Count > 0)
            {
                var one = new MenuItem { Header = "Add State for Clip" };
                foreach (var clip in clips)
                {
                    one.Items.Add(Item(clip.Label, () => Add(Path.GetFileName(clip.Label), clip.Value)));
                }

                menu.Items.Add(one);
            }
            return menu;
        }

        menu.Items.Add(Item("Make Transition", () => _connecting = (true, any ? null : state!.Name)));
        if (state is not null)
        {
            menu.Items.Add(Item(state.Name == document.DefaultState ? "Default State" : "Set as Default State", () => document.DefaultState = state.Name));
            menu.Items.Add(Item("Delete", () =>
            {
                document.RemoveState(state);
                _selection.Select(null, false, null);
            }));
        }

        return menu;
    }

    private (AnimatorGraphState? State, bool Any) NodeAt(AnimatorControllerDocument document, Point at)
    {
        bool Hit(EngineVector2 p) => new Rect(Screen(p), new Size(NodeWidth, NodeHeight)).Contains(at);
        var state = document.States.LastOrDefault(s => Hit(s.Position));
        return (state, state is null && Hit(document.AnyStatePosition));
    }

    private Point Screen(EngineVector2 p) => new(p.X + _pan.X, p.Y + _pan.Y);

    private void DrawNode(DrawingContext context, EngineVector2 position, string title, string subtitle, IBrush border, bool selected, float? progress)
    {
        var rect = new Rect(Screen(position), new Size(NodeWidth, NodeHeight));
        context.DrawRectangle(NodeFill, new Pen(selected ? Selected : border, selected ? 3 : 2), rect, 6, 6);
        context.DrawText(Text(title, ShellTheme.Text), rect.TopLeft + new Point(10, 5));
        if (subtitle.Length > 0)
        {
            context.DrawText(Text(subtitle, ShellTheme.Muted), rect.TopLeft + new Point(10, 24));
        }

        if (progress is { } p)
        {
            context.FillRectangle(PlayingBorder, new Rect(rect.X + 6, rect.Bottom - 6, (NodeWidth - 12) * (p % 1f), 3));
        }
    }

    private string Label(string clip) => clip.Length == 0 ? "(no clip)" : _clips().FirstOrDefault(c => c.Value == clip) is { Label: { } known } ? known : AnimatorControllerDefinition.SpriteClip(clip) is null ? clip : "(missing)";

    private static FormattedText Text(string text, IBrush brush) =>
        new(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, 12, brush);
}

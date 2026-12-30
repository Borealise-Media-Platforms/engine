// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI.Widgets;

/// <summary>Picks a value between <see cref="Minimum"/> and <see cref="Maximum"/> by dragging, clicking the track, or arrow keys when focused.</summary>
public class Slider : UIElement
{
    private float _value, _minimum, _maximum = 1f, _step, _level, _before;

    public Slider() => Focusable = true;

    public float Value
    {
        get => _value;
        set
        {
            var v = Math.Clamp(Step > 0 ? MathF.Round((value - Minimum) / Step) * Step + Minimum : value, Minimum, Math.Max(Minimum, Maximum));
            if (v != _value)
            {
                _value = v;
                InvalidateVisual();
                if (ValueChanged is { } handler)
                {
                    RaiseEvent(nameof(ValueChanged), () => handler(v));
                }
            }
        }
    }

    public float Minimum { get => _minimum; set => SetVisual(ref _minimum, value); }

    public float Maximum { get => _maximum; set => SetVisual(ref _maximum, value); }

    /// <summary>Snapping interval (0 = continuous); also the arrow-key increment (else 1/20 of the range).</summary>
    public float Step { get => _step; set => SetVisual(ref _step, value); }

    /// <summary>
    /// A live meter painted over the track, 0 to 1 of its width (0 hides it and the slider looks normal). Used for a
    /// signal the value sets a threshold on, like an input-sensitivity slider that shows the microphone's loudness.
    /// </summary>
    public float Level { get => _level; set => SetVisual(ref _level, Math.Clamp(value, 0f, 1f)); }

    /// <summary>The meter's colour below the slider's value; null falls back to the faded foreground.</summary>
    public Color? LevelColor { get; set; }

    /// <summary>The meter's colour once it reaches the slider's value; null falls back to the accent.</summary>
    public Color? LevelActiveColor { get; set; }

    public event Action<float>? ValueChanged;

    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight) => new(160f, 20f);

    protected internal override void OnPointerDown(PointerEventArgs e)
    {
        base.OnPointerDown(e);
        _before = Value;
        SetFromPointer(e.Position);
        e.Handled = true;
    }

    protected internal override bool TakesDrag => true;

    /// <summary>A finger going up or down over a slider scrolls the page it is on.</summary>
    protected internal override bool TakesDragAlong(bool sideways) => sideways;

    protected internal override void OnPressLost(PointerEventArgs e)
    {
        base.OnPressLost(e);
        Value = _before;
    }

    protected internal override void OnPointerDrag(PointerEventArgs e) => SetFromPointer(e.Position);

    protected internal override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = Step > 0 ? Step : (Maximum - Minimum) / 20f;
        switch (e.Key)
        {
            case Key.Left or Key.Down when e.Key == Key.Left || !e.MovesFocus:
                Value -= step;
                e.Handled = true;
                break;
            case Key.Right or Key.Up when e.Key == Key.Right || !e.MovesFocus:
                Value += step;
                e.Handled = true;
                break;
            case Key.Home:
                Value = Minimum;
                e.Handled = true;
                break;
            case Key.End:
                Value = Maximum;
                e.Handled = true;
                break;
        }
    }

    protected internal override void Paint(UIPainter painter, in ResolvedStyle style)
    {
        var box = Bounds;
        var fraction = Maximum > Minimum ? (Value - Minimum) / (Maximum - Minimum) : 0f;
        var trackHeight = 6f;
        var track = new Rect(box.X + 8f, box.Y + ((box.Height - trackHeight) / 2f), Math.Max(0f, box.Width - 16f), trackHeight);
        painter.FillRect(track, style.Background, trackHeight / 2f);
        if (_level > 0f)
        {
            var hot = _level >= fraction; // the loudness has passed the threshold the knob marks
            var colour = (hot ? LevelActiveColor ?? style.Accent : LevelColor ?? style.Foreground with { A = style.Foreground.A * 0.3f });
            painter.FillRect(new Rect(track.X, track.Y, track.Width * _level, trackHeight), colour, trackHeight / 2f);
        }
        else
        {
            painter.FillRect(new Rect(track.X, track.Y, track.Width * fraction, trackHeight), style.Accent, trackHeight / 2f);
        }
        var knob = MathF.Min(box.Height, 18f);
        var center = new Vector2(track.X + (track.Width * fraction), box.Y + (box.Height / 2f));
        painter.FillRect(new Rect(center.X - (knob / 2f), center.Y - (knob / 2f), knob, knob), Color.White, knob / 2f);
        if ((State & UIState.Focused) != 0)
        {
            painter.StrokeRect(new Rect(center.X - (knob / 2f) - 2f, center.Y - (knob / 2f) - 2f, knob + 4f, knob + 4f), style.Accent, 2f, (knob / 2f) + 2f);
        }
    }

    private void SetFromPointer(Vector2 position)
    {
        var track = new Rect(Bounds.X + 8f, Bounds.Y, Math.Max(1f, Bounds.Width - 16f), Bounds.Height);
        Value = Minimum + ((Maximum - Minimum) * Math.Clamp((position.X - track.X) / track.Width, 0f, 1f));
    }
}

/// <summary>
/// Shows <see cref="Content"/> through a clipped window that scrolls with the wheel or by dragging the scroll bar.
/// Vertically (the default) the content is laid out at the view's width and its natural height; when
/// <see cref="Horizontal"/> it is a row at the view's height and its natural width (at least the view's, so its
/// <c>Justify</c> still places a short row), with the bar along the bottom and either wheel axis scrolling it. The
/// wheel glides: each notch moves a target and the view eases toward it (<see cref="Smoothing"/>; instant under
/// <see cref="Design.ReducedMotion"/>).
/// </summary>
public class ScrollView : UIElement
{
    private const float BarRoom = 10f; // the strip the content leaves free for the bar

    private float _offset, _target;
    private bool _horizontal, _still, _hugs, _noBar;
    private bool _draggingBar;
    private float _dragStart, _dragOffset;
    private bool _held; // a finger moved it since the last frame

    public ScrollView()
    {
        Overflow = Overflow.Clip;
        HitTestVisible = true;
        Content = AddChild(new Panel { Name = "Content", Layout = LayoutMode.Column, Width = UIUnit.Percent(100) });
    }

    /// <summary>Add children here.</summary>
    public Panel Content { get; }

    /// <summary>Scrolls sideways: <see cref="Content"/> becomes a row. Changing it resets the offset.</summary>
    public bool Horizontal
    {
        get => _horizontal;
        set
        {
            if (value != _horizontal)
            {
                _horizontal = value;
                Content.Layout = value ? LayoutMode.Row : LayoutMode.Column;
                Content.Width = value ? UIUnit.Auto : UIUnit.Percent(100);
                _offset = _target = 0f;
                InvalidateLayout();
            }
        }
    }

    /// <summary>
    /// Does not scroll: <see cref="Content"/> takes the whole view, or gives it its height, as in a plain column. A page
    /// with a scrolling list under a fixed header becomes one long page, or back, by which of the two views is still.
    /// Vertical views only.
    /// </summary>
    public bool Still
    {
        get => _still;
        set
        {
            if (value != _still)
            {
                (_still, _offset, _target) = (value, 0f, 0f);
                InvalidateLayout();
            }
        }
    }

    /// <summary>Wants its content's height instead of a fixed one, and scrolls (with room for the bar) only when it gets less. Vertical views only.</summary>
    public bool HugsContent
    {
        get => _hugs;
        set
        {
            _hugs = value;
            InvalidateLayout();
        }
    }

    /// <summary>Shows the scroll bar, and leaves it its strip. A row of tabs under a finger needs neither.</summary>
    public bool ShowsBar
    {
        get => !_noBar;
        set
        {
            _noBar = !value;
            InvalidateLayout();
        }
    }

    /// <summary>Comes to rest with an element at its first edge: pages, cards, a list with rows that are never cut in two.</summary>
    public bool SnapsToItems { get; set => SetLayout(ref field, value); }

    /// <summary>What there is more of fades out at the edge, so that it is seen that the list goes on.</summary>
    public bool ShowsMore { get; set => SetVisual(ref field, value); }

    /// <summary>How far in from an edge the fade of <see cref="ShowsMore"/> goes.</summary>
    internal const float FadeLength = 28f;

    /// <summary>How much of both edges fades now.</summary>
    internal (float Before, float After) Fades => !ShowsMore ? default : (MathF.Min(_offset, FadeLength), MathF.Min(MathF.Max(0f, MaxOffset - _offset), FadeLength));

    /// <summary>A finger is moving it: it does not go anywhere by itself.</summary>
    internal void Hold() => _held = true;

    /// <summary>The place to rest nearest to an offset; <paramref name="way"/> 1 or -1: the next one that way.</summary>
    private float Rest(float offset, int way = 0)
    {
        var best = way > 0 ? MaxOffset : way < 0 ? 0f : offset;
        var distance = float.MaxValue;
        foreach (var start in Starts().Append(MaxOffset))
        {
            var at = Math.Clamp(start, 0f, MaxOffset);
            var away = way == 0 ? MathF.Abs(at - offset) : (at - offset) * way;
            if (away < distance && (way == 0 || away > 0.5f))
            {
                (best, distance) = (at, away);
            }
        }

        return best;
    }

    /// <summary>Where its elements begin, in pixels from the first edge of all of it.</summary>
    private protected virtual IEnumerable<float> Starts()
    {
        var from = _horizontal ? Content.ContentBounds.X : Content.ContentBounds.Y;
        return Content.Children.Where(c => c.Visible).Select(c => (_horizontal ? c.Bounds.X : c.Bounds.Y) - from);
    }

    private protected float Strip => _noBar ? 0f : BarRoom;

    internal override bool EndlessWidth => _horizontal || base.EndlessWidth;

    internal override bool EndlessHeight => (!_horizontal && !_still) || base.EndlessHeight;

    /// <summary>Pixels scrolled from the top (or the left), 0..<see cref="MaxOffset"/>. Where the player is, not part of a layout.</summary>
    public float ScrollOffset
    {
        get => _offset;
        set
        {
            var v = Math.Clamp(value, 0f, MaxOffset);
            _target = v;
            if (v != _offset)
            {
                _offset = v;
                InvalidateLayout();
            }
        }
    }

    public float ContentHeight { get; private protected set; }

    public float ContentWidth { get; private protected set; }

    public float MaxOffset => Math.Max(0f, _horizontal ? ContentWidth - ContentBounds.Width : ContentHeight - ContentBounds.Height);

    /// <summary>Logical pixels per wheel notch.</summary>
    public float WheelStep { get; set; } = 48f;

    /// <summary>How fast a wheel scroll catches up with its target, per second (0: jumps at once).</summary>
    public float Smoothing { get; set; } = 16f;

    /// <summary>Where the wheel is taking the view; equals <see cref="ScrollOffset"/> once it settles.</summary>
    public float TargetOffset => _target;

    /// <summary>Moves toward <see cref="TargetOffset"/>: a smooth stop, no overshoot.</summary>
    public static float Ease(float offset, float target, float smoothing, float deltaSeconds)
    {
        var next = offset + ((target - offset) * (1f - MathF.Exp(-smoothing * deltaSeconds)));
        return MathF.Abs(target - next) < 0.25f ? target : next;
    }

    /// <summary>Scrolls just enough to show <paramref name="rect"/> (context coordinates).</summary>
    public void ScrollIntoView(Rect rect)
    {
        var view = ContentBounds;
        var (start, length, viewStart, viewLength) = _horizontal
            ? (rect.X, rect.Width, view.X, view.Width)
            : (rect.Y, rect.Height, view.Y, view.Height);
        if (start < viewStart)
        {
            ScrollOffset -= viewStart - start;
        }
        else if (start + length > viewStart + viewLength)
        {
            ScrollOffset += start + length - (viewStart + viewLength);
        }
    }

    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight)
    {
        if (_still && !_horizontal)
        {
            return LayoutEngine.MeasureOuter(Content, availableWidth, availableHeight);
        }

        if (_hugs && !_horizontal)
        {
            var natural = LayoutEngine.MeasureChildren(Content, availableWidth, float.PositiveInfinity); // not Content itself, which is as wide as it is let
            return new(natural.X, Math.Min(availableHeight, natural.Y));
        }

        if (!_horizontal)
        {
            return new(LayoutEngine.MeasureOuter(Content, availableWidth, float.PositiveInfinity).X, Math.Min(availableHeight, 200f));
        }

        var content = LayoutEngine.MeasureOuter(Content, float.PositiveInfinity, availableHeight);
        return new(Math.Min(availableWidth, content.X), content.Y + Strip);
    }

    protected internal override void ArrangeChildren()
    {
        var view = ContentBounds;
        if (_still && !_horizontal)
        {
            (ContentWidth, ContentHeight) = (view.Width, view.Height);
            ChildClip = PaintClip; // like a plain column: a button that grows under the pointer is not cut at the page's edge
            LayoutEngine.Arrange(Content, view, ChildClip);
            return;
        }

        var size = _horizontal
            ? LayoutEngine.Size(Content, float.PositiveInfinity, view.Height - Strip, false, true)
            : LayoutEngine.Size(Content, view.Width - (_hugs ? 0f : Strip), float.PositiveInfinity, true, false);
        if (_hugs && !_horizontal)
        {
            if (size.Y > view.Height + 0.5f)
            {
                size = LayoutEngine.Size(Content, view.Width - Strip, float.PositiveInfinity, true, false);
            }
            else
            {
                ChildClip = PaintClip;
            }
        }

        (ContentWidth, ContentHeight) = (size.X, size.Y);
        KeepInside();
        var box = _horizontal
            ? new Rect(view.X - _offset, view.Y, Math.Max(size.X, view.Width), size.Y)
            : new Rect(view.X, view.Y - _offset, size.X, size.Y);
        LayoutEngine.Arrange(Content, box, ChildClip);
    }

    /// <summary>What it shows got shorter: it is not scrolled past its end.</summary>
    private protected void KeepInside()
    {
        _offset = Math.Clamp(_offset, 0f, MaxOffset);
        _target = Math.Clamp(_target, 0f, MaxOffset);
    }

    protected internal override void OnScroll(PointerEventArgs e)
    {
        if (MaxOffset > 0f)
        {
            var notches = _horizontal && e.Scroll.X != 0f ? e.Scroll.X : e.Scroll.Y;
            var target = Math.Clamp(_target - (notches * WheelStep), 0f, MaxOffset);
            if (SnapsToItems && notches != 0f)
            {
                var near = Rest(target);
                target = MathF.Abs(near - _target) < 0.5f ? Rest(_target, notches < 0f ? 1 : -1) : near;
            }

            if (Smoothing <= 0f || Design.ReducedMotion)
            {
                ScrollOffset = target;
            }
            else
            {
                _target = target;
            }

            e.Handled = true;
        }
    }

    protected internal override bool Tick(float deltaSeconds)
    {
        if (_held || _draggingBar)
        {
            _held = false;
        }
        else if (SnapsToItems && _target == _offset && MaxOffset > 0f && Rest(_offset) is var rest && MathF.Abs(rest - _offset) > 0.5f)
        {
            if (Smoothing <= 0f || Design.ReducedMotion)
            {
                ScrollOffset = rest;
                return true;
            }

            _target = rest;
        }

        if (_target == _offset)
        {
            return false;
        }

        _offset = Ease(_offset, _target, Smoothing, deltaSeconds);
        InvalidateLayout();
        return true;
    }

    protected internal override void OnPointerDown(PointerEventArgs e)
    {
        base.OnPointerDown(e);
        if (Bar() is { } bar && (_horizontal ? e.Position.Y >= bar.Y - 4f : e.Position.X >= bar.X - 4f))
        {
            (_draggingBar, _dragStart, _dragOffset) = (true, Along(e.Position), _offset);
            e.Handled = true;
        }
    }

    protected internal override bool TakesDrag => _draggingBar;

    protected internal override void OnPointerDrag(PointerEventArgs e)
    {
        if (_draggingBar && Bar() is { } bar)
        {
            var travel = _horizontal ? ContentBounds.Width - bar.Width : ContentBounds.Height - bar.Height;
            ScrollOffset = _dragOffset + ((Along(e.Position) - _dragStart) / Math.Max(1f, travel) * MaxOffset);
        }
    }

    protected internal override void OnPointerUp(PointerEventArgs e)
    {
        base.OnPointerUp(e);
        _draggingBar = false;
    }

    protected internal override void PaintOver(UIPainter painter, in ResolvedStyle style)
    {
        if (Bar() is { } bar)
        {
            painter.FillRect(bar, style.Accent with { A = style.Accent.A * 0.55f }, 2f);
        }
    }

    private float Along(Vector2 position) => _horizontal ? position.X : position.Y;

    /// <summary>The scroll bar thumb, or null when everything fits.</summary>
    private Rect? Bar()
    {
        var view = ContentBounds;
        var (length, content) = _horizontal ? (view.Width, ContentWidth) : (view.Height, ContentHeight);
        if (MaxOffset <= (_hugs ? 0.5f : 0f) || content <= 0f || _noBar)
        {
            return null;
        }

        var thumb = Math.Max(20f, length * length / content);
        var along = (length - thumb) * (_offset / MaxOffset);
        return _horizontal
            ? new Rect(view.X + along, view.Y + view.Height - 5f, thumb, 4f)
            : new Rect(view.X + view.Width - 5f, view.Y + along, 4f, thumb);
    }
}

/// <summary>
/// Picks one of <see cref="Options"/> from a list in the context's overlay: below it, or above when there is more room
/// there; at most <see cref="MaxListHeight"/> tall (it scrolls), wide enough for long options (up to
/// <see cref="MaxListWidth"/>), the selected one checked. It fades and slides in; Up/Down move the selection.
/// </summary>
public class Dropdown : UIElement
{
    private readonly TextBlock _block = new();
    private int _selected = -1;
    private readonly FittedText _shownText = new();
    private Panel? _backdrop;
    private ScrollView? _scroll;

    public Dropdown() => Focusable = true;

    public List<string> Options { get; } = [];

    /// <summary>
    /// An image before each option's text (a flag, a logo), by option index, in the box and in the list; an option
    /// past the end, or <see cref="AssetRef.None"/>, has none.
    /// </summary>
    public List<AssetRef> OptionImages { get; } = [];

    /// <summary>The images' size in UI pixels.</summary>
    public Vector2 ImageSize { get; set; } = new(16f, 16f);

    private const float ImageGap = 8f;

    private AssetRef ImageOf(int index) => index >= 0 && index < OptionImages.Count ? OptionImages[index] : AssetRef.None;

    private float ImageRoom => OptionImages.Any(a => !a.IsNone) ? ImageSize.X + ImageGap : 0f;

    public int SelectedIndex
    {
        get => _selected;
        set
        {
            var v = Math.Clamp(value, -1, Options.Count - 1);
            if (v != _selected)
            {
                _selected = v;
                InvalidateLayout();
                if (SelectionChanged is { } handler)
                {
                    RaiseEvent(nameof(SelectionChanged), () => handler(v));
                }
            }
        }
    }

    public string? SelectedOption => _selected >= 0 && _selected < Options.Count ? Options[_selected] : null;

    /// <summary>Shown when nothing is selected.</summary>
    public string Placeholder { get; set; } = "Select...";

    public bool IsOpen => _backdrop is not null;

    public event Action<int>? SelectionChanged;

    /// <summary>The open list's height limit; longer lists scroll.</summary>
    public float MaxListHeight { get; set; } = 280f;

    /// <summary>How wide the list may grow past the box to show long options whole.</summary>
    public float MaxListWidth { get; set; } = 460f;

    /// <summary>Where the list goes: its box and whether it opens upward (context coordinates).</summary>
    public static (Rect List, bool Up) Place(Rect box, Vector2 screen, float contentHeight, float contentWidth, float maxHeight, float maxWidth)
    {
        const float Gap = 4f, Margin = 8f;
        var below = screen.Y - (box.Y + box.Height) - Gap - Margin;
        var above = box.Y - Gap - Margin;
        var wanted = MathF.Min(contentHeight, maxHeight);
        var up = below < wanted && above > below;
        var height = MathF.Max(0f, MathF.Min(wanted, up ? above : below));
        var width = MathF.Min(MathF.Max(box.Width, contentWidth), MathF.Max(box.Width, maxWidth));
        var x = MathF.Max(Margin, MathF.Min(box.X, screen.X - width - Margin));
        var y = up ? box.Y - Gap - height : box.Y + box.Height + Gap;
        return (new Rect(x, y, width, height), up);
    }

    public void Open()
    {
        if (IsOpen || Context is not { } context)
        {
            return;
        }

        // A transparent full-screen backdrop catches clicks outside the list and closes it.
        _backdrop = context.Overlay.AddChild(new Panel { Name = "DropdownBackdrop", Width = UIUnit.Percent(100), Height = UIUnit.Percent(100), HitTestVisible = true, ZIndex = 1000, ModalLayer = true });
        _backdrop.PointerPressed += (_, e) =>
        {
            if (e.Target == _backdrop)
            {
                Close();
            }
        };

        var list = new DropdownList { Layout = LayoutMode.Column };
        var scroll = _scroll = list.AddChild(new ScrollView { Width = UIUnit.Percent(100), Height = UIUnit.Percent(100) });
        scroll.Content.Layout = LayoutMode.Column;
        for (var i = 0; i < Options.Count; i++)
        {
            var index = i;
            var item = scroll.Content.AddChild(new DropdownItem(Options[i], i == _selected, ImageOf(i), ImageSize) { Width = UIUnit.Percent(100), MinHeight = context.LeastTouch });
            item.PointerClicked += (_, _) =>
            {
                SelectedIndex = index;
                Close();
                Focus();
            };
        }

        // Measure the items as laid out (in the context: padding, font), then place the list where it fits.
        _backdrop.AddChild(list);
        var listStyle = list.ResolveStyle();
        var chrome = listStyle.Padding.Vertical + (2 * listStyle.BorderWidth);
        var itemSizes = scroll.Content.Children.Select(c => LayoutEngine.Size(c, float.PositiveInfinity, float.PositiveInfinity, false, false)).ToList();
        var contentHeight = itemSizes.Sum(s => s.Y) + chrome;
        var contentWidth = (itemSizes.Count == 0 ? 0f : itemSizes.Max(s => s.X)) + listStyle.Padding.Horizontal + (2 * listStyle.BorderWidth) + 12f; // room for the scrollbar
        var (box, up) = Place(Bounds, context.Size, contentHeight, contentWidth, MaxListHeight, MaxListWidth);
        (list.Left, list.Top, list.Width, list.Height) = (box.X, box.Y, box.Width, box.Height);
        list.Appear(new Vector2(0f, up ? 6f : -6f), 0f, 0.16f);
        if (_selected >= 0)
        {
            // Open on the selection: scroll it into the middle once laid out.
            var before = itemSizes.Take(_selected).Sum(s => s.Y);
            scroll.ScrollOffset = MathF.Max(0f, before - ((box.Height - chrome) / 2f) + (itemSizes[_selected].Y / 2f));
        }
    }

    public void Close()
    {
        _backdrop?.RemoveFromParent();
        (_backdrop, _scroll) = (null, null);
    }

    protected internal override void OnClick(PointerEventArgs e)
    {
        base.OnClick(e);
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }

        e.Handled = true;
    }

    protected internal override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Up when IsOpen || !e.MovesFocus:
                Move(Math.Max(0, SelectedIndex - 1));
                e.Handled = true;
                break;
            case Key.Down when IsOpen || !e.MovesFocus:
                Move(Math.Min(Options.Count - 1, SelectedIndex + 1));
                e.Handled = true;
                break;
            case Key.Enter or Key.Space when !IsOpen:
                Open();
                e.Handled = true;
                break;
            case Key.Enter when IsOpen:
                Close();
                e.Handled = true;
                break;
            case Key.Escape when IsOpen:
                Close();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Selects <paramref name="index"/>; with the list open, its check follows and stays in view.</summary>
    private void Move(int index)
    {
        SelectedIndex = index;
        if (_scroll is null)
        {
            return;
        }

        var items = _scroll.Content.Children.OfType<DropdownItem>().ToList();
        for (var i = 0; i < items.Count; i++)
        {
            items[i].Selected = i == _selected;
        }

        if (_selected >= 0 && _selected < items.Count)
        {
            _scroll.ScrollIntoView(items[_selected].Bounds);
        }
    }

    protected internal override void OnBlur()
    {
        base.OnBlur();
        if (Context?.Pressed is not DropdownItem)
        {
            Close();
        }
    }

    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight)
    {
        var style = ResolveStyle();
        var widest = Options.Append(Placeholder).Select(o =>
        {
            _block.Get(this, Shown(o), style, float.PositiveInfinity);
            return _block.Size.X;
        }).Max();
        _block.Get(this, Shown(SelectedOption ?? Placeholder), style, float.PositiveInfinity);
        return new Vector2(widest + style.FontSize + ImageRoom, MathF.Max(_block.Size.Y, ImageRoom > 0f ? ImageSize.Y : 0f));
    }

    protected internal override void Paint(UIPainter painter, in ResolvedStyle style)
    {
        base.Paint(painter, style);
        var content = ContentBounds;
        var arrow = style.FontSize * 0.35f;
        painter.PushClip(new Rect(Bounds.X, Bounds.Y, MathF.Max(0f, content.X + content.Width - (2.5f * arrow) - Bounds.X), Bounds.Height)); // the text stops before the arrow
        var textX = content.X;
        if (!ImageOf(_selected).IsNone && Context?.LoadSprite(ImageOf(_selected)) is { } image)
        {
            painter.DrawImage(image.Texture, new Rect(content.X, content.Y + ((content.Height - ImageSize.Y) / 2f), ImageSize.X, ImageSize.Y), Color.White, image.Source(default));
            textX += ImageSize.X + ImageGap;
        }

        var room = MathF.Max(0f, content.X + content.Width - (2.5f * arrow) - textX);
        var text = _shownText.Get(this, Shown(SelectedOption ?? Placeholder), null, style, room, new TextWishes(false, 0, 0f, true, false, TextAlign.Left, false, 1f, 0f));
        painter.DrawText(text.Layout, new Vector2(textX, content.Y + ((content.Height - text.Size.Y) / 2f)), SelectedOption is null ? style.Foreground with { A = style.Foreground.A * 0.55f } : style.Foreground);
        painter.PopClip();
        painter.PushClip(Bounds); // the parent's clip is already pushed (and stays put when this one moves)
        var cx = content.X + content.Width - arrow;
        var cy = content.Y + (content.Height / 2f);
        for (var i = 0; i < (int)arrow; i++)
        {
            // A small downward triangle from stacked bars: no line geometry needed.
            var w = (arrow - i) * 2f;
            painter.FillSolid(new Rect(cx - (w / 2f), cy - (arrow / 2f) + i, w, 1f), style.Foreground);
        }

        painter.PopClip();
    }

    private sealed class DropdownList : Panel;

    /// <summary>An option: its image, its text on one line (clipped), and a check when selected.</summary>
    private sealed class DropdownItem : UIElement
    {
        private readonly Icon _check;

        public DropdownItem(string text, bool selected, AssetRef image, Vector2 imageSize)
        {
            (HitTestVisible, Layout, AlignItems, Gap, Overflow) = (true, LayoutMode.Row, Align.Center, ImageGap, Overflow.Clip);
            if (!image.IsNone)
            {
                AddChild(new Image { Asset = image, Width = imageSize.X, Height = imageSize.Y, HitTestVisible = false });
            }

            AddChild(new Label { Text = text, FlexGrow = 1f, MinWidth = 0f, HitTestVisible = false });
            _check = AddChild(new Icon { Text = Icons.Check });
            Selected = selected;
        }

        public bool Selected
        {
            set
            {
                _check.Visible = value;
                StyleClass = value ? "dropdown-selected" : "";
            }
        }
    }
}

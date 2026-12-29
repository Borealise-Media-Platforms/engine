// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI;

/// <summary>
/// Turns one frame of <see cref="InputView"/> into UI events:
/// <list type="bullet">
/// <item><b>Pointer.</b> Hover enter and exit. A press captures the pointer until release. A finger dragged more than
/// <c>SwipeSlop</c> over a <see cref="ScrollView"/> that can move that way scrolls it instead, and does not click. A click needs press and
/// release on the same element; a second click within 0.4 s is a double click. The wheel bubbles from the hovered
/// element.</item>
/// <item><b>Keys.</b> Sent to the focused element and bubbled to its ancestors. Held editing keys repeat after 0.45 s,
/// 30 times a second; the engine synthesizes the repeat, independent of the OS.</item>
/// <item><b>Unhandled keys.</b> Tab and Shift+Tab move focus in tab order, Enter and Space activate the focused element,
/// Escape lets go of a text field; on anything else it is the game's.</item>
/// <item><b>Steering</b> (<see cref="UIContext.TakesGamepad"/>). Arrows the focused element leaves alone, the D-pad and the left stick go to
/// the next element that way (<see cref="FocusNavigator"/>); held, they step, wait and go on faster. A presses, B goes back.</item>
/// <item><b>Text input</b> goes to the focused element.</item>
/// </list>
/// </summary>
internal sealed class UIInputRouter(UIContext context)
{
    private const float RepeatDelay = 0.45f;
    private const float RepeatInterval = 1f / 30f;
    private const float StepDelay = 0.4f; // a held stick: one step, a pause, then on
    private const float StepInterval = 0.1f;
    private const float DoubleClickSeconds = 0.4f;
    private const float SwipeSlop = 10f; // logical pixels a finger may wander and still tap
    private static readonly Key[] RoutedKeys =
    [
        Key.Tab, Key.Enter, Key.Space, Key.Escape, Key.Backspace, Key.Delete, Key.Left, Key.Right, Key.Up, Key.Down,
        Key.Home, Key.End, Key.PageUp, Key.PageDown, Key.A, Key.C, Key.V, Key.X, Key.Y, Key.Z, Key.Insert,
    ];

    private static readonly Key[] RepeatingKeys = [Key.Backspace, Key.Delete, Key.Left, Key.Right, Key.Up, Key.Down, Key.PageUp, Key.PageDown, Key.Enter];

    private Vector2 _lastPointer = new(float.NaN, float.NaN);
    private Vector2 _pressedAt;
    private ScrollView? _swiped;
    private readonly List<ScrollView> _swipeable = []; // the views under the finger since the press: a list that refreshes takes the pressed row away, not the swipe
    private bool _dragSettled;
    private Key _held;
    private float _heldTime;
    private float _nextRepeat;
    private UIElement? _lastClicked;
    private float _sinceClick = float.MaxValue;
    private float _hoverTime;
    private Tooltip? _tooltip;
    private float _sinceTooltip = float.MaxValue; // moving from one tooltip to the next shows it at once, as on the web
    private bool _tooltipDismissed; // pressing the element closes its tooltip until the pointer leaves it
    private bool _pointerAvailable;
    private (bool Shift, bool Control, bool Alt) _modifiers;

    /// <summary>The key presses the UI used this frame (handled, or taken by focus): gameplay must not act on them too.</summary>
    public List<Key> Taken { get; } = [];

    public List<GamepadButton> TakenButtons { get; } = [];

    public bool TakesStick { get; private set; }

    private Key _pushed; // the way the stick or the D-pad points, as an arrow
    private float _nextStep;
    private float _sinceMove = float.MaxValue;
    private bool _steered;
    private UIElement? _last; // the focused one, to come back to
    private Rect _lastAt;

    private bool IsSteered => context is { TakesGamepad: true, IsSteered: true };

    public void StopNavigating() => _steered = false;

    public void Process(InputView input, float dt, bool pointerBlocked)
    {
        Taken.Clear();
        TakenButtons.Clear();
        TakesStick = false;
        _sinceMove += dt;
        _sinceClick += dt;
        _modifiers = (input.IsKeyDown(Key.ShiftLeft) || input.IsKeyDown(Key.ShiftRight), input.IsKeyDown(Key.ControlLeft) || input.IsKeyDown(Key.ControlRight), input.IsKeyDown(Key.AltLeft) || input.IsKeyDown(Key.AltRight));
        var pointer = input.MousePosition / context.Scale;
        _pointerAvailable = input.MouseAvailable && !pointerBlocked;
        ProcessPointer(input, pointer);
        StartSteering(input);
        var typedFirst = input.WasKeyPressed(Key.Enter); // Enter sends a line: the letters of a slow frame are typed before it, not lost after it
        if (typedFirst)
        {
            ProcessText(input);
        }

        ProcessKeys(input, dt);
        if (!typedFirst)
        {
            ProcessText(input);
        }

        Steer(input, dt);
        if (context.Focused is { } focused && context.CanFocus(focused))
        {
            (_last, _lastAt) = (focused, FocusNavigator.On(focused));
        }

        UpdateTooltip(dt, input.PointerIsTouch);
        context.WantsMouse = _pointerAvailable && (context.Pressed is not null || context.Hovered is not null);
    }

    private void ProcessText(InputView input)
    {
        if (input.TextInput is { Length: > 0 } text && context.Focused is { } focused)
        {
            Route(focused, new TextInputEventArgs { Text = text }, (e, a) => e.OnTextInput(a));
        }
    }

    private void ProcessPointer(InputView input, Vector2 pointer)
    {
        var hit = _pointerAvailable ? context.HitTest(pointer) : null;
        if (hit != context.Hovered)
        {
            var args = Pointer(pointer);
            var previous = context.Hovered;
            context.Hovered = hit;
            (_hoverTime, _tooltipDismissed) = (0f, false);
            previous?.OnPointerExit(args.For(previous));
            hit?.OnPointerEnter(args.For(hit));
            context.MarkVisualDirty();
        }

        if (!input.IsMouseButtonDown(MouseButton.Left))
        {
            _swipeable.Clear();
            _swiped = null; // or it would go along with a swipe in a layer above
        }
        else if (input.PointerIsTouch && !input.WasMouseButtonPressed(MouseButton.Left))
        {
            Swipe(pointer);
        }

        if (context.Pressed is { } captured && pointer != _lastPointer && input.IsMouseButtonDown(MouseButton.Left))
        {
            captured.OnPointerDrag(Pointer(pointer, MouseButton.Left).For(captured));
        }

        _lastPointer = pointer;
        if (input.ScrollDelta != Vector2.Zero && hit is not null)
        {
            var scroll = Pointer(pointer);
            scroll.Scroll = input.ScrollDelta;
            Route(hit, scroll, (e, a) => e.OnScroll(a));
        }

        if (_pointerAvailable && input.WasMouseButtonPressed(MouseButton.Left))
        {
            var target = hit is not null && hit.IsEnabledInHierarchy ? hit : null;
            (context.Pressed, _pressedAt, _swiped, _dragSettled) = (target, pointer, null, false);
            _swipeable.Clear();
            for (var e = hit; e is not null; e = e.Parent)
            {
                if (e is ScrollView view)
                {
                    _swipeable.Add(view);
                }
            }

            context.SetFocus(FocusableAncestor(target));
            context.FocusVisible = false;
            if (target is not null)
            {
                Route(target, Pointer(pointer, MouseButton.Left), (e, a) => e.OnPointerDown(a));
            }

            context.MarkVisualDirty();
        }

        if (input.WasMouseButtonReleased(MouseButton.Left) && context.Pressed is { } pressed)
        {
            context.Pressed = null;
            var up = Pointer(pointer, MouseButton.Left);
            pressed.OnPointerUp(up.For(pressed));
            if (ReleasedOver(pressed, hit, pointer) && pressed.IsEnabledInHierarchy)
            {
                var count = _lastClicked == pressed && _sinceClick < DoubleClickSeconds ? 2 : 1;
                (_lastClicked, _sinceClick) = (pressed, 0f);
                var click = Pointer(pointer, MouseButton.Left);
                (click.ClickCount, click.Target) = (count, pressed);
                pressed.OnClick(click.For(pressed));
            }

            context.MarkVisualDirty();
        }
    }

    /// <summary>Drag-to-scroll for touch: past the slop the press is let go (no click) and the finger moves the view.</summary>
    private void Swipe(Vector2 pointer)
    {
        if (_swiped is null && !_dragSettled && Vector2.Distance(pointer, _pressedAt) > SwipeSlop)
        {
            var moved = pointer - _pressedAt;
            var sideways = MathF.Abs(moved.X) > MathF.Abs(moved.Y);
            var pressed = context.Pressed;
            if (pressed?.TakesDragAlong(sideways) == true)
            {
                _dragSettled = true; // its own now, wherever the finger goes next
            }
            else if (_swipeable.Find(v => v.Context == context && v.Horizontal == sideways && v.MaxOffset > 0f) is { } view)
            {
                (_swiped, context.Pressed) = (view, null);
                pressed?.OnPressLost(Pointer(pointer, MouseButton.Left).For(pressed));
                context.MarkVisualDirty();
            }
        }

        if (_swiped is { } scrolled)
        {
            var step = _lastPointer - pointer;
            scrolled.Hold();
            scrolled.ScrollOffset += scrolled.Horizontal ? step.X : step.Y;
        }
    }

    /// <summary>
    /// A release counts as a click over the pressed element, or inside its unscaled bounds: a button that shrinks while
    /// pressed keeps a click released near its edge.
    /// </summary>
    private static bool ReleasedOver(UIElement pressed, UIElement? hit, Vector2 pointer)
    {
        if (hit is not null && UIContext.IsSelfOrAncestor(pressed, hit))
        {
            return true;
        }

        var inParent = pressed.Parent is { } parent ? parent.ToLayout(pointer) : pointer;
        return pressed.ClipBounds.Contains(inParent - pressed.Translate);
    }

    private PointerEventArgs Pointer(Vector2 position, MouseButton button = default) =>
        new() { Position = position, ContextPosition = position, Button = button, Shift = _modifiers.Shift, Control = _modifiers.Control, Alt = _modifiers.Alt };

    private void ProcessKeys(InputView input, float dt)
    {
        var control = input.IsKeyDown(Key.ControlLeft) || input.IsKeyDown(Key.ControlRight);
        var shift = input.IsKeyDown(Key.ShiftLeft) || input.IsKeyDown(Key.ShiftRight);
        var alt = input.IsKeyDown(Key.AltLeft) || input.IsKeyDown(Key.AltRight);
        foreach (var key in RoutedKeys)
        {
            if (input.WasKeyPressed(key))
            {
                (_held, _heldTime, _nextRepeat) = (key, 0f, RepeatDelay);
                Press(key, repeat: false);
            }
        }

        if (_held != Key.Unknown && input.IsKeyDown(_held) && Array.IndexOf(RepeatingKeys, _held) >= 0)
        {
            _heldTime += dt;
            while (_heldTime >= _nextRepeat)
            {
                _nextRepeat += RepeatInterval;
                Press(_held, repeat: true);
            }
        }
        else if (_held != Key.Unknown && !input.IsKeyDown(_held))
        {
            _held = Key.Unknown;
        }

        void Press(Key key, bool repeat)
        {
            if (Dispatch(key, control, shift, alt, repeat))
            {
                Taken.Add(key);
            }
        }
    }

    /// <summary>A screen that opened, or came back to the top, shows its focus to whoever has no mouse in hand; one whose focused element went away passes it on.</summary>
    private void StartSteering(InputView input)
    {
        if (!IsSteered)
        {
            _steered = false;
            return;
        }

        if (!_steered)
        {
            _steered = true;
            (_pushed, _nextStep) = (Pushed(input), float.MaxValue); // held since before: the character ran, the menu does not
            if (input.LastDevice == InputDevice.Gamepad || context.FollowsWalking)
            {
                ShowFocus();
            }
        }
        else if (context.FocusVisible && (context.Focused is null || !context.CanFocus(context.Focused)) && _last is { } gone && !context.CanFocus(gone))
        {
            FocusOn(FocusNavigator.Nearest(_lastAt, FocusableElements()));
        }
    }

    private void Steer(InputView input, float dt)
    {
        if (!IsSteered || !context.Visible)
        {
            return;
        }

        if (HasFocusable)
        {
            TakesStick = true;
            TakenButtons.AddRange(Arrows.Select(a => a.Button).Where(input.IsGamepadButtonDown));
            var pushed = Pushed(input);
            var isNew = pushed != _pushed;
            _nextStep = isNew ? StepDelay : _nextStep - dt;
            _pushed = pushed;
            if (pushed != Key.Unknown && (isNew || _nextStep <= 0f))
            {
                _nextStep = isNew ? StepDelay : StepInterval;
                Dispatch(pushed, control: false, shift: false, alt: false, repeat: !isNew);
            }

            if (input.WasGamepadButtonPressed(GamepadButton.A))
            {
                TakenButtons.Add(GamepadButton.A);
                if (!context.FocusVisible || context.Focused is not { } focused || !context.CanFocus(focused))
                {
                    ShowFocus(); // nobody presses what they do not see
                }
                else if (!focused.WantsKeyboard)
                {
                    Dispatch(Key.Enter, control: false, shift: false, alt: false, repeat: false);
                }
            }
        }

        if (input.WasGamepadButtonPressed(GamepadButton.B) && context.Visible)
        {
            var args = new KeyEventArgs { Key = Key.Escape, MovesFocus = true };
            if (context.Focused is { WantsKeyboard: false } focused)
            {
                Route(focused, args, (e, a) => e.OnKeyDown(a)); // an open list, a dialog
            }

            if (args.Handled || context.Back?.Invoke(true) == true)
            {
                TakenButtons.Add(GamepadButton.B);
            }
        }
    }

    private static readonly (GamepadButton Button, Key Key)[] Arrows =
        [(GamepadButton.DpadUp, Key.Up), (GamepadButton.DpadDown, Key.Down), (GamepadButton.DpadLeft, Key.Left), (GamepadButton.DpadRight, Key.Right)];

    private Key Pushed(InputView input)
    {
        foreach (var (button, key) in Arrows)
        {
            if (input.IsGamepadButtonDown(button))
            {
                return key;
            }
        }

        var stick = input.LeftStick;
        var way = MathF.Abs(stick.X) > MathF.Abs(stick.Y) ? (stick.X > 0f ? Key.Right : Key.Left) : stick.Y > 0f ? Key.Up : Key.Down;
        return stick.Magnitude > (way == _pushed ? 0.3f : 0.5f) ? way : Key.Unknown; // one held near the edge does not step twice
    }

    /// <summary>Shows where the focus is; without one, puts it where it last was, else on the first element.</summary>
    private void ShowFocus()
    {
        if (context.Focused is not { } focused || !context.CanFocus(focused))
        {
            var all = FocusableElements().ToList();
            FocusOn(_last is not null && all.Contains(_last) ? _last : all.Find(e => context.FirstFocus.Length > 0 && e.Name == context.FirstFocus) ?? InTabOrder(all).FirstOrDefault());
            return;
        }

        context.FocusVisible = true;
        context.MarkVisualDirty();
    }

    private void FocusOn(UIElement? element)
    {
        context.SetFocus(element);
        if (element is null)
        {
            _last = null;
            return;
        }

        context.FocusVisible = true;
        context.MarkVisualDirty();
        for (var e = element.Parent; e is not null; e = e.Parent)
        {
            if (e is ScrollView view)
            {
                view.ScrollIntoView(element.Bounds);
                context.LayoutIfDirty();
            }
        }
    }

    private void Move(Key direction)
    {
        _sinceMove = 0f;
        if (context.Focused is not { } focused || !context.CanFocus(focused))
        {
            ShowFocus();
            return;
        }

        if (Next(focused, direction) is { } next)
        {
            FocusOn(next);
            return;
        }

        context.FocusVisible = true;
        context.MarkVisualDirty();
        for (var e = focused.Parent; e is not null; e = e.Parent)
        {
            if (e is ScrollView { MaxOffset: > 0f } view && view.Horizontal == direction is Key.Left or Key.Right)
            {
                view.ScrollOffset += direction is Key.Up or Key.Left ? -view.WheelStep : view.WheelStep; // text after the last button
                return;
            }
        }
    }

    public UIElement? Next(UIElement from, Key direction)
    {
        var all = FocusableElements().ToList();
        var name = direction switch { Key.Up => from.FocusUp, Key.Down => from.FocusDown, Key.Left => from.FocusLeft, _ => from.FocusRight };
        return (name.Length > 0 ? all.Find(e => e.Name == name) : null) ?? FocusNavigator.Next(from, all, direction);
    }

    /// <summary>True when the UI used the key.</summary>
    private bool Dispatch(Key key, bool control, bool shift, bool alt, bool repeat)
    {
        var args = new KeyEventArgs { Key = key, Control = control, Shift = shift, Alt = alt, Repeat = repeat, MovesFocus = IsSteered };
        if (key is Key.Enter or Key.Space && context.Focused is { WantsKeyboard: false } gone && !context.CanFocus(gone))
        {
            context.SetFocus(null); // switched off or hidden since it was chosen: there is nothing to press
        }

        if (context.Focused is { } focused)
        {
            Route(focused, args, (e, a) => e.OnKeyDown(a));
        }

        if (args.Handled)
        {
            return true;
        }

        switch (key)
        {
            case Key.Tab when !repeat && context.MovesFocusOnTab:
                MoveFocus(shift ? -1 : 1);
                return false;
            case Key.Up or Key.Down or Key.Left or Key.Right when IsSteered && !(control || shift || alt) && HasFocusable:
                if (!repeat || _sinceMove >= StepInterval * 0.9f)
                {
                    Move(key);
                }

                return true;
            case Key.Enter or Key.Space when context.Focused is { } target && !repeat:
                target.OnClick(new PointerEventArgs { Position = target.Bounds.Center, ContextPosition = target.ToContext(target.Bounds.Center), Button = MouseButton.Left, ClickCount = 1, Target = target });
                context.MarkVisualDirty();
                return true; // Space on a focused button clicks it, and does not also jump
            case Key.Escape when context.WantsKeyboard:
                context.SetFocus(null);
                return true; // the first Escape lets go of the field; the next one is the game's
            case Key.Escape when !repeat && context.MayGoBack:
                return context.Back?.Invoke(false) == true;
        }

        return false;
    }

    public bool HasFocusable => FocusableElements().Any();

    private IEnumerable<UIElement> FocusableElements() => context.Overlay.Descendants().Concat(context.Root.Descendants())
        .Where(e => e.Focusable && e.IsEnabledInHierarchy && e.IsInteractiveInHierarchy && UIContext.IsShown(e))
        .Where(e => context.FocusScope is not { } scope || UIContext.IsSelfOrAncestor(scope, e));

    private void MoveFocus(int direction)
    {
        var order = InTabOrder(FocusableElements()).ToList();
        if (order.Count == 0)
        {
            return;
        }

        var current = context.Focused is { } f ? order.IndexOf(f) : -1;
        var next = current < 0 ? (direction > 0 ? 0 : order.Count - 1) : (current + direction + order.Count) % order.Count;
        FocusOn(order[next]);
    }

    private static IEnumerable<UIElement> InTabOrder(IEnumerable<UIElement> elements) => elements.OrderBy(e => e.TabIndex); // equal ones stay in the tree's order

    // A finger leaves its "hover" where it tapped, so touch input never shows tooltips (they would stay up).
    private void UpdateTooltip(float dt, bool touch)
    {
        _hoverTime += dt;
        _sinceTooltip = _tooltip is not null ? 0f : _sinceTooltip + dt;
        _tooltipDismissed |= context.Pressed is not null;
        var anchor = context.Hovered;
        var text = anchor?.HoverText;
        var show = text is not null && !touch && !_tooltipDismissed && (_hoverTime >= context.TooltipDelay || _sinceTooltip < TooltipSkipDelay);
        if (_tooltip is not null && (!show || _tooltip.Text != text))
        {
            HideTooltip(_tooltip);
            _tooltip = null;
        }

        if (show && _tooltip is null)
        {
            var tooltip = _tooltip = context.Overlay.AddChild(new Tooltip { Text = text!, ZIndex = int.MaxValue });
            tooltip.Place(anchor!.Bounds, context.Size);
            (tooltip.Opacity, tooltip.Translate) = (0f, new Vector2(0f, tooltip.Below ? -TooltipSlide : TooltipSlide));
            tooltip.AnimateOpacity(1f, TooltipIn).AnimateTranslate(Vector2.Zero, TooltipIn);
        }
    }

    private const float TooltipSlide = 4f, TooltipSkipDelay = 0.3f;
    private static readonly Motion TooltipIn = Motion.Tween(0.14f), TooltipOut = Motion.Tween(0.1f);

    private static void HideTooltip(Tooltip tooltip)
    {
        tooltip.AnimateOpacity(0f, TooltipOut).AnimateTranslate(new Vector2(0f, tooltip.Below ? -TooltipSlide : TooltipSlide), TooltipOut);
        tooltip.After(0.1f, tooltip.RemoveFromParent);
    }

    private static UIElement? FocusableAncestor(UIElement? element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e.Focusable)
            {
                return e;
            }
        }

        return null;
    }

    private static void Route<T>(UIElement target, T args, Action<UIElement, T> invoke)
        where T : UIEventArgs
    {
        args.Target = target;
        for (var e = target; e is not null && !args.Handled; e = e.Parent)
        {
            (args as PointerEventArgs)?.For(e);
            invoke(e, args);
        }
    }
}

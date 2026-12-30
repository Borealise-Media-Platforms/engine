// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>
/// Base of everything in a UI tree. It has a parent and children, layout properties, a style, interaction state and
/// event hooks. Changing a property marks the context's layout or geometry dirty: nothing is recomputed until the next
/// update, and only when something changed.
/// <para>
/// Coordinates are logical pixels with the origin at the top-left of the UI viewport, y down. The context maps them to
/// window pixels with its scale (see <see cref="UIContext.Scale"/>).
/// </para>
/// </summary>
public partial class UIElement
{
    private readonly List<UIElement> _children = [];
    private UIUnit _width, _height, _left, _top, _right, _bottom;
    private float _minWidth, _minHeight, _maxWidth = float.PositiveInfinity, _maxHeight = float.PositiveInfinity;
    private Thickness _margin;
    private Vector2 _anchor, _pivot;
    private AssetRef? _backgroundAsset;
    private Thickness _backgroundSlice;
    private float _backgroundScale = 1f;
    private LayoutMode _layout;
    private float _gap, _flexGrow, _flexShrink;
    private FlexFrom _flexFrom;
    private Justify _justify;
    private Align _alignItems = Align.Stretch;
    private Align? _alignSelf;
    private int _gridColumns = 2, _zIndex;
    private Overflow _overflow;
    private bool _visible = true, _enabled = true;
    private string? _styleClass;

    /// <summary>What the layout pass running now measured for this element.</summary>
    internal LayoutEngine.Sizes Measured;

    public string Name { get; set; } = "";

    public UIElement? Parent { get; private set; }

    public IReadOnlyList<UIElement> Children => _children;

    /// <summary><see cref="Children"/> for the loops of every frame: walking the interface makes an enumerator each time.</summary>
    internal List<UIElement> ChildList => _children;

    /// <summary>The context whose tree contains this element; null while detached.</summary>
    public UIContext? Context { get; private set; }

    // Layout

    public UIUnit Width { get => _width; set => SetLayout(ref _width, value); }

    public UIUnit Height { get => _height; set => SetLayout(ref _height, value); }

    public float MinWidth { get => _minWidth; set => SetLayout(ref _minWidth, value); }

    public float MinHeight { get => _minHeight; set => SetLayout(ref _minHeight, value); }

    public float MaxWidth { get => _maxWidth; set => SetLayout(ref _maxWidth, value); }

    public float MaxHeight { get => _maxHeight; set => SetLayout(ref _maxHeight, value); }

    /// <summary><see cref="MinWidth"/> and <see cref="MinHeight"/>, or <see cref="UIContext.LeastTouch"/> for a control if that is more.</summary>
    internal float LeastWidth => MathF.Max(_minWidth, TouchTarget);

    internal float LeastHeight => MathF.Max(_minHeight, TouchTarget);

    /// <summary>
    /// Inside a list that scrolls there is no end to that side to be a part of: a percentage of it is as good as <see cref="UIUnit.Auto"/>,
    /// down to the first element with a length of its own.
    /// </summary>
    internal virtual bool EndlessWidth => _width.Kind != UIUnitKind.Pixels && Parent is { EndlessWidth: true };

    /// <inheritdoc cref="EndlessWidth"/>
    internal virtual bool EndlessHeight => _height.Kind != UIUnitKind.Pixels && Parent is { EndlessHeight: true };

    private float TouchTarget => Focusable && Context is { LeastTouch: > 0f and var least } ? least : 0f;

    public Thickness Margin { get => _margin; set => SetLayout(ref _margin, value); }

    /// <summary>Offset from the anchor point, for children of <see cref="LayoutMode.Absolute"/> parents.</summary>
    public UIUnit Left { get => _left; set => SetLayout(ref _left, value); }

    public UIUnit Top { get => _top; set => SetLayout(ref _top, value); }

    /// <summary>
    /// Distance from the right edge of the parent's content box, for children of <see cref="LayoutMode.Absolute"/> parents. With <see cref="Left"/>
    /// too, which then counts from the left edge, the element holds both edges and is as wide as they leave, up to <see cref="MaxWidth"/>
    /// (<see cref="Pivot"/> says where it is then). Without, it stands at the right edge. <see cref="Anchor"/> does nothing on that axis.
    /// </summary>
    public UIUnit Right { get => _right; set => SetLayout(ref _right, value); }

    /// <summary>Distance from the bottom edge: as <see cref="Right"/>, with <see cref="Top"/> and <see cref="MaxHeight"/>.</summary>
    public UIUnit Bottom { get => _bottom; set => SetLayout(ref _bottom, value); }

    /// <summary>Point of the parent's content box the element is placed at: (0,0) top-left, (0.5,0.5) center, (1,1) bottom-right.</summary>
    public Vector2 Anchor { get => _anchor; set => SetLayout(ref _anchor, value); }

    /// <summary>Point of the element that sits on the anchor: (0.5,0.5) centers it there.</summary>
    public Vector2 Pivot { get => _pivot; set => SetLayout(ref _pivot, value); }

    /// <summary>How this element places its children.</summary>
    public LayoutMode Layout { get => _layout; set => SetLayout(ref _layout, value); }

    /// <summary>Space between children of rows, columns and grids.</summary>
    public float Gap { get => _gap; set => SetLayout(ref _gap, value); }

    /// <summary>Space between the lines of a row or column that wraps, and between the rows of a grid; null: as <see cref="Gap"/>.</summary>
    public float? LineGap { get; set => SetLayout(ref field, value); }

    /// <summary>
    /// A row whose children do not fit goes on in the next line, and a column beside itself. A child longer than the line has one of its own, and
    /// shrinks if it can. Where there is no end to the line (a list that scrolls that way) it is one line.
    /// </summary>
    public bool WrapsLines { get; set => SetLayout(ref field, value); }

    /// <summary>The least width of a grid's cells: there are as many columns as fit, at least one, and they share the width. 0: <see cref="GridColumns"/> says how many.</summary>
    public float GridCell { get; set => SetLayout(ref field, MathF.Max(0f, value)); }

    /// <summary>
    /// All rows of a grid, and all lines of what wraps, are as high as the highest; <see cref="AlignItems"/> says where in its cell a child of a
    /// grid is then. Off: each is as high as it needs, and children of a grid stand at the top.
    /// </summary>
    public bool EvenRows { get; set => SetLayout(ref field, value); }

    /// <summary>
    /// Its shape, width through height (16 / 9 is 1.778): with one side given, the other follows. 0: none. Two given sides, by numbers or by the edges it
    /// holds, leave it nothing to do, and the smallest and largest sizes are stronger.
    /// </summary>
    public float Aspect { get; set => SetLayout(ref field, float.IsFinite(value) ? MathF.Max(0f, value) : 0f); }

    /// <summary><see cref="Aspect"/>, or what a picture says.</summary>
    internal virtual float ShapeOf => Aspect;

    /// <summary>The texts right in it, of buttons too, are all as large as the one that had to shrink most (<see cref="Widgets.TextElement.ShrinkTo"/>).</summary>
    public bool EvenText { get; set => SetLayout(ref field, value); }

    public Justify Justify { get => _justify; set => SetLayout(ref _justify, value); }

    /// <summary>Cross-axis placement of children of rows and columns.</summary>
    public Align AlignItems { get => _alignItems; set => SetLayout(ref _alignItems, value); }

    /// <summary>Overrides the parent's <see cref="AlignItems"/> for this element.</summary>
    public Align? AlignSelf { get => _alignSelf; set => SetLayout(ref _alignSelf, value); }

    /// <summary>Share of a row's or column's free space this element takes (0 = none).</summary>
    public float FlexGrow { get => _flexGrow; set => SetLayout(ref _flexGrow, value); }

    /// <summary>
    /// How much this element gives back when a row or column is too short, down to its smallest size (0 = nothing, but one that grows
    /// gives back as it grows).
    /// </summary>
    public float FlexShrink { get => _flexShrink; set => SetLayout(ref _flexShrink, value); }

    /// <summary>What a growing element starts from: <see cref="FlexFrom.Zero"/> makes equal parts.</summary>
    public FlexFrom FlexFrom { get => _flexFrom; set => SetLayout(ref _flexFrom, value); }

    public int GridColumns { get => _gridColumns; set => SetLayout(ref _gridColumns, Math.Max(1, value)); }

    public Overflow Overflow { get => _overflow; set => SetLayout(ref _overflow, value); }

    /// <summary>Order among siblings for drawing and hit testing; higher is on top. Equal values keep child order.</summary>
    public int ZIndex { get => _zIndex; set => SetLayout(ref _zIndex, value); }

    public bool Visible { get => _visible; set => SetLayout(ref _visible, value); }

    /// <summary>
    /// False: the element and its descendants take no pointer input and cannot be focused, but keep their look (an
    /// element playing its exit, <see cref="UITransitions.Present{T}"/>). <see cref="Enabled"/> also greys them out.
    /// </summary>
    public bool Interactive { get; set; } = true;

    /// <summary>True when this element and all its ancestors take input (<see cref="Interactive"/>).</summary>
    public bool IsInteractiveInHierarchy => Interactive && (Parent?.IsInteractiveInHierarchy ?? true);

    /// <summary>Disabled elements (and their descendants) ignore input and use the disabled style.</summary>
    public bool Enabled { get => _enabled; set => SetVisual(ref _enabled, value); }

    /// <summary>True when this element and all its ancestors are enabled.</summary>
    public bool IsEnabledInHierarchy => Enabled && (Parent?.IsEnabledInHierarchy ?? true);

    /// <summary>Whether the element can take keyboard focus (by click or Tab).</summary>
    public virtual bool Focusable { get; set; }

    /// <summary>Tab order; elements with equal values follow tree order.</summary>
    public int TabIndex { get; set; }

    /// <summary>
    /// The <see cref="Name"/> of the element an arrow or a gamepad goes to from here (<see cref="UIContext.TakesGamepad"/>). Empty: the nearest one that way.
    /// </summary>
    public string FocusUp { get; set; } = "";

    /// <inheritdoc cref="FocusUp"/>
    public string FocusDown { get; set; } = "";

    /// <inheritdoc cref="FocusUp"/>
    public string FocusLeft { get; set; } = "";

    /// <inheritdoc cref="FocusUp"/>
    public string FocusRight { get; set; } = "";

    /// <summary>Shown after the pointer rests on the element for <see cref="UIContext.TooltipDelay"/>.</summary>
    public string? Tooltip { get; set; }

    /// <summary>What is shown there: the tooltip, or a text that is cut.</summary>
    internal virtual string? HoverText => Tooltip;

    /// <summary>What an action raised in here does before the screen hears of it; true: nobody else has to (a row of a list made from data).</summary>
    internal Func<string, bool>? TakesAction { get; set; }

    /// <summary>Receives pointer events; null decides by type (containers without a background let the pointer through).</summary>
    public bool? HitTestVisible { get; set; }

    /// <summary>
    /// A full-screen layer in the overlay that holds the pointer while it is shown (a dropdown's backdrop, a dialog's
    /// scrim): its context then gets the pointer and draws before contexts that sort above it (<see cref="UIContext.Modal"/>).
    /// </summary>
    public bool ModalLayer { get; set; }

    /// <summary>Name of an action raised through <see cref="UIContext.ActionInvoked"/> when the element is activated (serializable, unlike delegates).</summary>
    public string? Action { get; set; }

    // Style

    /// <summary>Space-separated theme classes, e.g. "primary large" (theme selectors ".primary"). They may change its size.</summary>
    public string? StyleClass { get => _styleClass; set => SetLayout(ref _styleClass, value); }

    /// <summary>This element's own style, over the theme.</summary>
    public UIStyle Style { get; } = UIStyle.OfElement();

    /// <summary>This element's own style per state, over everything else.</summary>
    public Dictionary<UIState, UIStyle> StateStyles { get; } = [];

    private static readonly UITheme FallbackTheme = UITheme.Dark; // UITheme.Dark builds a new theme on every read
    private ResolvedStyle _resolved;
    private (long Version, long Own, UITheme? Theme, UIState State, string? Class, Graphics.Text.Font? DefaultFont, int States) _resolvedKey;

    public Color? BackgroundColor { get => Style.Background; set { Style.Background = value; InvalidateVisual(); } }

    /// <summary>Painted instead of <see cref="BackgroundColor"/> when set (<see cref="UIStyle.BackgroundGradient"/>).</summary>
    public Gradient? BackgroundGradient { get => Style.BackgroundGradient; set { Style.BackgroundGradient = value; InvalidateVisual(); } }

    /// <summary>Frosted glass behind the background (<see cref="UIStyle.Backdrop"/>).</summary>
    public bool Frosted { get => Style.Backdrop ?? false; set { Style.Backdrop = value; InvalidateVisual(); } }

    public Color? TextColor { get => Style.Foreground; set { Style.Foreground = value; InvalidateVisual(); } }

    public Color? BorderColor { get => Style.BorderColor; set { Style.BorderColor = value; InvalidateVisual(); } }

    public float? BorderWidth { get => Style.BorderWidth; set { Style.BorderWidth = value; InvalidateLayout(); } }

    public float? CornerRadius { get => Style.CornerRadius; set { Style.CornerRadius = value; InvalidateVisual(); } }

    /// <summary>
    /// A texture asset drawn as the background instead of the colour (which then tints it, white when unset), nine-sliced
    /// by <see cref="BackgroundSlice"/>: speech bubbles, pixel-art panels and frames. Set the texture's filter to point
    /// for pixel art.
    /// </summary>
    public AssetRef? BackgroundAsset { get => _backgroundAsset; set => SetVisual(ref _backgroundAsset, value); }

    /// <summary>The frame of <see cref="BackgroundAsset"/> on each side, in texels; zero stretches the whole texture.</summary>
    public Thickness BackgroundSlice { get => _backgroundSlice; set => SetVisual(ref _backgroundSlice, value); }

    /// <summary>Logical pixels per texel of the background's frame (2 draws pixel art at double size).</summary>
    public float BackgroundScale { get => _backgroundScale; set => SetVisual(ref _backgroundScale, value); }

    public Thickness? Padding { get => Style.Padding; set { Style.Padding = value; InvalidateLayout(); } }

    /// <summary>The font a layout asks for that could not be loaded: the default one shows, and saving the layout keeps this.</summary>
    public string? MissingFont { get; set; }

    /// <summary>Its text does not fit it as it is laid out now: it ends in an ellipsis, or is cut.</summary>
    public virtual bool IsTextCut => false;

    /// <summary>The UI Editor does not warn about it: it reaches out of the screen on purpose. The game does nothing with this.</summary>
    public bool WithoutWarnings { get; set; }

    /// <summary>
    /// On a phone its content stays off the camera in the screen, the round corners and the strip for gestures, while its background goes to the
    /// edges (<see cref="Screen.SafeArea"/>). For the main panel, which fills the screen. Elsewhere it does nothing. Off by default.
    /// </summary>
    public bool KeepsToSafeArea { get; set => SetLayout(ref field, value); }

    public Font? Font { get => Style.Font; set { Style.Font = value; InvalidateLayout(); } }

    public float? FontSize { get => Style.FontSize; set { Style.FontSize = value; InvalidateLayout(); } }

    public float? Opacity { get => Style.Opacity; set { Style.Opacity = value; InvalidateVisual(); } }

    // Results of layout (logical pixels, context coordinates)

    /// <summary>Border box after the last layout.</summary>
    public Rect Bounds { get; internal set; }

    /// <summary>Bounds minus border and padding: where children and content go.</summary>
    public Rect ContentBounds { get; internal set; }

    /// <summary>The visible part of the element after ancestors' clipping (where it can be hit).</summary>
    public Rect ClipBounds { get; internal set; }

    /// <summary>The clip the element's own drawing uses (its parent's child clip).</summary>
    internal Rect PaintClip { get; set; }

    /// <summary>The rounded box (and its radius) the element's own drawing is cut to: the nearest clipping ancestor with a radius.</summary>
    internal (Rect Box, float Radius) PaintRound { get; set; }

    /// <summary>The rounded box its children are cut to: its own with <see cref="Overflow.Clip"/> and a radius, else <see cref="PaintRound"/>.</summary>
    internal (Rect Box, float Radius) ChildRound { get; set; }

    /// <summary>The clip its children draw within: <see cref="ClipBounds"/> with <see cref="Overflow.Clip"/>, else the parent's.</summary>
    internal Rect ChildClip { get; set; }

    /// <summary>Hover, pressed, focused, disabled, checked.</summary>
    public UIState State
    {
        get
        {
            var state = UIState.Normal;
            if (!IsEnabledInHierarchy)
            {
                return UIState.Disabled | (IsChecked ? UIState.Checked : 0);
            }

            if (Context is { } context)
            {
                state |= context.Hovered == this ? UIState.Hover : 0;
                state |= context.Pressed == this ? UIState.Pressed : 0;
                state |= context.Focused == this ? UIState.Focused : 0;
            }

            return state | (IsChecked ? UIState.Checked : 0);
        }
    }

    /// <summary>For toggles and radio buttons: drives the <c>:checked</c> style.</summary>
    protected virtual bool IsChecked => false;

    /// <summary>Theme type selector; the class name unless overridden.</summary>
    protected virtual string StyleType => GetType().Name;

    /// <summary>Default for <see cref="HitTestVisible"/>: interactive widgets and elements with a background.</summary>
    protected virtual bool DefaultHitTestVisible => Focusable || (Style.Background is { A: > 0f }) || Style.BackgroundGradient is not null;

    /// <summary>True while focused text input should take the keyboard from gameplay.</summary>
    public virtual bool WantsKeyboard => false;

    /// <summary>Adds <paramref name="child"/> as the last child (moving it from any previous parent).</summary>
    public T AddChild<T>(T child)
        where T : UIElement => InsertChild(_children.Count, child);

    public T InsertChild<T>(int index, T child)
        where T : UIElement
    {
        ArgumentNullException.ThrowIfNull(child);
        for (var a = this; a is not null; a = a.Parent)
        {
            if (a == child)
            {
                throw new InvalidOperationException($"'{child.Name}' cannot be added to itself or its own descendant.");
            }
        }

        child.RemoveFromParent();
        _children.Insert(Math.Clamp(index, 0, _children.Count), child);
        child.Parent = this;
        Context?.MarkTreeChanged();
        child.Attach(Context);
        InvalidateLayout();
        return child;
    }

    public bool RemoveChild(UIElement child)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (child.Parent != this)
        {
            return false;
        }

        _children.Remove(child);
        child.Parent = null;
        Context?.MarkTreeChanged();
        child.Attach(null);
        InvalidateLayout();
        return true;
    }

    public void RemoveFromParent() => Parent?.RemoveChild(this);

    public void ClearChildren()
    {
        while (_children.Count > 0)
        {
            RemoveChild(_children[^1]);
        }
    }

    /// <summary>Moves this element among its siblings (draw and tab order).</summary>
    public void SetSiblingIndex(int index)
    {
        if (Parent is { } parent)
        {
            parent._children.Remove(this);
            parent._children.Insert(Math.Clamp(index, 0, parent._children.Count), this);
            Context?.MarkTreeChanged();
            parent.InvalidateLayout();
        }
    }

    /// <summary>The first descendant (depth first) with this name, or null.</summary>
    public UIElement? Find(string name)
    {
        foreach (var child in _children)
        {
            if (child.Name == name)
            {
                return child;
            }

            if (child.Find(name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    public T? Find<T>(string name)
        where T : UIElement => Find(name) as T;

    /// <summary>This element and every descendant, depth first.</summary>
    public IEnumerable<UIElement> Descendants()
    {
        yield return this;
        foreach (var child in _children)
        {
            foreach (var d in child.Descendants())
            {
                yield return d;
            }
        }
    }

    /// <summary>Gives this element keyboard focus (if it is focusable, visible and enabled).</summary>
    public void Focus() => Context?.SetFocus(this);

    /// <summary>The style for the current state, layered from the theme, classes and this element.</summary>
    public ResolvedStyle ResolveStyle()
    {
        var theme = Context?.Theme ?? FallbackTheme;
        var key = (UIStyle.Version, Style.Revision, theme, State, StyleClass, Context?.DefaultFont, StateStyles.Count);
        if (_resolvedKey != key)
        {
            (_resolved, _resolvedKey) = (theme.Resolve(this, StyleType, key.State, key.DefaultFont), key);
        }

        return _resolved;
    }

    public void InvalidateLayout() => Context?.MarkLayoutDirty();

    /// <summary>Whether its text is looked up in the game's translations (<see cref="Language"/>). Turn it off for what players write themselves: names, messages.</summary>
    public bool Translated { get; set => SetLayout(ref field, value); } = true;

    /// <summary>A text of this element as it is shown.</summary>
    protected string Shown(string text)
    {
        var shown = Translated ? Language.Text(text) : text;
        return Context?.TextPreview is { } preview ? preview(shown) : shown;
    }

    public void InvalidateVisual() => Context?.MarkVisualDirty();

    public override string ToString() => $"{GetType().Name} '{Name}' {Bounds}";

    internal bool IsHitTestVisible => HitTestVisible ?? DefaultHitTestVisible;

    /// <summary>The children back to front: the list itself unless a <see cref="ZIndex"/> reorders them (no copy, per frame).</summary>
    internal IReadOnlyList<UIElement> ChildrenInDrawOrder()
    {
        for (var i = 1; i < _children.Count; i++)
        {
            if (_children[i].ZIndex != _children[0].ZIndex)
            {
                return [.. _children.OrderBy(c => c.ZIndex)];
            }
        }

        return _children;
    }

    internal void Attach(UIContext? context)
    {
        if (Context == context)
        {
            return;
        }

        Context?.OnDetached(this);
        Context = context;
        foreach (var child in _children)
        {
            child.Attach(context);
        }

        OnAttached();
        if (context is not null && WhenAttached is { } pending)
        {
            WhenAttached = null;
            pending();
        }
    }

    /// <summary>Runs once when the element next joins a context (entrance animations).</summary>
    internal Action? WhenAttached { get; set; }

    /// <summary>Called when the element joins or leaves a context tree.</summary>
    protected virtual void OnAttached()
    {
    }

    protected void SetLayout<T>(ref T field, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            InvalidateLayout();
        }
    }

    protected void SetVisual<T>(ref T field, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            InvalidateVisual();
        }
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Reactivity;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.UI;

/// <summary>
/// One independent UI (a menu, a HUD, a loading screen): an element tree with a theme, focus, hover and pointer
/// capture. <see cref="Root"/> fills the viewport; <see cref="Overlay"/> is drawn above it (dropdown lists, tooltips).
/// Layout runs only when something changed, and geometry is rebuilt only when something visible changed.
/// <para>
/// Coordinates: logical pixels, origin at the top-left of the game viewport, y down. One logical pixel is
/// <see cref="Scale"/> window pixels (and <see cref="Scale"/> x <see cref="FramebufferScale"/> framebuffer pixels on
/// high-DPI displays), so the logical size is the window size divided by <see cref="Scale"/>.
/// </para>
/// </summary>
public sealed partial class UIContext : IDisposable
{
    private UISystem? _system;
    private readonly UIInputRouter _input;
    private UITheme _theme = UITheme.Dark;
    private float _scale = 1f;
    private readonly List<UIElement> _ticking = []; // every element, gathered again only after the tree changed
    private bool _treeChanged = true, _walking;
    private bool _layoutDirty = true;
    private int _language;
    private ReactiveScope? _mountScope;
    private UIElement? _mounted;

    /// <summary>A context outside any scene (tests, loading screens). Scenes create theirs with <see cref="UI.CreateContext"/>.</summary>
    public UIContext(Font defaultFont)
        : this(null, defaultFont)
    {
    }

    internal UIContext(UISystem? system, Font defaultFont)
    {
        ArgumentNullException.ThrowIfNull(defaultFont);
        _system = system;
        DefaultFont = defaultFont;
        _input = new UIInputRouter(this);
        Root = new UIElement { Name = "Root", Width = UIUnit.Percent(100), Height = UIUnit.Percent(100) };
        Overlay = new UIElement { Name = "Overlay", Width = UIUnit.Percent(100), Height = UIUnit.Percent(100) };
        Root.Attach(this);
        Overlay.Attach(this);
    }

    public UIElement Root { get; }

    /// <summary>
    /// Brings work from other threads onto the UI: posted actions run at the start of the next <see cref="Update"/>,
    /// in one reactive batch.
    /// </summary>
    public ReactiveDispatcher Dispatcher { get; } = new();

    /// <summary>Drawn above <see cref="Root"/>: popups and tooltips.</summary>
    public UIElement Overlay { get; }

    public UITheme Theme
    {
        get => _theme;
        set
        {
            _theme = value ?? throw new ArgumentNullException(nameof(value));
            MarkLayoutDirty();
        }
    }

    /// <summary>
    /// Window pixels per logical pixel: the zoom set here times the fit to the window (<see cref="ReferenceWidth"/>, <see cref="ReferenceHeight"/>).
    /// 2 makes everything twice as large. Reads give the effective scale.
    /// </summary>
    public float Scale
    {
        get => _scale * _fit;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _scale = value;
            MarkLayoutDirty();
        }
    }

    /// <summary>Framebuffer pixels per window pixel (above 1 on high-DPI displays); set by the host each frame.</summary>
    public float FramebufferScale { get; private set; } = 1f;

    /// <summary>Logical size of the viewport (window size / <see cref="Scale"/>).</summary>
    public Vector2 Size { get; private set; }

    /// <summary>Used by text without a font set (normally the engine's built-in font).</summary>
    public Font DefaultFont { get; }

    /// <summary>Drawing order among contexts of a scene; higher draws on top and gets input first.</summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// A modal layer is open in the overlay (<see cref="UIElement.ModalLayer"/>): a list or a dialog the player is
    /// answering. Such a context goes above every other, so a context drawn above it cannot take the clicks meant for it.
    /// </summary>
    public bool Modal
    {
        get
        {
            foreach (var layer in Overlay.ChildList) // asked for twice a frame
            {
                if (layer.ModalLayer && layer.Visible)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Hidden contexts are neither drawn nor given input, and nothing in them has the focus.</summary>
    public bool Visible
    {
        get;
        set
        {
            field = value;
            if (!value)
            {
                SetFocus(null);
                _input.StopNavigating();
            }
        }
    } = true;

    /// <summary>System clipboard for text fields; null disables copy and paste.</summary>
    public IClipboard? Clipboard { get; set; }

    /// <summary>Seconds the pointer rests on an element before its tooltip shows.</summary>
    public float TooltipDelay { get; set; } = 0.35f;

    /// <summary>
    /// The least size of whatever a finger presses here (every <see cref="UIElement.Focusable"/> element), in logical
    /// pixels; 0 (the default) leaves the sizes as they are. For a context on a touch screen, about 44.
    /// </summary>
    public float TouchTarget
    {
        get;
        set
        {
            field = value;
            MarkLayoutDirty();
        }
    }

    public UIElement? Focused { get; private set; }

    /// <summary>
    /// While set, Tab and Shift+Tab move focus only among its descendants (a modal dialog). Opening a dialog sets it;
    /// closing restores the previous scope.
    /// </summary>
    public UIElement? FocusScope { get; set; }

    /// <summary>
    /// Arrows, the D-pad and the left stick move the focus from element to element here, A presses the focused one and B goes back. The
    /// game does not get what is used so. Of several such contexts only the top one listens. Off by default: the game keeps its stick.
    /// </summary>
    public bool TakesGamepad { get; set; }

    /// <summary>The <see cref="UIElement.Name"/> of the element a gamepad starts at; empty or not there: the first one.</summary>
    public string FirstFocus { get; set; } = "";

    /// <summary>
    /// Escape (<c>false</c>) or a gamepad's B (<c>true</c>) that nothing here had a use for: true when it was used to leave the screen, and
    /// the game does not get it then.
    /// </summary>
    public Func<bool, bool>? Back { get; set; }

    public UIElement? Hovered { get; internal set; }

    /// <summary>The element pressed and holding the pointer capture until release.</summary>
    public UIElement? Pressed { get; internal set; }

    /// <summary>Raised when an element with an <see cref="UIElement.Action"/> is activated: the serializable way to bind UI to game code.</summary>
    public event Action<UIElement, string>? ActionInvoked;

    /// <summary>The key presses this context used in its last frame (<see cref="InputState.TakeForUI"/>).</summary>
    public IReadOnlyList<Key> TakenKeys => _input.Taken;

    /// <summary>The same for the buttons of a gamepad.</summary>
    public IReadOnlyList<GamepadButton> TakenButtons => _input.TakenButtons;

    /// <summary>The left stick moved the focus, or could have, in the last frame.</summary>
    public bool TakesStick => _input.TakesStick;

    /// <summary>True while a focused element takes the keyboard (text input).</summary>
    public bool WantsKeyboard => Focused is { WantsKeyboard: true };

    /// <summary>True while the pointer is over an element that takes it, or an element holds the pointer capture.</summary>
    public bool WantsMouse { get; internal set; }

    public UIStatistics Statistics { get; } = new();

    internal bool VisualDirty { get; set; } = true;

    /// <summary>It changed since it was last drawn, or was shown, hidden or put in another order.</summary>
    internal bool NeedsDraw => (Visible, SortOrder) != _drawn || (Visible && (VisualDirty || _layoutDirty || _language != Language.Version));

    private (bool Visible, int SortOrder) _drawn;

    internal void Drawn() => _drawn = (Visible, SortOrder);

    public bool IsDisposed { get; private set; }

    /// <summary>
    /// Runs one frame: layout when dirty, then input (hover, clicks, focus, keys, text), then element ticks. Called by
    /// <see cref="UISystem"/> (or directly for a standalone context).
    /// </summary>
    /// <param name="windowSize">Viewport size in window pixels.</param>
    /// <param name="framebufferScale">Framebuffer pixels per window pixel.</param>
    public void Update(InputView input, Vector2 windowSize, float framebufferScale, float deltaSeconds) =>
        Update(input, windowSize, framebufferScale, deltaSeconds, pointerBlocked: false);

    /// <summary>Seconds of UI time since the context was made: one clock for effects that must stay in step (skeleton shimmer).</summary>
    public double Time { get; private set; }

    /// <summary>Whether Tab moves the focus here this frame (<see cref="UISystem"/> picks one context).</summary>
    internal bool MovesFocusOnTab { get; set; } = true;

    /// <summary>Where an arrow key (<see cref="Key.Up"/>, <see cref="Key.Down"/>, <see cref="Key.Left"/> or <see cref="Key.Right"/>) or a gamepad goes from an element; null at the edge.</summary>
    public UIElement? NextFocus(UIElement from, Key direction)
    {
        ArgumentNullException.ThrowIfNull(from);
        return direction is Key.Up or Key.Down or Key.Left or Key.Right ? _input.Next(from, direction) : throw new ArgumentOutOfRangeException(nameof(direction), direction, "Not an arrow key.");
    }

    /// <summary>Whether it is the one a gamepad steers, of those that let it (<see cref="UISystem"/> picks one context).</summary>
    internal bool IsSteered { get; set; } = true;

    /// <summary>The screen before this one was walked by keys or a gamepad: this one shows its focus at once.</summary>
    internal bool FollowsWalking { get; set; }

    /// <summary>Escape was not used by a context above.</summary>
    internal bool MayGoBack { get; set; } = true;

    /// <summary>It is no longer the one that is steered.</summary>
    internal void StopNavigating() => _input.StopNavigating();

    internal bool HasFocusable => _input.HasFocusable;

    /// <param name="pointerBlocked">A context above already took the pointer: hover and clicks are off for this one.</param>
    internal void Update(InputView input, Vector2 windowSize, float framebufferScale, float deltaSeconds, bool pointerBlocked, ScreenInsets insets = default)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        Time += Math.Max(0f, deltaSeconds);
        Dispatcher.Drain();
        var before = Scale;
        _fit = FitTo(windowSize, framebufferScale > 0f ? framebufferScale : 1f);
        var size = windowSize / Scale;
        if (size != Size || framebufferScale != FramebufferScale || (FingerSize > 0f && Scale != before))
        {
            (Size, FramebufferScale) = (size, framebufferScale);
            MarkLayoutDirty();
        }

        SetSafeInsets(insets);
        LayoutIfDirty();
        if (Visible)
        {
            _input.Process(input, deltaSeconds, pointerBlocked);
            LayoutIfDirty(); // input may have changed the tree (opened a dropdown, typed text)
        }

        if (_treeChanged)
        {
            _treeChanged = false;
            _ticking.Clear();
            Collect(Root, _ticking);
            Collect(Overlay, _ticking);
        }

        _walking = true; // animations and ticks may change the tree: the walk goes on over what was there
        foreach (var element in _ticking)
        {
            if ((element.Tick(deltaSeconds) | element.StepAnimations(deltaSeconds)) && IsShown(element)) // a hidden spinner turns for nobody
            {
                MarkVisualDirty();
            }
        }

        _walking = false;
        if (_treeChanged)
        {
            _ticking.Clear(); // let removed elements go
        }
    }

    /// <summary>An element joined, left or moved: the list of them is stale, and must not keep the removed ones alive.</summary>
    internal void MarkTreeChanged()
    {
        _treeChanged = true;
        if (!_walking)
        {
            _ticking.Clear();
        }
    }

    /// <summary>The element and everything under it, like <see cref="UIElement.Descendants"/> without its iterators.</summary>
    private static void Collect(UIElement element, List<UIElement> into)
    {
        into.Add(element);
        foreach (var child in element.ChildList)
        {
            Collect(child, into);
        }
    }

    private static int CountTree(UIElement element)
    {
        var count = 1;
        foreach (var child in element.ChildList)
        {
            count += CountTree(child);
        }

        return count;
    }

    /// <summary>Recomputes layout now if anything changed (normally done by <see cref="Update"/>).</summary>
    public void LayoutIfDirty()
    {
        if (_language != Language.Version)
        {
            _language = Language.Version; // every text may be another one now
            MarkLayoutDirty();
        }

        if (!_layoutDirty)
        {
            return;
        }

        _layoutDirty = false;
        var viewport = new Rect(0, 0, Size.X, Size.Y);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        LayoutEngine.Layout(Root, viewport);
        LayoutEngine.Layout(Overlay, viewport);
        Statistics.LayoutPasses++;
        Statistics.LastLayoutMilliseconds = watch.Elapsed.TotalMilliseconds;
        Statistics.Elements = CountTree(Root) + CountTree(Overlay); // structure changes dirty layout
        VisualDirty = true;
    }

    /// <summary>
    /// Whether focus came from the keyboard (Tab) rather than a click: focus rings show only then, so clicking a switch
    /// does not leave it outlined.
    /// </summary>
    public bool FocusVisible { get; internal set; }

    /// <summary>Moves keyboard focus; null clears it.</summary>
    public void SetFocus(UIElement? element)
    {
        if (element is not null && !CanFocus(element))
        {
            return;
        }

        if (Focused == element)
        {
            return;
        }

        if (element is not null)
        {
            _system?.TakeFocusFromOthers(this);
        }

        var previous = Focused;
        Focused = element;
        previous?.OnBlur();
        element?.OnFocus();
        MarkVisualDirty();
    }

    internal bool CanFocus(UIElement element) => element.Context == this && element.Focusable && element.IsEnabledInHierarchy && element.IsInteractiveInHierarchy && IsShown(element);

    /// <summary>The topmost element under <paramref name="point"/> (logical coordinates) that takes the pointer, or null.</summary>
    public UIElement? HitTest(Vector2 point) => HitTest(Overlay, point) ?? HitTest(Root, point);

    /// <summary>Subscribes to one action name (see <see cref="UIElement.Action"/>).</summary>
    public void OnAction(string action, Action<UIElement> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ActionInvoked += (element, name) =>
        {
            if (name == action)
            {
                handler(element);
            }
        };
    }

    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        IsDisposed = true;
        SetFocus(null);
        _system?.Remove(this);
        Root.Attach(null);
        Overlay.Attach(null);
        MarkTreeChanged();
        Root.Dispose(); // stops every binding, effect and animation in the trees
        Overlay.Dispose();
    }

    /// <summary>
    /// Builds content into <see cref="Root"/> (replacing what <see cref="Mount"/> built before) inside a reactive scope
    /// owned by the root, so effects and computed values made while building stop with the context:
    /// <code>ui.Mount(() => V.Column(V.Title("Settings"), V.Switch(music, "Music")));</code>
    /// </summary>
    public UIElement Mount(Func<UIElement> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        _mounted?.Dispose();
        _mountScope?.Dispose();
        _mountScope = Reactive.CreateScope(detached: true);
        Root.OnCleanup(_mountScope.Dispose);
        _mounted = _mountScope.Run(build);
        return Root.AddChild(_mounted);
    }

    internal void MarkLayoutDirty()
    {
        _layoutDirty = true;
        VisualDirty = true;
    }

    internal void MarkVisualDirty() => VisualDirty = true;

    internal void RaiseAction(UIElement element, string action)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e.TakesAction is { } takes)
            {
                var taken = false;
                element.RaiseEvent($"action '{action}'", () => taken = takes(action));
                if (taken)
                {
                    return;
                }
            }
        }

        if (ActionInvoked is { } handler)
        {
            element.RaiseEvent($"action '{action}'", () => handler(element, action));
        }
    }

    /// <summary>The scene whose context game event handlers run in; null for standalone contexts.</summary>
    internal Scene? Scene => _system?.Scene;

    /// <summary>
    /// Takes this context, as it is (elements, animations, focus), into <paramref name="scene"/>'s UI with the fonts it
    /// may use: for UI that a DontDestroyOnLoad object keeps across scene loads, called from its <c>OnMovedToScene</c>.
    /// False when this context or that scene has no UI system; the caller then builds its UI again or drops it.
    /// </summary>
    public bool MoveToScene(Scene scene)
    {
        if (_system is not { } old || UISystem.For(scene) is not { } target)
        {
            return false;
        }

        if (old != target)
        {
            target.AdoptFonts(old);
            MoveTo(target);
        }

        return true;
    }

    /// <summary>Moves this context to another scene's UI system.</summary>
    internal void MoveTo(UISystem target)
    {
        _system?.Remove(this);
        _system = target;
        target.Add(this);
    }

    /// <summary>A texture asset through the scene's UI services (null without a UI system or when missing).</summary>
    internal Texture2D? LoadTexture(AssetRef asset) => asset.IsNone ? null : _system?.Services.LoadTexture?.Invoke(asset); // no image is not a missing one

    /// <summary>The same, or the picture cut out of a texture that the reference names.</summary>
    internal TexturePart? LoadSprite(AssetRef asset) => asset.IsNone ? null
        : _system?.Services.LoadSprite is { } load ? load(asset) : LoadTexture(asset) is { } texture ? TexturePart.Whole(texture) : null;

    /// <summary>A picture of the project by its name, for <c>[icon=coin]</c>.</summary>
    internal TexturePart? LoadIcon(string name) => _system?.Services.FindPicture?.Invoke(name) is { } asset ? LoadSprite(asset) : null;

    /// <summary>Texts pass through here before they are shown: the editor tries longer ones and other languages. Null: as they are.</summary>
    public Func<string, string>? TextPreview
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                MarkLayoutDirty();
            }
        }
    }

    internal void OnDetached(UIElement element)
    {
        if (Focused is { } focused && IsSelfOrAncestor(element, focused))
        {
            SetFocus(null);
        }

        if (Hovered is { } hovered && IsSelfOrAncestor(element, hovered))
        {
            Hovered = null;
        }

        if (Pressed is { } pressed && IsSelfOrAncestor(element, pressed))
        {
            Pressed = null;
        }
    }

    internal static bool IsShown(UIElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (!e.Visible)
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsSelfOrAncestor(UIElement ancestor, UIElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            if (e == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static UIElement? HitTest(UIElement element, Vector2 point)
    {
        if (!element.Visible || !element.Interactive)
        {
            return null;
        }

        point = element.UndoOwnTransform(point); // into the element's layout space (it may be moved or scaled)
        var children = element.ChildrenInDrawOrder();
        for (var i = children.Count - 1; i >= 0; i--)
        {
            if (HitTest(children[i], point) is { } hit)
            {
                return hit;
            }
        }

        return element.IsHitTestVisible && element.ClipBounds.Contains(point) && element.ClipBounds.Width > 0 ? element : null;
    }
}

/// <summary>Counters of one context, for diagnostics.</summary>
public sealed class UIStatistics
{
    public long LayoutPasses { get; internal set; }

    public double LastLayoutMilliseconds { get; internal set; }

    public long GeometryRebuilds { get; internal set; }

    public int Elements { get; internal set; }

    public int VisibleElements { get; internal set; }

    public int Quads { get; internal set; }

    public int DrawCalls { get; internal set; }

    public int TextureSwitches { get; internal set; }
}

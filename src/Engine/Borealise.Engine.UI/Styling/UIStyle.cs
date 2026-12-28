// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI;

/// <summary>Interaction state used to pick style variants.</summary>
[Flags]
public enum UIState
{
    Normal = 0,
    Hover = 1,
    Pressed = 2,
    Focused = 4,
    Disabled = 8,

    /// <summary>On, for checkboxes, toggles and radio buttons.</summary>
    Checked = 16,
}

/// <summary>
/// Visual properties; null means "not set here" so styles can be layered (theme, then class, then the element's own).
/// Independent of rendering: the UI renderer reads the resolved values.
/// </summary>
public sealed class UIStyle
{
    /// <summary>
    /// Bumped by every change to any style (and to a theme's selectors): elements keep their resolved style until it
    /// moves, so layout and painting do not layer styles again for every element on every pass. An element's own
    /// <see cref="UIElement.Style"/> is the exception: it concerns nobody else and moves only its <see cref="Revision"/>.
    /// </summary>
    public static long Version { get; internal set; }

    private bool _private;

    /// <summary>The own style of one element: the only one whose changes that element alone has to notice.</summary>
    internal static UIStyle OfElement() => new() { _private = true };

    /// <summary>Bumped by every change to this style.</summary>
    internal long Revision { get; private set; }

    /// <summary>Someone layers this style besides its element (put into a theme or a state): announce its changes to all again.</summary>
    internal UIStyle Shared()
    {
        _private = false;
        return this;
    }

    public Color? Background { get; set => Change(ref field, value); }

    /// <summary>A gradient painted instead of <see cref="Background"/>; null for the plain color.</summary>
    public Gradient? BackgroundGradient { get; set => Change(ref field, value); }

    /// <summary>Frosted glass: what is behind the box, blurred, under its background (which should be translucent).</summary>
    public bool? Backdrop { get; set => Change(ref field, value); }

    public Color? Foreground { get; set => Change(ref field, value); }

    public Color? BorderColor { get; set => Change(ref field, value); }

    public float? BorderWidth { get; set => Change(ref field, value); }

    public float? CornerRadius { get; set => Change(ref field, value); }

    /// <summary>Accent: slider fill, checkbox mark, caret, selection, focus ring.</summary>
    public Color? Accent { get; set => Change(ref field, value); }

    public Font? Font { get; set => Change(ref field, value); }

    public float? FontSize { get; set => Change(ref field, value); }

    public Thickness? Padding { get; set => Change(ref field, value); }

    /// <summary>Multiplies the element's (and its children's) alpha.</summary>
    public float? Opacity { get; set => Change(ref field, value); }

    /// <summary>Drop shadow color (offset below-right by <see cref="ShadowOffset"/>); null for none.</summary>
    public Color? Shadow { get; set => Change(ref field, value); }

    public Vector2? ShadowOffset { get; set => Change(ref field, value); }

    /// <summary>Setting what is already set is no change: bindings and transitions do it all the time.</summary>
    private void Change<T>(ref T field, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            Changed();
        }
    }

    private void Changed()
    {
        Revision++;
        if (!_private)
        {
            Version++;
        }
    }

    /// <summary>Copies every property set on <paramref name="other"/> over this style.</summary>
    public UIStyle Apply(UIStyle? other)
    {
        Layer(other);
        if (other is not null)
        {
            Changed();
        }

        return this;
    }

    /// <summary><see cref="Apply"/> onto a style nobody else holds: no change to announce (style resolution).</summary>
    internal void Layer(UIStyle? other)
    {
        if (other is null)
        {
            return;
        }

        var version = Version; // the setters below count changes; this style is private to its caller
        Background = other.Background ?? Background;
        BackgroundGradient = other.BackgroundGradient ?? BackgroundGradient;
        Backdrop = other.Backdrop ?? Backdrop;
        Foreground = other.Foreground ?? Foreground;
        BorderColor = other.BorderColor ?? BorderColor;
        BorderWidth = other.BorderWidth ?? BorderWidth;
        CornerRadius = other.CornerRadius ?? CornerRadius;
        Accent = other.Accent ?? Accent;
        Font = other.Font ?? Font;
        FontSize = other.FontSize ?? FontSize;
        Padding = other.Padding ?? Padding;
        Opacity = other.Opacity ?? Opacity;
        Shadow = other.Shadow ?? Shadow;
        ShadowOffset = other.ShadowOffset ?? ShadowOffset;
        Version = version;
    }

    public UIStyle Clone() => new UIStyle().Apply(this);
}

/// <summary>Style values after layering, with defaults filled in.</summary>
public readonly record struct ResolvedStyle(
    Color Background,
    Color Foreground,
    Color BorderColor,
    float BorderWidth,
    float CornerRadius,
    Color Accent,
    Font? Font,
    float FontSize,
    Thickness Padding,
    float Opacity,
    Color Shadow,
    Vector2 ShadowOffset,
    Gradient? BackgroundGradient = null,
    bool Backdrop = false);

/// <summary>
/// Named styles, the CSS idea in small: selectors are a widget type (<c>"Button"</c>), a style class (<c>".primary"</c>),
/// either with a state (<c>"Button:hover"</c>, <c>".primary:pressed"</c>; states: hover, pressed, focused, disabled,
/// checked). An element's style is: type, type:state..., class, class:state..., then the element's own
/// <see cref="UIElement.Style"/> and its <see cref="UIElement.StateStyles"/>. Later layers win.
/// </summary>
public sealed partial class UITheme
{
    private readonly Dictionary<string, UIStyle> _styles = new(StringComparer.OrdinalIgnoreCase);

    public UITheme(string name) => Name = name;

    public string Name { get; }

    /// <summary>Used when nothing sets a font (the context's default font, normally the built-in one).</summary>
    public float DefaultFontSize { get; set { field = value; UIStyle.Version++; } } = 18f;

    public IReadOnlyDictionary<string, UIStyle> Styles => _styles;

    /// <summary>The style for a selector, created empty on first use (so <c>theme["Button:hover"].Background = ...</c> works).</summary>
    public UIStyle this[string selector]
    {
        get
        {
            if (!_styles.TryGetValue(selector, out var style))
            {
                _styles[selector] = style = new UIStyle();
                UIStyle.Version++;
            }

            return style;
        }
        set
        {
            _styles[selector] = value ?? throw new ArgumentNullException(nameof(value));
            UIStyle.Version++;
        }
    }

    /// <summary>Dark theme: near-black panels, light text, blue accent.</summary>
    public static UITheme Dark => UIThemes.Dark();

    /// <summary>Light theme: white panels, dark text, blue accent.</summary>
    public static UITheme Light => UIThemes.Light();

    /// <summary>A look made of a game's own colors (<see cref="UIThemeSet"/>).</summary>
    public static UITheme Of(UIThemeColors colors, Font? font = null)
    {
        ArgumentNullException.ThrowIfNull(colors);
        return UIThemes.Of(colors, font);
    }

    internal UIStyle? Find(string selector) => _styles.GetValueOrDefault(selector)?.Shared();
}

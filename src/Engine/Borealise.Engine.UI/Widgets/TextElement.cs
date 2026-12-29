// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.UI.Widgets;

/// <summary>
/// Base of the widgets with a text of their own: what it does when there is more of it than room. By default it ends in an ellipsis. It may go on
/// in the next line (<see cref="Wrap"/>), up to <see cref="MaxLines"/>, get smaller (<see cref="ShrinkTo"/>) or slide by (<see cref="Slides"/>).
/// </summary>
public abstract class TextElement : UIElement
{
    private const float SlideSpeed = 32f; // logical pixels a second
    private readonly FittedText _fitted = new();
    private float _clock, _excess;

    /// <summary>Goes on in the next line at the width it gets (needs a width from the layout, e.g. stretch or a fixed width).</summary>
    public bool Wrap { get; set => SetLayout(ref field, value); }

    /// <summary>What does not fit ends in an ellipsis instead of being cut mid-letter (the default). Text that wraps needs one only after <see cref="MaxLines"/>.</summary>
    public bool Ellipsis { get; set => SetLayout(ref field, value); } = true;

    /// <summary>How many lines a text that wraps may have; 0: as many as it needs.</summary>
    public int MaxLines { get; set => SetLayout(ref field, Math.Max(0, value)); }

    /// <summary>A text that does not fit gets smaller, down to this font size; 0: never. Only as wide as the layout makes it: a text that may be as wide as it likes always fits.</summary>
    public float ShrinkTo { get; set => SetLayout(ref field, MathF.Max(0f, value)); }

    /// <summary>One line that does not fit slides to its end and back. With <see cref="Design.ReducedMotion"/> it ends in an ellipsis.</summary>
    public bool Slides { get; set => SetLayout(ref field, value); }

    /// <summary>Resting the pointer on a text that is cut shows all of it. A <see cref="UIElement.Tooltip"/> of its own comes first.</summary>
    public bool ShowsWhole { get; set; }

    /// <summary>No line ends in a word of one letter, as Polish is set: "w", "z", "i" go with the next word.</summary>
    public bool KeepsShortWords { get; set => SetLayout(ref field, value); }

    protected override bool DefaultHitTestVisible => ShowsWhole || base.DefaultHitTestVisible;

    /// <summary>Nothing but an ellipsis is asked for: the widgets' own short way.</summary>
    private protected bool IsPlain => MaxLines == 0 && ShrinkTo == 0f && !Slides && !KeepsShortWords && Parent is not { EvenText: true };

    /// <summary>The text as it is read now, translated.</summary>
    private protected abstract string Written { get; }

    private protected virtual RichText? Marks => null;

    /// <summary>The room for the text as it is laid out now.</summary>
    private protected abstract float TextWidth(in ResolvedStyle style);

    private protected virtual TextAlign SetAs => TextAlign.Left;

    private protected virtual bool FillsWidth => false;

    private protected virtual (float Line, float Letter) Spaces => (1f, 0f);

    internal override string? HoverText => Tooltip ?? (ShowsWhole && Context is not null && IsTextCut ? Marks?.Copied ?? Written : null);

    /// <summary>What is wanted of it: as wide as it is where nothing holds it back, and as high as it gets at that width.</summary>
    private protected Vector2 Wanted(in ResolvedStyle style, float width)
    {
        var natural = Fitted(style, float.PositiveInfinity).Size;
        return natural.X <= width && natural.X > 0f ? natural : Wrap ? Fitted(style, width).Size : new Vector2(natural.X, Fitted(style, width).Size.Y);
    }

    private protected FittedText.Result Fitted(in ResolvedStyle style, float width, float most = float.PositiveInfinity)
    {
        var (line, letter) = Spaces;
        var wishes = new TextWishes(Wrap && float.IsFinite(width), MaxLines, ShrinkTo, Ellipsis && !(Slides && !Wrap && !Design.ReducedMotion), KeepsShortWords, SetAs, FillsWidth, line, letter);
        return _fitted.Get(this, Written, Marks, style, width, wishes, most, IconAspect);
    }

    /// <summary>The text as it is drawn: with the size it shares with the others beside it.</summary>
    internal FittedText.Result Drawn(in ResolvedStyle style)
    {
        var most = float.PositiveInfinity;
        if (Parent is { EvenText: true } stack)
        {
            foreach (var other in stack.ChildList)
            {
                if (other is TextElement { Visible: true } text)
                {
                    var look = text.ResolveStyle();
                    most = MathF.Min(most, text.Fitted(look, text.TextWidth(look)).FontSize);
                }
            }
        }

        return Fitted(style, TextWidth(style), most);
    }

    public override bool IsTextCut
    {
        get
        {
            var style = ResolveStyle();
            return Written.Length > 0 && Fitted(style, TextWidth(style)).Cut;
        }
    }

    /// <summary>Draws it with its corner at a point, sliding inside <paramref name="room"/> when it is to.</summary>
    private protected void PaintText(UIPainter painter, in ResolvedStyle style, FittedText.Result text, Vector2 at, Rect room, int letters = int.MaxValue)
    {
        _excess = Slides && !Wrap ? MathF.Max(0f, text.Size.X - room.Width) : 0f;
        if (_excess > 0f && !Design.ReducedMotion)
        {
            painter.PushClip(room);
            Draw(new Vector2(room.X - Marquee.OffsetAt(_clock, _excess, SlideSpeed), at.Y), style);
            painter.PopClip();
            return;
        }

        Draw(at, style);

        void Draw(Vector2 corner, in ResolvedStyle look)
        {
            if (text.Rich is { } rich)
            {
                painter.DrawText(text.Layout, rich, corner, look.Foreground, look.Accent, Design.ReducedMotion ? 0d : Context?.Time ?? 0d, name => Context?.LoadIcon(name), letters);
            }
            else
            {
                painter.DrawText(text.Layout, corner, look.Foreground);
            }
        }
    }

    protected internal override bool Tick(float deltaSeconds)
    {
        if (_excess <= 0f || Design.ReducedMotion)
        {
            _clock = 0f;
            return false;
        }

        var before = Marquee.OffsetAt(_clock, _excess, SlideSpeed);
        _clock += deltaSeconds;
        return before != Marquee.OffsetAt(_clock, _excess, SlideSpeed);
    }

    private float? IconAspect(string name) => Context?.LoadIcon(name) is { Rect: { Height: > 0f } picture } ? picture.Width / picture.Height : null;
}

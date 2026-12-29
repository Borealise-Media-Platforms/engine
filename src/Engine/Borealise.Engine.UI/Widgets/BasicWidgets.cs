// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.UI.Widgets;

/// <summary>A container: background, border and children arranged by <see cref="UIElement.Layout"/>. Style class "panel" gives the themed card look.</summary>
public class Panel : UIElement
{
}

/// <summary>Text with font, size, color, alignment, wrapping, line and letter spacing (all through the style or properties).</summary>
public class Label : TextElement
{
    private string _text = "";
    private TextAlign _alignment;
    private Align _verticalAlignment = Align.Start;
    private float _lineSpacing = 1f, _letterSpacing;
    private TextBlock? _short;
    private (string Text, string Hints) _richKey = ("", "");
    private RichText? _rich;
    private float _sinceHints;

    public string Text { get => _text; set => SetLayout(ref _text, value ?? ""); }

    /// <summary>
    /// The text has marks in it: <c>[b]</c>, <c>[color=#ffcc00]</c>, <c>[icon=coin]</c>, <c>[action=Jump]</c> and the rest of <see cref="RichText"/>. Off by
    /// default: a text of the game's before this may have brackets of its own. What players write goes through <see cref="RichText.Escape"/>.
    /// </summary>
    public bool Markup { get; set => SetLayout(ref field, value); }

    /// <summary>How many letters of it are drawn so far, for a text that is being typed; it takes the room of all of it. Only with <see cref="Markup"/>.</summary>
    internal int Letters { get; set => SetVisual(ref field, value); } = int.MaxValue;

    public TextAlign Alignment { get => _alignment; set => SetLayout(ref _alignment, value); }

    /// <summary>Placement of the text inside a taller label.</summary>
    public Align VerticalAlignment { get => _verticalAlignment; set => SetVisual(ref _verticalAlignment, value); }

    /// <summary>Line height multiplier.</summary>
    public float LineSpacing { get => _lineSpacing; set => SetLayout(ref _lineSpacing, value); }

    public float LetterSpacing { get => _letterSpacing; set => SetLayout(ref _letterSpacing, value); }

    protected TextBlock Block { get; } = new();

    private protected override string Written => Shown(Text);

    private protected override float TextWidth(in ResolvedStyle style) => ContentBounds.Width;

    private protected override TextAlign SetAs => Alignment;

    private protected override bool FillsWidth => true;

    private protected override (float Line, float Letter) Spaces => (LineSpacing, LetterSpacing);

    private protected override RichText? Marks
    {
        get
        {
            if (!Markup)
            {
                return null;
            }

            var key = (Shown(Text), Hints(_rich));
            if (_rich is null || key != _richKey)
            {
                _rich = RichText.Parse(key.Item1, Hint);
                _richKey = (key.Item1, Hints(_rich));
            }

            return _rich;
        }
    }

    /// <summary>How many letters there are to draw.</summary>
    internal int LetterCount => (Marks?.Plain ?? Written).Length;

    private string Hints(RichText? text) => text is null || text.Actions.Count == 0 ? "" : string.Join('\n', text.Actions.Select(Hint));

    private string Hint(string action)
    {
        try
        {
            return Context?.Scene?.Actions?.Hint(action) is { Length: > 0 } keys ? keys : action;
        }
        catch (KeyNotFoundException)
        {
            return action; // no such action: its name says which
        }
    }

    protected internal override bool Tick(float deltaSeconds)
    {
        var moved = base.Tick(deltaSeconds);
        if (_rich is null || !Markup)
        {
            return moved;
        }

        // The player may have put down the keyboard and taken a gamepad.
        if (_rich.Actions.Count > 0 && (_sinceHints += deltaSeconds) > 0.25f)
        {
            _sinceHints = 0f;
            if (Hints(_rich) != _richKey.Hints)
            {
                InvalidateLayout();
            }
        }

        return moved | (_rich.Moves && !Design.ReducedMotion);
    }

    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight)
    {
        var style = ResolveStyle();
        if (Markup || !IsPlain)
        {
            var size = Wanted(style, availableWidth);
            return Wrap && float.IsFinite(availableWidth) ? new Vector2(availableWidth, size.Y) : size; // as a wrapped text always was
        }

        Block.Get(this, Shown(Text), style, Wrap ? availableWidth : float.PositiveInfinity, Alignment, Wrap, LineSpacing, LetterSpacing);
        return Block.Size;
    }

    public override bool IsTextCut
    {
        get
        {
            if (Markup || !IsPlain)
            {
                return base.IsTextCut;
            }

            var content = ContentBounds;
            Block.Get(this, Shown(Text), ResolveStyle(), Wrap ? content.Width : float.PositiveInfinity, Alignment, Wrap, LineSpacing, LetterSpacing);
            return Block.Size.X > content.Width + 0.5f || (Wrap && Block.Size.Y > content.Height + 0.5f);
        }
    }

    protected internal override void Paint(UIPainter painter, in ResolvedStyle style)
    {
        base.Paint(painter, style);
        var content = ContentBounds;
        if (Markup || !IsPlain)
        {
            var text = Drawn(style);
            painter.PushClip(Bounds);
            PaintText(painter, style, text, new Vector2(content.X, TopOf(content, text.Size.Y)), content, Letters);
            painter.PopClip();
            return;
        }

        if (Ellipsis && !Wrap && Block.Get(this, Shown(Text), style, float.PositiveInfinity, TextAlign.Left, false, LineSpacing, LetterSpacing) is { Lines.Count: 1 } whole
            && Block.Size.X > content.Width + 0.5f)
        {
            var text = TextBlock.Shorten(whole, content.Width * Block.PixelScale);
            var cut = Short.Get(this, text, style, float.PositiveInfinity, TextAlign.Left, false, LineSpacing, LetterSpacing);
            Draw(painter, cut, Short.Size.Y, style, content);
            return;
        }

        var layout = Block.Get(this, Shown(Text), style, Wrap || Alignment != TextAlign.Left ? content.Width : float.PositiveInfinity, Alignment, Wrap, LineSpacing, LetterSpacing);
        Draw(painter, layout, Block.Size.Y, style, content);
    }

    private TextBlock Short => _short ??= new();

    private float TopOf(Rect content, float height) => VerticalAlignment switch
    {
        Align.Center => content.Y + ((content.Height - height) / 2f),
        Align.End => content.Y + content.Height - height,
        _ => content.Y,
    };

    private void Draw(UIPainter painter, TextLayout layout, float height, in ResolvedStyle style, Rect content)
    {
        var y = TopOf(content, height);
        painter.PushClip(Bounds); // the parent's clip is already pushed (and stays put when this one moves)
        painter.DrawText(layout, new Vector2(content.X, y), style.Foreground);
        painter.PopClip();
    }
}

public enum ImageScaleMode
{
    /// <summary>Fills the content box, ignoring the aspect ratio.</summary>
    Stretch,

    /// <summary>Largest size that fits, aspect kept (letterboxed).</summary>
    Fit,

    /// <summary>Covers the content box, aspect kept (cropped).</summary>
    Fill,
}

/// <summary>Shows a texture: directly, or a texture asset resolved through the scene's UI services.</summary>
public class Image : UIElement
{
    private Texture2D? _texture;
    private AssetRef? _asset;
    private ImageScaleMode _scaleMode = ImageScaleMode.Fit;
    private Color _tint = Color.White;
    private Rect? _sourceRect;

    public Texture2D? Texture { get => _texture; set => SetLayout(ref _texture, value); }

    /// <summary>A texture asset, or a picture cut out of one, used when <see cref="Texture"/> is null.</summary>
    public AssetRef? Asset { get => _asset; set => SetLayout(ref _asset, value); }

    public ImageScaleMode ScaleMode { get => _scaleMode; set => SetVisual(ref _scaleMode, value); }

    public Color Tint { get => _tint; set => SetVisual(ref _tint, value); }

    /// <summary>Part of the picture to show, in texels from its top-left (one frame of a sprite sheet); null shows all of it.</summary>
    public Rect? SourceRect { get => _sourceRect; set => SetLayout(ref _sourceRect, value); }

    /// <summary>
    /// Has the shape of its picture: with a width, its height follows, and the other way round. <see cref="UIElement.Aspect"/> is the shape until the picture is
    /// loaded (the editor keeps the last one there), then the picture's own counts.
    /// </summary>
    public bool AspectOfPicture { get; set => SetLayout(ref field, value); }

    internal override float ShapeOf => !AspectOfPicture ? base.ShapeOf : PictureSize is { X: > 0f, Y: > 0f } size ? size.X / size.Y : base.ShapeOf > 0f ? base.ShapeOf : 1f;

    /// <summary>The texture that is drawn: <see cref="Texture"/>, else the loaded <see cref="Asset"/>.</summary>
    public Texture2D? Resolved => Drawn?.Texture;

    /// <summary>How large the picture is, in texels: of a cut only its part of the texture. Zero while there is none.</summary>
    public Vector2 PictureSize => Drawn is { } picture ? (_sourceRect ?? picture.Rect).Size : Vector2.Zero;

    private TexturePart? Drawn => _texture is { } texture ? TexturePart.Whole(texture) : _asset is { } asset ? Context?.LoadSprite(asset) : null;

    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight) => PictureSize;

    protected internal override void Paint(UIPainter painter, in ResolvedStyle style)
    {
        base.Paint(painter, style);
        if (Drawn is not { } picture)
        {
            return;
        }

        var box = ContentBounds;
        var source = _sourceRect is { } inside ? new Rect(picture.Rect.X + inside.X, picture.Rect.Y + inside.Y, inside.Width, inside.Height) : picture.Rect;
        var aspect = source.Height > 0 ? source.Width / source.Height : 1f;
        var rect = box;
        if (ScaleMode == ImageScaleMode.Fit && box.Height > 0)
        {
            var size = box.Width / box.Height > aspect ? new Vector2(box.Height * aspect, box.Height) : new Vector2(box.Width, box.Width / aspect);
            rect = new Rect(box.X + ((box.Width - size.X) / 2f), box.Y + ((box.Height - size.Y) / 2f), size.X, size.Y);
        }
        else if (ScaleMode == ImageScaleMode.Fill && box.Height > 0 && box.Width > 0)
        {
            // Crops the source to the box's shape (centred), so the drawn image is the box and its corners round with it.
            var shape = box.Width / box.Height;
            source = shape > aspect
                ? new Rect(source.X, source.Y + ((source.Height - (source.Width / shape)) / 2f), source.Width, source.Width / shape)
                : new Rect(source.X + ((source.Width - (source.Height * shape)) / 2f), source.Y, source.Height * shape, source.Height);
        }

        painter.PushClip(Bounds); // the parent's clip is already pushed (and stays put when this one moves)
        painter.DrawImage(picture.Texture, rect, Tint, source, style.CornerRadius);
        painter.PopClip();
    }
}

/// <summary>A thin line between groups (1 px high in columns, 1 px wide in rows).</summary>
public class Separator : UIElement
{
    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight) =>
        Parent?.Layout == LayoutMode.Row ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
}

/// <summary>A horizontal bar showing <see cref="Value"/> between <see cref="Minimum"/> and <see cref="Maximum"/>, or an animated indeterminate bar.</summary>
public class ProgressBar : UIElement
{
    private float _value, _minimum, _maximum = 1f;
    private bool _indeterminate, _showText;
    private float _phase;
    private readonly TextBlock _block = new();

    public float Value { get => _value; set => SetVisual(ref _value, value); }

    public float Minimum { get => _minimum; set => SetVisual(ref _minimum, value); }

    public float Maximum { get => _maximum; set => SetVisual(ref _maximum, value); }

    /// <summary>Progress unknown: a moving block instead of a fill (never a made-up percentage).</summary>
    public bool Indeterminate { get => _indeterminate; set => SetVisual(ref _indeterminate, value); }

    /// <summary>Shows the percentage on the bar (determinate only).</summary>
    public bool ShowText { get => _showText; set => SetVisual(ref _showText, value); }

    /// <summary>Fraction filled, 0..1.</summary>
    public float Fraction => Maximum > Minimum ? Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0f, 1f) : 0f;

    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight) => new(160f, 10f);

    protected internal override bool Tick(float deltaSeconds)
    {
        if (!Indeterminate)
        {
            return false;
        }

        _phase = (_phase + (deltaSeconds * 0.8f)) % 1.4f;
        return true;
    }

    protected internal override void Paint(UIPainter painter, in ResolvedStyle style)
    {
        base.Paint(painter, style);
        var box = Bounds;
        painter.PushClip(Bounds); // the parent's clip is already pushed (and stays put when this one moves)
        if (Indeterminate)
        {
            var width = box.Width * 0.3f;
            var x = box.X + ((_phase - 0.3f) * box.Width);
            painter.PushClip(box);
            painter.FillRect(new Rect(x, box.Y, width, box.Height), style.Accent, style.CornerRadius);
            painter.PopClip();
        }
        else if (Fraction > 0f)
        {
            painter.FillRect(new Rect(box.X, box.Y, Math.Max(box.Width * Fraction, style.CornerRadius * 2f), box.Height), style.Accent, style.CornerRadius);
        }

        if (ShowText && !Indeterminate)
        {
            var layout = _block.Get(this, $"{Fraction * 100f:0}%", style, box.Width, TextAlign.Center);
            painter.DrawText(layout, new Vector2(box.X, box.Y + ((box.Height - _block.Size.Y) / 2f)), style.Foreground);
        }

        painter.PopClip();
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Sheets;

/// <summary>The cuts of a picture under each other: each with its picture, name and size. Draws only the rows that show.</summary>
internal sealed class SpriteCutList : Control
{
    private const double High = 34;
    private readonly ScrollViewer _scroll;
    private int? _last;

    public SpriteCutList(SortedSet<int> chosen)
    {
        (Chosen, Focusable, FocusAdorner) = (chosen, true, null);
        _scroll = new ScrollViewer { Content = this, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        _scroll.ScrollChanged += (_, _) => InvalidateVisual();
    }

    public ScrollViewer View => _scroll;

    public SpriteCutDocument? Document { get; set; }

    public Bitmap? Picture { get; set; }

    public SortedSet<int> Chosen { get; }

    /// <summary>A row was clicked, or gone to with an arrow.</summary>
    public Action<int>? Picked { get; init; }

    public void Reveal(int cut) => this.BringIntoView(new Rect(0, cut * High, Bounds.Width, High));

    protected override Size MeasureOverride(Size availableSize) => new(0, (Document?.Cuts.Count ?? 0) * High);

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Document is not { } document)
        {
            return;
        }

        var last = Math.Min(document.Cuts.Count, (int)((_scroll.Offset.Y + _scroll.Viewport.Height) / High) + 1);
        for (var i = (int)(_scroll.Offset.Y / High); i < last; i++)
        {
            var (cut, row, outside) = (document.Cuts[i], new Rect(0, i * High, Bounds.Width, High), document.IsOutside(document.Cuts[i]));
            if (Chosen.Contains(i))
            {
                context.FillRectangle(ShellTheme.AccentSoft, row);
            }

            var place = new Rect(6, row.Y + 3, High - 6, High - 6);
            if (Picture is { } picture && !outside)
            {
                var scale = Math.Min(place.Width / cut.Rect.Width, place.Height / cut.Rect.Height);
                var size = new Size(cut.Rect.Width * scale, cut.Rect.Height * scale);
                using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = scale > 1 ? BitmapInterpolationMode.None : BitmapInterpolationMode.MediumQuality }))
                {
                    context.DrawImage(picture, new Rect(cut.Rect.X, cut.Rect.Y, cut.Rect.Width, cut.Rect.Height), new Rect(place.Center - new Point(size.Width / 2, size.Height / 2), size));
                }
            }

            var says = Text(outside ? "outside the picture" : $"{cut.Rect.Width:0.#} x {cut.Rect.Height:0.#}", 11, outside ? ShellTheme.Error : Chosen.Contains(i) ? ShellTheme.MutedOnChosen : ShellTheme.Muted);
            context.DrawText(says, new Point(row.Right - says.Width - 8, row.Center.Y - (says.Height / 2)));
            var name = Text(cut.Name, 12, ShellTheme.Text);
            (name.MaxTextWidth, name.MaxLineCount, name.Trimming) = (Math.Max(10, row.Width - says.Width - High - 22), 1, TextTrimming.CharacterEllipsis);
            context.DrawText(name, new Point(High + 6, row.Center.Y - (name.Height / 2)));
        }
    }

    private static FormattedText Text(string text, double size, IBrush brush) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPointerPressed(e);
        Focus();
        var at = (int)(e.GetPosition(this).Y / High);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && at < (Document?.Cuts.Count ?? 0))
        {
            Pick(at, e.KeyModifiers);
            e.Handled = true;
        }
    }

    private void Pick(int at, KeyModifiers keys)
    {
        if (keys.HasFlag(KeyModifiers.Shift) && _last is { } from)
        {
            Chosen.UnionWith(Enumerable.Range(Math.Min(from, at), Math.Abs(at - from) + 1));
        }
        else if (keys.HasFlag(KeyModifiers.Control))
        {
            if (!Chosen.Remove(at))
            {
                Chosen.Add(at);
            }
        }
        else
        {
            Chosen.Clear();
            Chosen.Add(at);
        }

        _last = at;
        Picked?.Invoke(at);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnKeyDown(e);
        var by = e.Key switch { Avalonia.Input.Key.Up => -1, Avalonia.Input.Key.Down => 1, _ => 0 };
        if (by != 0 && Document is { Cuts.Count: > 0 and var count })
        {
            var at = Math.Clamp((_last ?? -1) + by, 0, count - 1);
            Pick(at, e.KeyModifiers);
            Reveal(at);
            e.Handled = true;
        }
    }
}

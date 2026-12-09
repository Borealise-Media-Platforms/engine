// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Reactivity;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI;

public static partial class V
{
    /// <summary>A gap in <see cref="PageItems"/> before the current pages.</summary>
    public const int PagesGapBefore = -1;

    /// <summary>A gap in <see cref="PageItems"/> after the current pages.</summary>
    public const int PagesGapAfter = -2;

    /// <summary>
    /// Pages of a long list: previous, the page numbers (the first, the last and those around <paramref name="page"/>,
    /// gaps as "…"), next. <paramref name="page"/> counts from 0 and is set when one is picked; hidden while there is
    /// one page or none.
    /// </summary>
    public static UIElement Pagination(Signal<int> page, Func<int> pageCount)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(pageCount);
        void Go(int to) => page.Value = Math.Clamp(to, 0, Math.Max(0, pageCount() - 1));
        return Row(
                IconButton(Icons.ChevronLeft, "Previous page", () => Go(page.Value - 1)).Enabled(() => page.Value > 0),
                For(() => PageItems(page.Value, pageCount()), item => item, (item, _) => item.Value < 0
                    ? Caption("…").Width(24).Alignment(TextAlign.Center)
                    : Button("", ButtonVariant.Quiet, () => Go(item.Value)).MinWidth(32)
                        .Bind(() => (item.Value, page.Value), (button, state) =>
                        {
                            button.Text = (state.Item1 + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
                            button.StyleClass = (state.Item1 == state.Item2 ? ButtonVariant.Primary : ButtonVariant.Quiet).ToString().ToLowerInvariant();
                        })).Layout(LayoutMode.Row).Gap(4).AlignItems(Align.Center), // a For region stacks by default
                IconButton(Icons.ChevronRight, "Next page", () => Go(page.Value + 1)).Enabled(() => page.Value < pageCount() - 1))
            .Gap(4).AlignItems(Align.Center).Justify(Justify.Center)
            .Visible(() => pageCount() > 1);
    }

    /// <summary>
    /// The pages <see cref="Pagination"/> offers: the first, the last, and <paramref name="around"/> on either side of
    /// <paramref name="page"/>, with <see cref="PagesGapBefore"/> / <see cref="PagesGapAfter"/> where pages are left out
    /// (a gap of one page shows that page instead); all of them when there are few.
    /// </summary>
    public static IReadOnlyList<int> PageItems(int page, int pageCount, int around = 1)
    {
        var items = new List<int>();
        if (pageCount <= 0)
        {
            return items;
        }

        if (pageCount <= (2 * around) + 5)
        {
            items.AddRange(Enumerable.Range(0, pageCount)); // as many as the gaps would take: show them all
            return items;
        }

        page = Math.Clamp(page, 0, pageCount - 1);
        var (from, to) = (Math.Max(1, page - around), Math.Min(pageCount - 2, page + around));
        from = from == 2 ? 1 : from; // a gap of one page: show it
        to = to == pageCount - 3 ? pageCount - 2 : to;
        items.Add(0);
        if (from > 1)
        {
            items.Add(PagesGapBefore);
        }

        for (var p = from; p <= to; p++)
        {
            items.Add(p);
        }

        if (to < pageCount - 2)
        {
            items.Add(PagesGapAfter);
        }

        if (pageCount > 1)
        {
            items.Add(pageCount - 1);
        }

        return items;
    }
}

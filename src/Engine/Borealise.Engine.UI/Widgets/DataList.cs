// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.UI.Widgets;

/// <summary>
/// A list made from the game's data: an inventory, results, saves. Its first child is how a row looks, and there is one for each thing in the list
/// called <see cref="Items"/>, which code sets with <see cref="UIData.SetList{T}"/>. A second child, if there is one, is shown while the list is empty.
/// <para>
/// Rows of a known height (<see cref="RowHeight"/>, or the height of the first child in pixels) exist only where they are seen, so a list of thousands costs as much as a short
/// one; in a column, or in a grid (<see cref="ScrollView.Content"/>). Without one the first <see cref="MostWithoutHeight"/> are shown.
/// </para>
/// </summary>
public class DataList : ScrollView
{
    /// <summary>How many rows there are at most when nobody knows how high they are.</summary>
    public const int MostWithoutHeight = 200;

    private const int Beyond = 2; // lines past the edges, for a gamepad to go to
    private readonly Dictionary<object, UIRow> _rows = [];
    private readonly Dictionary<object, int> _places = [];
    private readonly List<UIRow> _order = [];
    private Func<UIElement>? _make;
    private UIElement? _empty;
    private UIData? _data;
    private UIListReader? _reader;
    private UIData.ListSource? _source;
    private float _height;
    private bool _told;

    /// <summary>The name of the list in the screen's data.</summary>
    public string Items { get; set => SetLayout(ref field, value ?? ""); } = "";

    /// <summary>How high every row is; 0: as its first child says, if that has a height in pixels.</summary>
    public float RowHeight { get; set => SetLayout(ref field, MathF.Max(0f, value)); }

    /// <summary>The rows there are now, in order: those that are seen and a few around them.</summary>
    public IReadOnlyList<UIRow> Rows => _order;

    /// <summary>How many things the list has.</summary>
    public int Count => _reader?.Count ?? 0;

    protected override string StyleType => nameof(ScrollView);

    /// <summary>The row the editor shows a few times more; null in the game.</summary>
    internal UIElement? Sample => _make is null && Items.Length > 0 && Content.ChildList is [{ Visible: true } first, ..] ? first : null;

    /// <summary>Whether it has only the rows that are seen.</summary>
    internal bool IsLong => _make is not null && _height > 0f && !Horizontal && !Still && Content is { Layout: LayoutMode.Column or LayoutMode.Grid, WrapsLines: false };

    private float Step => _height + (Content.Layout == LayoutMode.Grid ? Content.LineGap ?? Content.Gap : Content.Gap);

    /// <summary>Where two more rows would stand, from the first.</summary>
    internal IEnumerable<Vector2> SamplePlaces()
    {
        var (first, last, all) = (Content.ChildList[0], Content.ChildList[^1], Content.ChildList.Count);
        var grid = Content.Layout == LayoutMode.Grid;
        var columns = grid ? LayoutEngine.GridColumns(Content, Content.ContentBounds.Width, all) : 1;
        for (var i = 0; i < 2; i++)
        {
            yield return grid ? new Vector2((all + i) % columns * (((Content.ContentBounds.Width + Content.Gap) / columns)), (all + i) / columns * (first.Bounds.Height + (Content.LineGap ?? Content.Gap)))
                : Content.Layout == LayoutMode.Row ? new Vector2(last.Bounds.X + last.Bounds.Width + Content.Gap - first.Bounds.X + (i * (first.Bounds.Width + Content.Gap)), 0f)
                : new Vector2(0f, last.Bounds.Y + last.Bounds.Height + Content.Gap - first.Bounds.Y + (i * (first.Bounds.Height + Content.Gap)));
        }
    }

    /// <summary>Takes the rows' look out of the layout and follows the data from now on.</summary>
    internal void Take(UIData data)
    {
        if (_make is not null || Content.ChildList.Count == 0)
        {
            return;
        }

        _data = data;
        var row = Content.ChildList[0];
        _height = RowHeight > 0f ? RowHeight : row.Height is { Kind: UIUnitKind.Pixels, Value: var pixels } ? pixels + row.Margin.Vertical : 0f;
        _make = UILayoutSerializer.Copier(row);
        row.Dispose();
        _empty = Content.ChildList.Count > 0 ? Content.ChildList[0] : null;
        if (_empty is not null)
        {
            _empty.Visible = false;
            data.Apply(_empty);
        }

        if (IsLong)
        {
            Content.Arranger = ArrangeRows;
        }

        Update();
    }

    /// <summary>Reads the list and the values of the rows that are there.</summary>
    internal void Update()
    {
        if (_make is null || _data is null || IsDisposed)
        {
            return;
        }

        var source = _data.ListNamed(Items);
        if (source != _source)
        {
            (_source, _reader) = (source, source?.Open());
            Clear(); // other data may have the same keys
        }

        if (_reader is { } reader)
        {
            RaiseEvent($"list '{Items}'", () =>
            {
                if (reader.Read())
                {
                    Sort(reader);
                }

                Fill(reader);
                foreach (var row in _order)
                {
                    row.Poll();
                }
            });
        }

        _empty?.Visible = _reader is { Count: 0 };
    }

    protected internal override bool Tick(float deltaSeconds)
    {
        var moved = base.Tick(deltaSeconds);
        Update();
        return moved;
    }

    private protected override IEnumerable<float> Starts()
    {
        if (!IsLong)
        {
            return base.Starts();
        }

        var (from, to) = (MathF.Min(ScrollOffset, TargetOffset), MathF.Max(ScrollOffset, TargetOffset) + ContentBounds.Height);
        var first = Math.Max(0, (int)(from / Step) - 1);
        return Enumerable.Range(first, Math.Clamp((int)MathF.Ceiling(to / Step) + 2 - first, 0, 1000)).Select(line => line * Step);
    }

    protected internal override Vector2 MeasureContent(float availableWidth, float availableHeight)
    {
        if (!IsLong)
        {
            return base.MeasureContent(availableWidth, availableHeight);
        }

        var widest = 0f;
        foreach (var child in Content.ChildList)
        {
            widest = child.Visible ? MathF.Max(widest, LayoutEngine.MeasureOuter(child, availableWidth, float.PositiveInfinity).X) : widest;
        }

        return new Vector2(widest + Strip, MathF.Min(availableHeight, HugsContent ? Whole(availableWidth) : 200f));
    }

    protected internal override void ArrangeChildren()
    {
        if (!IsLong)
        {
            base.ArrangeChildren();
            return;
        }

        var view = ContentBounds;
        var width = view.Width - (HugsContent && Whole(view.Width) <= view.Height + 0.5f ? 0f : Strip);
        (ContentWidth, ContentHeight) = (width, Whole(width));
        KeepInside();
        LayoutEngine.Arrange(Content, new Rect(view.X, view.Y - ScrollOffset, width, ContentHeight), ChildClip);
    }

    /// <summary>How high all rows are together, or what is shown instead of them.</summary>
    private float Whole(float width)
    {
        var padding = Content.ResolveStyle().Padding.Vertical;
        if (Count == 0)
        {
            return padding + (_empty is { Visible: true } empty ? LayoutEngine.MeasureOuter(empty, width, float.PositiveInfinity).Y : 0f);
        }

        var columns = Columns(width);
        return padding + ((Count + columns - 1) / columns * Step) - (Step - _height);
    }

    private int Columns(float width) =>
        Content.Layout == LayoutMode.Grid ? LayoutEngine.GridColumns(Content, MathF.Max(0f, width - Content.ResolveStyle().Padding.Horizontal), Math.Max(1, Count)) : 1;

    private void ArrangeRows()
    {
        var area = Content.ContentBounds;
        if (_empty is { Visible: true } empty)
        {
            var size = LayoutEngine.Size(empty, area.Width, float.PositiveInfinity, empty.Width.IsAuto, false);
            LayoutEngine.Arrange(empty, new Rect(area.X + empty.Margin.Left, area.Y + empty.Margin.Top, size.X, size.Y), Content.ChildClip);
        }

        var columns = Columns(ContentWidth);
        var cell = (area.Width - (Content.Gap * (columns - 1))) / columns;
        foreach (var row in _order)
        {
            var element = row.Element;
            var align = element.AlignSelf ?? Content.AlignItems;
            var size = LayoutEngine.Size(element, cell, _height, element.Width.IsAuto && (columns > 1 || align == Align.Stretch), true);
            var room = cell - size.X - element.Margin.Horizontal;
            var aside = columns > 1 ? 0f : align == Align.Center ? room / 2f : align == Align.End ? room : 0f;
            LayoutEngine.Arrange(element, new Rect(area.X + (row.Index % columns * (cell + Content.Gap)) + element.Margin.Left + aside, area.Y + (row.Index / columns * Step) + element.Margin.Top, size.X, size.Y), Content.ChildClip);
        }
    }

    /// <summary>The list changed: finds where every row is now, and lets go of those whose thing is gone.</summary>
    private void Sort(UIListReader reader)
    {
        _places.Clear();
        for (var i = 0; i < reader.Count; i++)
        {
            _places[reader.KeyOf(i)] = i;
        }

        (int Index, string Name)? focus = null;
        foreach (var (key, row) in _rows.ToList())
        {
            if (_places.TryGetValue(key, out var place))
            {
                row.Index = place;
                if (reader.IsStale(row, place))
                {
                    row.Forget();
                    reader.Fill(row, place);
                }

                continue;
            }

            if (Context?.Focused is { } focused && UIContext.IsSelfOrAncestor(row.Element, focused))
            {
                focus = (row.Index, focused.Name);
            }

            Drop(key, row);
        }

        InvalidateLayout();
        if (focus is { } was && reader.Count > 0)
        {
            // The one that comes in its place has the focus, on the same button.
            var next = Need(reader, Math.Min(was.Index, reader.Count - 1));
            var element = next.Element.Descendants().FirstOrDefault(e => e.Focusable && e.Name == was.Name) ?? next.Element.Descendants().FirstOrDefault(e => e.Focusable);
            if (element is not null)
            {
                Context?.SetFocus(element);
            }
        }
    }

    /// <summary>Makes the rows that are seen and lets go of the others.</summary>
    private void Fill(UIListReader reader)
    {
        var (first, last) = (0, reader.Count);
        if (IsLong)
        {
            var columns = Columns(ContentWidth > 0f ? ContentWidth : Context?.Size.X ?? 0f);
            var view = ContentBounds.Height > 0f ? ContentBounds.Height : 0f;
            first = Math.Clamp(((int)MathF.Floor(ScrollOffset / Step) - Beyond) * columns, 0, reader.Count);
            last = Math.Clamp(((int)MathF.Ceiling((ScrollOffset + view) / Step) + Beyond) * columns, first, reader.Count);
        }
        else if (last > MostWithoutHeight)
        {
            last = MostWithoutHeight;
            if (!_told)
            {
                _told = true;
                GameLog.For<DataList>().Warn($"The list '{Items}' has {reader.Count} things and shows {MostWithoutHeight}: its rows have no height of their own. Give the list a Row Height.");
            }
        }

        var changed = false;
        foreach (var (key, row) in _rows.ToList())
        {
            if ((row.Index < first || row.Index >= last) && !IsUsed(row))
            {
                Drop(key, row);
                changed = true;
            }
        }

        for (var i = first; i < last; i++)
        {
            changed |= !_rows.ContainsKey(reader.KeyOf(i));
            Need(reader, i);
        }

        if (!changed && _order.Count == _rows.Count && InOrder())
        {
            return;
        }

        _order.Clear();
        _order.AddRange(_rows.Values.OrderBy(r => r.Index));
        var before = _empty is null ? 0 : 1;
        for (var i = 0; i < _order.Count; i++)
        {
            if (Content.ChildList[before + i] != _order[i].Element)
            {
                _order[i].Element.SetSiblingIndex(before + i);
            }
        }
    }

    private bool InOrder()
    {
        for (var i = 1; i < _order.Count; i++)
        {
            if (_order[i].Index < _order[i - 1].Index)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Under a finger, or where the keyboard is: it stays, wherever the list is scrolled.</summary>
    private bool IsUsed(UIRow row) => Context is { } context
        && ((context.Focused is { } focused && UIContext.IsSelfOrAncestor(row.Element, focused)) || (context.Pressed is { } pressed && UIContext.IsSelfOrAncestor(row.Element, pressed)));

    private UIRow Need(UIListReader reader, int index)
    {
        var key = reader.KeyOf(index);
        if (_rows.TryGetValue(key, out var there))
        {
            return there;
        }

        var row = new UIRow(_data!) { Index = index, Element = _make!() };
        row.Element.TakesAction = row.Do;
        _rows.Add(key, row);
        Content.AddChild(row.Element);
        reader.Fill(row, index);
        row.Data.Apply(row.Element);
        return row;
    }

    private void Drop(object key, UIRow row)
    {
        _rows.Remove(key);
        _order.Remove(row);
        row.Element.Dispose();
    }

    private void Clear()
    {
        foreach (var (key, row) in _rows.ToList())
        {
            Drop(key, row);
        }

        _places.Clear();
        InvalidateLayout();
    }
}

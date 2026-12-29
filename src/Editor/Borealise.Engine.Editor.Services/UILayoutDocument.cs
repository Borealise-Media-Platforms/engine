// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Reflection;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// A UI layout (<c>.brlsui</c>) open in the UI Editor: the element tree, selection, structural edits, property edits,
/// undo/redo by snapshots and saving. UI-free and testable; the editor panel draws it.
/// </summary>
public sealed partial class UILayoutDocument
{
    private readonly Func<AssetRef, Font?> _loadFont;
    private readonly Dictionary<Font, AssetRef> _fontRefs = new(ReferenceEqualityComparer.Instance);
    private readonly List<(string Json, object? Link)> _undo = [];
    private readonly List<(string Json, object? Link)> _redo = [];
    private string _committed;
    private string _saved;

    /// <param name="loadFont">Loads a font asset; null when it cannot be loaded.</param>
    /// <exception cref="Serialization.SerializationException">The file is not a valid layout.</exception>
    public UILayoutDocument(string fullPath, Func<AssetRef, Font?> loadFont)
    {
        ArgumentNullException.ThrowIfNull(loadFont);
        FullPath = fullPath;
        _loadFont = loadFont;
        var text = File.ReadAllText(fullPath);
        Root = Load(text);
        Disk.Took(fullPath, text);
        _committed = _saved = Serialize();
    }

    public string FullPath { get; private set; }

    /// <summary>The file was renamed or moved: it is saved there from now on.</summary>
    public void MovedTo(string fullPath) => FullPath = fullPath;

    public UIElement Root { get; private set; }

    /// <summary>The element the inspector shows. Setting it lets go of the others.</summary>
    public UIElement? Selected
    {
        get;
        set
        {
            field = value;
            _also.Clear();
        }
    }

    /// <summary>Everything selected, <see cref="Selected"/> first.</summary>
    public IReadOnlyList<UIElement> Selection => Selected is { } first ? [first, .. _also] : [];

    private readonly List<UIElement> _also = [];

    /// <summary>The selected elements that are not the root nor inside another selected one, from the first to the last in the layout.</summary>
    public IReadOnlyList<UIElement> SelectedParts
    {
        get
        {
            var all = Selection.ToHashSet();
            return [.. Root.Descendants().Where(e => e != Root && all.Contains(e) && !Above(e).Any(all.Contains))];
        }
    }

    private static IEnumerable<UIElement> Above(UIElement element)
    {
        for (var e = element.Parent; e is not null; e = e.Parent)
        {
            yield return e;
        }
    }

    /// <summary>Adds an element to the selection, or takes it out (Shift+click).</summary>
    public void Toggle(UIElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element == Root || Selected is null || Selected == Root)
        {
            Selected = element;
        }
        else if (element == Selected)
        {
            var rest = _also.ToList();
            if (rest.Count > 0)
            {
                Selected = rest[0];
                _also.AddRange(rest.Skip(1));
            }
        }
        else if (!_also.Remove(element))
        {
            _also.Add(element);
        }
    }

    /// <summary>Selects exactly these, the first one first. The root is only selected alone.</summary>
    public void Select(IReadOnlyList<UIElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var parts = elements.Where(e => e != Root).Distinct().ToList();
        Selected = parts.Count > 0 ? parts[0] : elements.Count > 0 ? Root : null;
        _also.AddRange(parts.Skip(1));
    }

    /// <summary>Gives up an edit in progress: the layout is again as at the last <see cref="Commit"/>.</summary>
    public void Revert()
    {
        if (Serialize() != _committed)
        {
            Restore(_committed);
        }
    }

    /// <summary>Changed since the last save (as of the last <see cref="Commit"/>).</summary>
    public bool IsDirty => _committed != _saved;

    /// <summary>What <see cref="Save"/> would write, as of the last <see cref="Commit"/>.</summary>
    public string Committed => _committed;

    public bool CanUndo => _undo.Count > 0 || Serialize() != _committed;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Writes a new layout: a full-screen panel.</summary>
    public static void CreateNew(string fullPath)
    {
        var root = new Panel { Name = "Root", Width = UIUnit.Percent(100), Height = UIUnit.Percent(100), Layout = LayoutMode.Absolute, Justify = Justify.Center, AlignItems = Align.Center, Gap = 8 };
        File.WriteAllText(fullPath, UILayoutSerializer.Save(root));
    }

    /// <summary>The children a layout stores: a scroll view's content, other elements' own children.</summary>
    public static IReadOnlyList<UIElement> EditableChildren(UIElement element) =>
        element is ScrollView scroll ? scroll.Content.Children : element.Children;

    public string Serialize() => UILayoutSerializer.Save(Root, font => _fontRefs.TryGetValue(font, out var asset) ? asset : null);

    /// <summary>Records one undo step if the layout changed since the last commit. Call when no edit is in progress.</summary>
    public void Commit()
    {
        var json = Serialize();
        if (json == _committed)
        {
            return;
        }

        _undo.Add((_committed, null));
        _redo.Clear();
        _committed = json;
    }

    /// <summary>How many steps <see cref="Undo"/> has: for <see cref="Join"/>.</summary>
    public int Steps => _undo.Count;

    /// <summary>
    /// Makes one step of everything since <paramref name="from"/> (<see cref="Steps"/> then) that belongs to a step of the scene, known by
    /// <paramref name="link"/>: what a button does is its action here and a link there. There is a step also when only the scene changed.
    /// </summary>
    public void Join(int from, object link)
    {
        Commit();
        var first = from < _undo.Count ? _undo[from].Json : _committed;
        _undo.RemoveRange(Math.Min(from, _undo.Count), Math.Max(0, _undo.Count - from));
        _undo.Add((first, link));
        _redo.Clear();
    }

    /// <summary>The scene's step the next <see cref="Undo"/> belongs with; null when it is only this layout's.</summary>
    public object? UndoLink => _undo.Count > 0 && Serialize() == _committed ? _undo[^1].Link : null;

    public object? RedoLink => _redo.Count > 0 ? _redo[^1].Link : null;

    /// <summary>The scene goes back over <paramref name="link"/>: so does this layout, unless it was edited since.</summary>
    public void UndoWith(object link)
    {
        if (UndoLink == link)
        {
            Undo();
        }
    }

    public void RedoWith(object link)
    {
        if (RedoLink == link)
        {
            Redo();
        }
    }

    public void Undo()
    {
        Commit();
        if (_undo.Count == 0)
        {
            return;
        }

        _redo.Add((_committed, _undo[^1].Link));
        _committed = _undo[^1].Json;
        _undo.RemoveAt(_undo.Count - 1);
        Restore(_committed);
    }

    public void Redo()
    {
        if (_redo.Count == 0)
        {
            return;
        }

        _undo.Add((_committed, _redo[^1].Link));
        _committed = _redo[^1].Json;
        _redo.RemoveAt(_redo.Count - 1);
        Restore(_committed);
    }

    /// <summary>The file as the editor last saw it.</summary>
    public DiskFile Disk { get; } = new();

    /// <summary>Looks whether something else changed the file, and takes that over when nothing is unsaved here.</summary>
    /// <exception cref="IOException">The file cannot be read now.</exception>
    public OutsideChange CheckDisk()
    {
        if (Disk.News(FullPath) is not { } text)
        {
            return OutsideChange.None;
        }

        if (IsDirty || Serialize() != _committed)
        {
            return OutsideChange.KeptMine;
        }

        var before = _committed;
        try
        {
            Restore(text);
        }
        catch (Serialization.SerializationException)
        {
            Restore(before);
            return OutsideChange.Broken;
        }

        _undo.Add((before, null));
        _redo.Clear();
        _committed = _saved = Serialize();
        Disk.Took(FullPath, text);
        return OutsideChange.Reloaded;
    }

    public void Save()
    {
        Commit();
        EditorFiles.WriteText(FullPath, _committed);
        Disk.Took(FullPath, _committed);
        _saved = _committed;
    }

    /// <summary>Adds a new widget into the selected element (or the root) and selects it.</summary>
    public UIElement Add(string typeName)
    {
        var element = UILayoutSerializer.Create(typeName);
        if (UILayoutSerializer.TextPropertyOf(element.GetType()) is { } text && string.IsNullOrEmpty(text.GetValue(element) as string))
        {
            text.SetValue(element, typeName); // visible at once
        }

        if (element is Button button)
        {
            button.Wrap = true; // a longer translation makes it higher
        }

        return Put(element);
    }

    /// <summary>Adds something ready into the selected element (or the root) and selects it. A screen fills the root.</summary>
    public UIElement Add(UIPiece piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        if (!piece.IsScreen)
        {
            return Put(piece.Make());
        }

        Selected = Root;
        var screen = Put(piece.Make());
        (screen.Anchor, screen.Pivot, screen.Width, screen.Height) = (Vector2.Zero, Vector2.Zero, UIUnit.Percent(100f), UIUnit.Percent(100f));
        return screen;
    }

    private UIElement Put(UIElement element)
    {
        var parent = HolderOf(Selected ?? Root);
        var into = parent is ScrollView scroll ? scroll.Content : parent;
        GiveNames(element);
        into.AddChild(element);
        if (into.Layout == LayoutMode.Absolute)
        {
            (element.Anchor, element.Pivot) = (new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)); // in the middle, where it is seen
        }

        if (into is { Layout: LayoutMode.Column, AlignItems: Align.Stretch } && element is not Image)
        {
            element.Width = UIUnit.Auto; // as wide as the others there
        }

        if (element is Panel { Children.Count: 0 } && element.Width.IsAuto && element.Height.IsAuto)
        {
            (element.Width, element.Height) = (UIUnit.Pixels(320f), UIUnit.Pixels(200f)); // an empty one that fits its content has no size
        }

        Selected = element;
        return element;
    }

    /// <summary>Adds a new widget with its middle at a point of the preview, into what is there to hold it.</summary>
    public UIElement AddAt(string typeName, Vector2 point)
    {
        Selected = ElementAt(point) ?? Root;
        return MiddleAt(Add(typeName), point);
    }

    /// <summary>The same for something ready; a screen goes over everything, wherever it is dropped.</summary>
    public UIElement AddAt(UIPiece piece, Vector2 point)
    {
        ArgumentNullException.ThrowIfNull(piece);
        Selected = ElementAt(point) ?? Root;
        return piece.IsScreen ? Add(piece) : MiddleAt(Add(piece), point);
    }

    /// <summary>
    /// Puts a picture where it is dropped: into the Image there, or behind the element there that has a picture already; else as a new
    /// Image, as large as the picture but not larger than what holds it.
    /// </summary>
    public UIElement AddPicture(AssetRef picture, string name, Vector2 point)
    {
        switch (ElementAt(point))
        {
            case Image there:
                there.Asset = picture;
                return Selected = there;
            case { BackgroundAsset: not null } framed:
                framed.BackgroundAsset = picture;
                return Selected = framed;
            default:
                break;
        }

        Selected = ElementAt(point) ?? Root;
        var image = new Image { Name = name, Asset = picture, AspectOfPicture = true };
        Put(image);
        MiddleAt(image, point);
        if (image.PictureSize is { X: > 0f, Y: > 0f } size && image.Parent is { } holder)
        {
            image.Aspect = MathF.Round(size.X / size.Y, 4); // until the picture is loaded
            var room = holder.ContentBounds;
            var scale = MathF.Min(1f, MathF.Min(room.Width / size.X, room.Height / size.Y));
            if (scale is > 0f and < 1f)
            {
                image.Width = UIUnit.Pixels(MathF.Round(size.X * scale)); // its height follows
            }
        }

        return image;
    }

    /// <summary>What would hold a thing dropped at a point.</summary>
    public UIElement HolderAt(Vector2 point) => HolderOf(ElementAt(point) ?? Root);

    private UIElement HolderOf(UIElement element)
    {
        while (!UIPlacement.IsContainer(element) && element != Root && element.Parent is { } above)
        {
            element = Owner(above); // next to a button, not inside it
        }

        return element;
    }

    /// <summary>Moves an element with its children into another, before the one at <paramref name="index"/>; false when that is not possible.</summary>
    /// <param name="index">Counted before the element is taken out of where it is.</param>
    public bool MoveInto(UIElement element, UIElement holder, int index)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(holder);
        if (element == Root || element.Parent is not { } from || !CanMoveInto(element, holder))
        {
            return false;
        }

        var into = holder is ScrollView scroll ? scroll.Content : holder;
        var was = IndexIn(from, element);
        if (into == from && (index == was || index == was + 1))
        {
            return false; // where it is
        }

        var bounds = element.Bounds;
        from.RemoveChild(element);
        into.InsertChild(Math.Clamp(into == from && index > was ? index - 1 : index, 0, into.Children.Count), element);
        if (into != from && UIPlacement.IsFree(element))
        {
            UIPlacement.SetRect(element, bounds); // it stays where it is seen
        }

        Selected = element;
        return true;
    }

    /// <summary>Whether an element can be put into another: not into itself, nor into one that does not hold others.</summary>
    public static bool CanMoveInto(UIElement element, UIElement holder)
    {
        for (var e = holder; e is not null; e = e.Parent)
        {
            if (e == element)
            {
                return false;
            }
        }

        return UIPlacement.IsContainer(holder);
    }

    /// <summary>The element a child belongs to in the layout: the scroll view, not the panel inside it.</summary>
    public static UIElement? HolderOfChild(UIElement child)
    {
        ArgumentNullException.ThrowIfNull(child);
        return child.Parent is { } parent ? Owner(parent) : null;
    }

    /// <summary>
    /// Puts the middle of a new element at a point, tied to the corner, side or middle it is close to, so it stays there on other screens; in
    /// a row or a column between the ones there.
    /// </summary>
    private static UIElement MiddleAt(UIElement element, Vector2 point)
    {
        if (UIPlacement.IsFree(element))
        {
            var area = element.Parent!.ContentBounds;
            static float Near(float at, float length) => at < length / 3f ? 0f : at > length * 2f / 3f ? 1f : 0.5f;
            element.Anchor = new Vector2(Near(point.X - area.X, area.Width), Near(point.Y - area.Y, area.Height));
            element.Left = UIUnit.Pixels(MathF.Round(point.X - area.X - (area.Width * element.Anchor.X)));
            element.Top = UIUnit.Pixels(MathF.Round(point.Y - area.Y - (area.Height * element.Anchor.Y)));
        }
        else if (element.Parent is { } line && UIPlacement.IndexAt(line, [element], point) is var index && index < line.Children.Count - 1)
        {
            line.RemoveChild(element); // among the others of a row or a column, where the line showed it
            line.InsertChild(index, element);
        }

        return element;
    }

    /// <summary>Puts the selected element at a place among its siblings; false when it is there.</summary>
    public bool MoveTo(int index)
    {
        if (Selected is not { Parent: { } parent } element || element == Root || IndexIn(parent, element) == index)
        {
            return false;
        }

        parent.RemoveChild(element);
        parent.InsertChild(Math.Clamp(index, 0, parent.Children.Count), element);
        return true;
    }

    /// <summary>Removes the selected elements (never the root) and selects the first one's parent.</summary>
    public bool Delete()
    {
        if (Selected is not { Parent: { } parent } element || element == Root)
        {
            return false;
        }

        foreach (var one in Selection)
        {
            one.RemoveFromParent();
        }

        Selected = Owner(parent);
        return true;
    }

    /// <summary>Moves the selected element among its siblings (-1 up, +1 down).</summary>
    public bool Move(int delta)
    {
        if (Selected is not { Parent: { } parent } element || element == Root)
        {
            return false;
        }

        var index = IndexIn(parent, element);
        var target = Math.Clamp(index + delta, 0, parent.Children.Count - 1);
        if (target == index)
        {
            return false;
        }

        parent.RemoveChild(element);
        parent.InsertChild(target, element);
        return true;
    }

    /// <summary>Sets a widget property and updates layout.</summary>
    public static void SetProperty(UIElement element, PropertyInfo property, object? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(property);
        UIChanges.Set([element], property, value);
        element.InvalidateLayout();
    }

    /// <summary>An element's data bindings as <c>property = name</c> lines (the layout's <c>bind</c> block).</summary>
    public static string BindingsText(UIElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return string.Join('\n', element.DataBindings.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{char.ToLowerInvariant(p.Key[0])}{p.Key[1..]} = {p.Value}"));
    }

    /// <summary>Replaces an element's data bindings from <c>property = name</c> lines; returns the problem (and changes nothing) when a line is wrong.</summary>
    public static string? SetBindings(UIElement element, string text)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(text);
        var parsed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[1].Length is 0 or > 128)
            {
                return $"'{line}': expected property = name.";
            }

            if (UILayoutSerializer.BindableProperty(element.GetType(), parts[0]) is not { } property)
            {
                return $"{element.GetType().Name} has no bindable property '{parts[0]}'.";
            }

            parsed[property.Name] = parts[1];
        }

        element.DataBindings.Clear();
        foreach (var (property, name) in parsed)
        {
            element.DataBindings[property] = name;
        }

        return null;
    }

    /// <summary>Sets a style property of <paramref name="style"/> (the element's own or a state style) and updates it.</summary>
    public static void SetStyle(UIElement element, UIStyle style, PropertyInfo property, object? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(property);
        property.SetValue(style, value);
        element.InvalidateLayout();
    }

    /// <summary>The font asset of an element (null when it uses the default font).</summary>
    public AssetRef? FontOf(UIElement element) =>
        element?.Style.Font is { } font && _fontRefs.TryGetValue(font, out var asset) ? asset : null;

    /// <summary>Sets an element's font from an asset (or the default font with null); false when it cannot be loaded.</summary>
    public bool SetFont(UIElement element, AssetRef? asset)
    {
        ArgumentNullException.ThrowIfNull(element);
        Font? font = null;
        if (asset is { } value && (font = LoadFont(value)) is null)
        {
            return false;
        }

        element.Style.Font = font;
        element.MissingFont = null;
        element.InvalidateLayout();
        return true;
    }

    /// <summary>The stored element seen at a point (layout pixels), for picking in the preview: the one drawn on top, also where it reaches out of its parent.</summary>
    public UIElement? ElementAt(Vector2 point) => ElementAt(Root, point);

    private static UIElement? ElementAt(UIElement element, Vector2 point)
    {
        if (!element.Visible)
        {
            return null;
        }

        foreach (var child in EditableChildren(element).OrderBy(c => c.ZIndex).Reverse())
        {
            if (ElementAt(child, point) is { } hit)
            {
                return hit;
            }
        }

        return element.ClipBounds is { Width: > 0f, Height: > 0f } seen && seen.Contains(point) ? element : null;
    }

    private UIElement Load(string json) => UILayoutSerializer.Load(json, FullPath, LoadFont);

    private Font? LoadFont(AssetRef asset)
    {
        var font = _loadFont(asset);
        if (font is not null)
        {
            _fontRefs[font] = asset;
        }

        return font;
    }

    private void Restore(string json)
    {
        var paths = Selection.Select(PathOf).ToList();
        Root = Load(json);
        Select([.. paths.Select(Find).OfType<UIElement>()]);
    }

    /// <summary>The stored element that owns <paramref name="element"/> (a scroll view instead of its content).</summary>
    private static UIElement Owner(UIElement element) => element.Parent is ScrollView scroll && scroll.Content == element ? scroll : element;

    private static int IndexIn(UIElement parent, UIElement child)
    {
        for (var i = 0; i < parent.Children.Count; i++)
        {
            if (parent.Children[i] == child)
            {
                return i;
            }
        }

        return -1;
    }

    private List<int>? PathOf(UIElement? element)
    {
        var path = new List<int>();
        for (var e = element; e is not null && e != Root; e = e.Parent is { } p ? Owner(p) : null)
        {
            var index = e.Parent is null ? -1 : IndexIn(e.Parent, e);
            if (index < 0)
            {
                return null;
            }

            path.Insert(0, index);
        }

        return element is null ? null : path;
    }

    private UIElement? Find(List<int>? path)
    {
        if (path is null)
        {
            return null;
        }

        var element = Root;
        foreach (var index in path)
        {
            var children = EditableChildren(element);
            if (index >= children.Count)
            {
                return null;
            }

            element = children[index];
        }

        return element;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// A tile set (<c>.brlstiles</c>) open in the Tile Set editor: the set, what is changed of many tiles at once, undo and redo by
/// snapshots, and saving (UI-free).
/// </summary>
public sealed class TileSetDocument
{
    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private string _committed;
    private string _saved;

    /// <exception cref="SerializationException">The file is no tile set that works.</exception>
    public TileSetDocument(string fullPath)
    {
        FullPath = fullPath;
        var text = File.ReadAllText(fullPath);
        Set = TileSet.Parse(text, Path.GetFileName(fullPath));
        Disk.Took(fullPath, text);
        _committed = _saved = Set.Serialize();
    }

    public string FullPath { get; private set; }

    /// <summary>The file was renamed or moved: it is saved there from now on.</summary>
    public void MovedTo(string fullPath) => FullPath = fullPath;

    /// <summary>What is edited; another object after an undo.</summary>
    public TileSet Set { get; private set; }

    public bool IsDirty => _committed != _saved;

    /// <summary>What <see cref="Save"/> would write, as of the last <see cref="Commit"/>.</summary>
    public string Committed => _committed;

    /// <summary>The file as the editor last saw it.</summary>
    public DiskFile Disk { get; } = new();

    public static void CreateNew(string fullPath) => File.WriteAllText(fullPath, new TileSet().Serialize());

    /// <summary>
    /// A tile set of what a tilemap has in its own settings. Tiles its collider leaves out get no shape: that is said in the set from then on.
    /// </summary>
    public static TileSet From(Tilemap tilemap, IEnumerable<int> ignored)
    {
        ArgumentNullException.ThrowIfNull(tilemap);
        ArgumentNullException.ThrowIfNull(ignored);
        var set = TileSet.Parse(tilemap.Tiles.Serialize(), "tilemap"); // a copy, not the map's own lists
        foreach (var tile in ignored.Where(t => t >= 0))
        {
            set.Set(new TileInfo { Tile = tile, Shape = TileShape.None, Tags = set.Info(tile).Tags });
        }

        return set;
    }

    /// <summary>Gives tiles a shape; <paramref name="points"/> are for <see cref="TileShape.Polygon"/>.</summary>
    public void SetShape(IEnumerable<int> tiles, TileShape shape, IReadOnlyList<Vector2>? points = null)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        foreach (var tile in tiles)
        {
            Set.Set(new TileInfo { Tile = tile, Shape = shape, Points = shape == TileShape.Polygon ? [.. points ?? Set.Info(tile).Outline()] : [], Tags = Set.Info(tile).Tags });
        }
    }

    /// <summary>Puts a tag on tiles, or takes it off.</summary>
    public void SetTag(IEnumerable<int> tiles, string tag, bool on)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        foreach (var old in tiles.Select(Set.Info).Where(t => t.HasTag(tag) != on).ToList())
        {
            Set.Set(new TileInfo
            {
                Tile = old.Tile, Shape = old.Shape, Points = old.Points, More = old.More,
                Tags = on ? [.. old.Tags, tag.Trim()] : [.. old.Tags.Where(t => !t.Equals(tag, StringComparison.OrdinalIgnoreCase))],
            });
        }
    }

    /// <summary>All tags in the set, by name.</summary>
    public IReadOnlyList<string> Tags => [.. Set.Tiles.SelectMany(t => t.Tags).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Moves a corner of a shape, or puts a new one in or takes one out, when the shape still works after it. The points snap to
    /// sixteenths of the tile.
    /// </summary>
    /// <param name="corner">Which one; its count to add one at the end of the list.</param>
    /// <param name="to">Null takes it out.</param>
    public bool SetCorner(int tile, int corner, Vector2? to, bool insert = false)
    {
        static float Snap(float at) => Math.Clamp(MathF.Round(at * 16f) / 16f, 0f, 1f);
        var points = Set.Info(tile).Outline().ToList();
        if (corner < 0 || corner > points.Count || (!insert && corner == points.Count))
        {
            return false;
        }

        if (to is not { } place)
        {
            points.RemoveAt(corner);
        }
        else if (insert)
        {
            points.Insert(corner, new Vector2(Snap(place.X), Snap(place.Y)));
        }
        else
        {
            points[corner] = new Vector2(Snap(place.X), Snap(place.Y));
        }

        var info = new TileInfo { Tile = tile, Shape = TileShape.Polygon, Points = [.. points], More = Set.Info(tile).More, Tags = Set.Info(tile).Tags };
        if (info.Problem is not null || points.Distinct().Count() < points.Count)
        {
            return false;
        }

        Set.Set(info);
        return true;
    }

    /// <summary>Records one undo step if the set changed since the last commit. Call when no edit is in progress.</summary>
    public void Commit()
    {
        var json = Set.Serialize();
        if (json == _committed)
        {
            return;
        }

        _undo.Add(_committed);
        _redo.Clear();
        _committed = json;
    }

    public void Undo()
    {
        Commit();
        Step(_undo, _redo);
    }

    public void Redo() => Step(_redo, _undo);

    private void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0)
        {
            return;
        }

        to.Add(_committed);
        _committed = from[^1];
        from.RemoveAt(from.Count - 1);
        Set = TileSet.Parse(_committed, Path.GetFileName(FullPath));
    }

    /// <summary>Looks whether something else changed the file, and takes that over when nothing is unsaved here.</summary>
    /// <exception cref="IOException">The file cannot be read now.</exception>
    public OutsideChange CheckDisk()
    {
        if (Disk.News(FullPath) is not { } text)
        {
            return OutsideChange.None;
        }

        if (IsDirty || Set.Serialize() != _committed)
        {
            return OutsideChange.KeptMine;
        }

        try
        {
            Set = TileSet.Parse(text, Path.GetFileName(FullPath));
        }
        catch (SerializationException)
        {
            return OutsideChange.Broken;
        }

        _undo.Add(_committed);
        _redo.Clear();
        _committed = _saved = Set.Serialize();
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
}

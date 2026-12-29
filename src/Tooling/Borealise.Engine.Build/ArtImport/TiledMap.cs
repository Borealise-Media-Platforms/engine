// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Build.ArtImport;

/// <summary>A map of Tiled (<c>.tmx</c>, with its <c>.tsx</c> tilesets): tile, object, image and group layers.</summary>
internal sealed class TiledMap
{
    private const uint FlipX = 0x80000000, FlipY = 0x40000000, Diagonal = 0x20000000, Id = 0x0FFFFFFF;
    private const int MaxCells = 4_000_000;

    private readonly string _folder;
    private readonly Func<string, Image> _images;
    private readonly List<(uint First, ArtSet Set, Dictionary<uint, ArtTile> Tiles, Dictionary<uint, string> Types, int MoveX, int MoveY)> _sets = [];
    private readonly ArtMap _map;

    private TiledMap(string file, XElement map, Func<string, Image> images)
    {
        _images = images;
        _folder = Path.GetDirectoryName(file)!;
        _map = new ArtMap(Path.GetFileNameWithoutExtension(file), Int(map, "width"), Int(map, "height"), Math.Max(1, Int(map, "tilewidth")), Math.Max(1, Int(map, "tileheight")), [], Properties(map));
    }

    public static ArtMap Read(string file, Func<string, Image> images)
    {
        var root = Load(file);
        if (root.Name != "map")
        {
            throw new ArtImportException("This is not a Tiled map (.tmx).");
        }

        if (Text(root, "orientation", "orthogonal") != "orthogonal")
        {
            throw new ArtImportException($"Only maps with square cells can be imported; this one is {Text(root, "orientation")}.");
        }

        var tiled = new TiledMap(file, root, images);
        foreach (var set in root.Elements("tileset"))
        {
            tiled.AddSet(set);
        }

        tiled._map.Layers.AddRange(tiled.Layers(root));
        return tiled._map;
    }

    private static XElement Load(string file)
    {
        try
        {
            using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XDocument.Load(reader).Root!;
        }
        catch (XmlException ex)
        {
            throw new ArtImportException($"{Path.GetFileName(file)} cannot be read: {ex.Message}", ex);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new ArtImportException($"{file} is not there. Keep the tilesets where the map looks for them.", ex);
        }
    }

    private void AddSet(XElement set)
    {
        var (first, folder) = ((uint)Int(set, "firstgid"), _folder);
        if (Text(set, "source") is { Length: > 0 } source)
        {
            var file = Path.GetFullPath(Path.Combine(_folder, source));
            (set, folder) = (Load(file), Path.GetDirectoryName(file)!);
        }

        var (width, height, spacing, margin) = (Int(set, "tilewidth"), Int(set, "tileheight"), Int(set, "spacing"), Int(set, "margin"));
        var (tiles, ordered) = (new Dictionary<uint, ArtTile>(), new List<ArtTile>());
        var columns = Int(set, "columns");
        if (set.Element("image") is { } image)
        {
            var path = Path.GetFullPath(Path.Combine(folder, Text(image, "source")));
            Clear(path, image);
            if (width < 1 || height < 1)
            {
                throw new ArtImportException($"The tileset {Text(set, "name")} does not say how big its tiles are.");
            }

            var picture = Int(set, "tilecount") > 0 && columns > 0 ? null : _images(path); // old maps leave the counting to the program
            columns = columns > 0 ? columns : Math.Max(1, (picture!.Width - margin + spacing) / (width + spacing));
            var count = picture is null ? Int(set, "tilecount") : columns * ((picture.Height - margin + spacing) / (height + spacing));
            for (var i = 0; i < count; i++)
            {
                tiles[(uint)i] = new ArtTile(path, margin + (i % columns * (width + spacing)), margin + (i / columns * (height + spacing)), width, height);
            }
        }

        foreach (var tile in set.Elements("tile"))
        {
            if (tile.Element("image") is { } own)
            {
                var path = Path.GetFullPath(Path.Combine(folder, Text(own, "source")));
                Clear(path, own);
                tiles[(uint)Int(tile, "id")] = Whole(path, own) with { X = Int(tile, "x"), Y = Int(tile, "y"), Width = Int(tile, "width", Whole(path, own).Width), Height = Int(tile, "height", Whole(path, own).Height) };
            }
        }

        ordered.AddRange(tiles.OrderBy(t => t.Key).Select(t => t.Value));
        var art = new ArtSet(Text(set, "name"), Math.Max(1, columns), ordered);
        var types = new Dictionary<uint, string>();
        foreach (var tile in set.Elements("tile"))
        {
            var id = (uint)Int(tile, "id");
            if (!tiles.TryGetValue(id, out var look))
            {
                continue;
            }

            types[id] = Text(tile, "class", Text(tile, "type"));
            if (tile.Element("objectgroup")?.Elements("object").Any() == true || Properties(tile).Any(p => p.Name.Equals("solid", StringComparison.OrdinalIgnoreCase) && p.Value == "true") || ArtMap.IsWall(types[id]))
            {
                art.Walls.Add(look);
            }

            if (tile.Element("objectgroup") is { } drawn && Shape(drawn, look) is { } solid)
            {
                art.Shapes[look] = solid;
            }

            if (tile.Element("animation")?.Elements("frame").ToList() is { Count: > 0 } frames)
            {
                var shown = frames.Where(f => tiles.ContainsKey((uint)Int(f, "tileid"))).Select(f => tiles[(uint)Int(f, "tileid")]).ToList();
                art.Animations[look] = (shown, 1000f / Math.Max(1, frames.Average(f => (float)Int(f, "duration", 100))));
            }
        }

        var move = set.Element("tileoffset");
        _sets.Add((first, art, tiles, types, move is null ? 0 : Int(move, "x"), move is null ? 0 : Int(move, "y")));
        _map.Sets.Add(art);
    }

    /// <summary>What Tiled's collision editor says of a tile; null when all of it is solid, or nothing usable was drawn.</summary>
    private TileInfo? Shape(XElement drawn, ArtTile look)
    {
        if (look.Width < 1 || look.Height < 1)
        {
            return null;
        }

        var shapes = new List<TileInfo>();
        foreach (var node in drawn.Elements("object").Where(o => o.Element("point") is null && o.Element("polyline") is null && o.Element("text") is null))
        {
            var (at, size, turn) = (new Vector2(Number(node, "x"), Number(node, "y")), new Vector2(Number(node, "width"), Number(node, "height")), Number(node, "rotation"));
            List<Vector2> corners = node.Element("polygon") is { } polygon ? Points(polygon)
                : node.Element("ellipse") is not null ? [.. Enumerable.Range(0, 8).Select(i => MathF.SinCos((i + 0.5f) * MathF.PI / 4f)).Select(a => new Vector2(size.X * (0.5f + (a.Cos * 0.5f)), size.Y * (0.5f + (a.Sin * 0.5f))))]
                : [Vector2.Zero, new(size.X, 0f), size, new(0f, size.Y)];
            var (sin, cos) = MathF.SinCos(turn * MathF.PI / 180f);
            Vector2 Cell(Vector2 p)
            {
                // Down in Tiled, up here; a corner a hair off its place is meant to be there.
                var pixel = at + new Vector2((p.X * cos) - (p.Y * sin), (p.X * sin) + (p.Y * cos));
                static float Tidy(float v) => Math.Clamp(MathF.Round(v * 256f) / 256f, 0f, 1f);
                return new Vector2(Tidy(pixel.X / look.Width), Tidy(1f - (pixel.Y / look.Height)));
            }

            var points = new List<Vector2>();
            foreach (var point in corners.Select(Cell))
            {
                if (points.Count == 0 || (points[^1] != point && points[0] != point))
                {
                    points.Add(point);
                }
            }

            var info = new TileInfo { Shape = TileShape.Polygon, Points = [.. points] };
            if (info.Problem is null)
            {
                shapes.Add(Named(info));
            }
        }

        // The largest first: it is the one the Tile Set editor changes.
        var parts = shapes.OrderByDescending(s => Area(s.Outline())).ToList();
        return parts.Count == 0 || parts[0].Shape == TileShape.Full ? null
            : parts.Count == 1 ? parts[0]
            : new TileInfo { Shape = TileShape.Polygon, Points = [.. parts[0].Outline()], More = [.. parts.Skip(1).Select(p => p.Outline().ToArray())] };
    }

    /// <summary>The ready shape with the same corners, or the polygon as it is.</summary>
    private static TileInfo Named(TileInfo polygon)
    {
        var corners = polygon.Outline().ToHashSet();
        foreach (var shape in Enum.GetValues<TileShape>().Where(s => s is not (TileShape.None or TileShape.Polygon)))
        {
            if (corners.SetEquals(new TileInfo { Shape = shape }.Outline()))
            {
                return new TileInfo { Shape = shape };
            }
        }

        return polygon;
    }

    private static float Area(IReadOnlyList<Vector2> points) => points.Select((p, i) => (p.X * points[(i + 1) % points.Count].Y) - (points[(i + 1) % points.Count].X * p.Y)).Sum() / 2f;

    private static List<Vector2> Points(XElement shape) => [.. Text(shape, "points").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(',')).Where(p => p.Length == 2)
        .Select(p => new Vector2(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture)))];

    private ArtTile Whole(string path, XElement image) => Int(image, "width") > 0 && Int(image, "height") > 0
        ? new ArtTile(path, 0, 0, Int(image, "width"), Int(image, "height")) : new ArtTile(path, 0, 0, _images(path).Width, _images(path).Height);

    private void Clear(string path, XElement image)
    {
        if (Text(image, "trans") is { Length: > 0 } color && uint.TryParse(color.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            _map.Clear[path] = ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }
    }

    private IEnumerable<ArtLayer> Layers(XElement parent)
    {
        foreach (var node in parent.Elements())
        {
            var tint = Text(node, "tintcolor");
            var layer = new ArtLayer(Text(node, "name", node.Name.LocalName))
            {
                Visible = Int(node, "visible", 1) != 0,
                Offset = new Vector2(Number(node, "offsetx"), Number(node, "offsety")),
                Parallax = new Vector2(Number(node, "parallaxx", 1f), Number(node, "parallaxy", 1f)),
                Color = Tint(tint, Number(node, "opacity", 1f)),
                CellWidth = _map.CellWidth,
                CellHeight = _map.CellHeight,
                Properties = Properties(node),
            };
            switch (node.Name.LocalName)
            {
                case "layer":
                    yield return layer with { Cells = [.. Cells(node)], Solid = Solid(layer) };
                    break;
                case "objectgroup":
                    yield return layer with { Things = [.. node.Elements("object").Select(Thing)] };
                    break;
                case "group":
                    yield return layer with { Inside = [.. Layers(node)] };
                    break;
                case "imagelayer" when node.Element("image") is { } image:
                    var path = Path.GetFullPath(Path.Combine(_folder, Text(image, "source")));
                    Clear(path, image);
                    var look = Whole(path, image);
                    var (width, height) = (look.Width, look.Height);
                    yield return layer with { Things = [new ArtThing(layer.Name, "", new Vector2(width / 2f, height / 2f), new Vector2(width, height), 0f, true, look, [], [])] };
                    break;
            }
        }
    }

    private static bool Solid(ArtLayer layer) => layer.Properties.FirstOrDefault(p => p.Name.Equals("solid", StringComparison.OrdinalIgnoreCase)) is { Value: { } said } ? said == "true" : ArtMap.IsWall(layer.Name);

    private IEnumerable<ArtCell> Cells(XElement layer)
    {
        if (layer.Element("data") is not { } data)
        {
            yield break;
        }

        var parts = data.Elements("chunk").ToList();
        foreach (var part in parts.Count > 0 ? parts : [data])
        {
            var (left, top) = (Int(part, "x"), Int(part, "y"));
            var width = part == data ? Int(layer, "width", _map.Width) : Int(part, "width");
            var gids = Gids(part, Text(data, "encoding"), Text(data, "compression"));
            for (var i = 0; i < gids.Count; i++)
            {
                if (Tile(gids[i]) is { } tile)
                {
                    // a tile bigger than the cell stands on the cell's bottom left
                    var set = _sets.FindLast(s => s.First <= (gids[i] & Id));
                    yield return new ArtCell(((left + (i % width)) * _map.CellWidth) + set.MoveX, ((top + (i / width) + 1) * _map.CellHeight) - tile.Height + set.MoveY, tile);
                }
            }
        }
    }

    private static List<uint> Gids(XElement part, string encoding, string compression)
    {
        if (encoding.Length == 0)
        {
            return [.. part.Elements("tile").Select(t => uint.Parse(Text(t, "gid", "0"), CultureInfo.InvariantCulture))];
        }

        var text = string.Concat(part.Nodes().OfType<XText>().Select(t => t.Value)).Trim();
        try
        {
            if (encoding == "csv")
            {
                return [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => uint.Parse(n, CultureInfo.InvariantCulture))];
            }

            using var packed = new MemoryStream(Convert.FromBase64String(text));
            using Stream open = compression switch
            {
                "" => packed,
                "zlib" => new ZLibStream(packed, CompressionMode.Decompress),
                "gzip" => new GZipStream(packed, CompressionMode.Decompress),
                _ => throw new ArtImportException($"The layers are packed with {compression}, which is not read here. In Tiled: Map > Map Properties > Tile Layer Format > CSV."),
            };
            using var reader = new BinaryReader(open);
            var (gids, buffer) = (new List<uint>(), new byte[4096]);
            for (int read; (read = reader.BaseStream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)) >= 4;)
            {
                for (var i = 0; i + 4 <= read; i += 4)
                {
                    gids.Add(BitConverter.ToUInt32(buffer, i));
                }

                if (gids.Count > MaxCells)
                {
                    throw new ArtImportException("A layer has too many cells to import.");
                }
            }

            return gids;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or OverflowException)
        {
            throw new ArtImportException("A layer's tiles cannot be read.", ex);
        }
    }

    private ArtTile? Tile(uint gid) => Find(gid) is { } found
        ? found.Tile with { FlipX = (gid & FlipX) != 0, FlipY = (gid & FlipY) != 0, Diagonal = (gid & Diagonal) != 0 } : null;

    private (ArtTile Tile, string Type)? Find(uint gid)
    {
        var id = gid & Id;
        var at = id == 0 ? -1 : _sets.FindLastIndex(s => s.First <= id);
        return at >= 0 && _sets[at].Tiles.TryGetValue(id - _sets[at].First, out var tile) ? (tile, _sets[at].Types.GetValueOrDefault(id - _sets[at].First, "")) : null;
    }

    private ArtThing Thing(XElement node)
    {
        if (Text(node, "template").Length > 0)
        {
            _map.Notes.Add("Objects made from Tiled templates come without what only the template says. Detach them in Tiled (right click > Detach) to keep it.");
        }

        var gid = uint.TryParse(Text(node, "gid"), CultureInfo.InvariantCulture, out var number) ? number : 0u;
        var (position, size, turn) = (new Vector2(Number(node, "x"), Number(node, "y")), new Vector2(Number(node, "width"), Number(node, "height")), Number(node, "rotation"));
        var tile = Tile(gid);
        if (tile is { } own && size == Vector2.Zero)
        {
            size = new Vector2(own.Width, own.Height);
        }

        // Tiled turns an object around its corner: the top left one, or the bottom left one of a picture.
        var middle = new Vector2(size.X / 2f, tile is null ? size.Y / 2f : -size.Y / 2f);
        var (sin, cos) = MathF.SinCos(turn * MathF.PI / 180f);
        middle = new Vector2((middle.X * cos) - (middle.Y * sin), (middle.X * sin) + (middle.Y * cos));
        var points = (node.Element("polygon") ?? node.Element("polyline")) is { } shape
            ? Points(shape) : [];
        var type = Text(node, "class", Text(node, "type"));
        return new ArtThing(Text(node, "name"), type.Length > 0 ? type : Find(gid)?.Type ?? "", position + middle, size, -turn, Int(node, "visible", 1) != 0, tile, points, Properties(node));
    }

    private static List<MapProperty> Properties(XElement node) => [.. (node.Element("properties")?.Elements("property") ?? [])
        .Select(p => new MapProperty(Text(p, "name"), Text(p, "value", string.Concat(p.Nodes().OfType<XText>().Select(t => t.Value)))))];

    private static Color Tint(string text, float opacity)
    {
        text = text.TrimStart('#');
        if (text.Length is not (6 or 8) || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var argb))
        {
            return new Color(1f, 1f, 1f, opacity);
        }

        var alpha = text.Length == 8 ? (argb >> 24) / 255f : 1f;
        return new Color(((argb >> 16) & 255) / 255f, ((argb >> 8) & 255) / 255f, (argb & 255) / 255f, alpha * opacity);
    }

    private static string Text(XElement node, string name, string otherwise = "") => node.Attribute(name)?.Value ?? otherwise;

    private static int Int(XElement node, string name, int otherwise = 0) => (int)Number(node, name, otherwise);

    private static float Number(XElement node, string name, float otherwise = 0f) =>
        float.TryParse(Text(node, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number) ? number : otherwise;
}

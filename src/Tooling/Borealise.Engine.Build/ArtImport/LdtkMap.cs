// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Borealise.Engine.Mathematics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build.ArtImport;

/// <summary>The levels of an LDtk world (<c>.ldtk</c>), each a map of its own: tiles, auto tiles, numbers (IntGrid) and entities.</summary>
internal static class LdtkMap
{
    public static IReadOnlyList<ArtMap> Read(string file)
    {
        var world = Load(file);
        if (world["defs"] is not JObject defs || world["jsonVersion"] is null)
        {
            throw new ArtImportException("This is not an LDtk world.");
        }

        var folder = Path.GetDirectoryName(file)!;
        var sets = new Dictionary<int, (ArtSet Set, string Image)>();
        foreach (var set in Objects(defs["tilesets"]).Where(s => (string?)s["relPath"] is not null))
        {
            var (image, grid, gap, edge) = (Path.GetFullPath(Path.Combine(folder, (string)set["relPath"]!)), Int(set, "tileGridSize"), Int(set, "spacing"), Int(set, "padding"));
            var (wide, high) = (Int(set, "__cWid"), Int(set, "__cHei"));
            var tiles = Enumerable.Range(0, wide * high).Select(i => new ArtTile(image, edge + (i % wide * (grid + gap)), edge + (i / wide * (grid + gap)), grid, grid)).ToList();
            var art = new ArtSet((string?)set["identifier"] ?? "", Math.Max(1, wide), tiles);
            foreach (var tag in Objects(set["enumTags"]).Where(t => ArtMap.IsWall((string?)t["enumValueId"] ?? "")))
            {
                art.Walls.UnionWith((tag["tileIds"] as JArray ?? []).Select(t => (int)t).Where(t => t < tiles.Count).Select(t => tiles[t]));
            }

            sets[Int(set, "uid")] = (art, image);
        }

        var layers = Objects(defs["layers"]).ToDictionary(l => Int(l, "uid"));
        var levels = Objects(world["levels"]).Concat(Objects(world["worlds"]).SelectMany(w => Objects(w["levels"]))).ToList();
        var name = Path.GetFileNameWithoutExtension(file);
        return [.. levels.Select(l => Level(l["layerInstances"] is JArray ? l : Load(Path.Combine(folder, (string?)l["externalRelPath"] ?? throw new ArtImportException("A level has no layers."))), levels.Count == 1 ? name : $"{name}-{(string?)l["identifier"]}", sets, layers))];
    }

    private static ArtMap Level(JObject level, string name, Dictionary<int, (ArtSet Set, string Image)> sets, Dictionary<int, JObject> defs)
    {
        var (width, height) = (Int(level, "pxWid"), Int(level, "pxHei"));
        var instances = Objects(level["layerInstances"]).Reverse().ToList(); // LDtk writes the top one first
        var grid = Math.Max(1, instances.Where(l => (string?)l["__type"] != "Entities").Select(l => Int(l, "__gridSize")).DefaultIfEmpty(instances.Count > 0 ? Int(instances[0], "__gridSize") : 16).Max());
        var map = new ArtMap(name, width / grid, height / grid, grid, grid, [],
            [.. Fields(level), new MapProperty("worldX", Int(level, "worldX").ToString(CultureInfo.InvariantCulture)), new MapProperty("worldY", Int(level, "worldY").ToString(CultureInfo.InvariantCulture))]);
        foreach (var layer in instances)
        {
            var own = Math.Max(1, Int(layer, "__gridSize"));
            var title = (string?)layer["__identifier"] ?? "layer";
            var into = new ArtLayer(title)
            {
                Visible = (bool?)layer["visible"] ?? true,
                Color = new Color(1f, 1f, 1f, (float?)layer["__opacity"] ?? 1f),
                Offset = new Vector2(Int(layer, "__pxTotalOffsetX"), Int(layer, "__pxTotalOffsetY")),
                CellWidth = own,
                CellHeight = own,
                Solid = ArtMap.IsWall(title),
            };
            if ((int?)layer["__tilesetDefUid"] is { } uid && sets.TryGetValue(uid, out var set))
            {
                if (!map.Sets.Contains(set.Set))
                {
                    map.Sets.Add(set.Set);
                }

                var size = set.Set.Tiles.Count > 0 ? set.Set.Tiles[0].Width : own;
                foreach (var tile in Objects(layer["autoLayerTiles"]).Concat(Objects(layer["gridTiles"])))
                {
                    var (px, src, turned) = (tile["px"]!, tile["src"]!, Int(tile, "f"));
                    into.Cells.Add(new ArtCell((int)px[0]!, (int)px[1]!, new ArtTile(set.Image, (int)src[0]!, (int)src[1]!, size, size, (turned & 1) != 0, (turned & 2) != 0)));
                }
            }

            into.Things.AddRange(Objects(layer["entityInstances"]).Select(e => Entity(e, sets)));
            if ((string?)layer["__type"] == "IntGrid" && layer["intGridCsv"] is JArray numbers)
            {
                var (columns, rows) = (Math.Max(1, Int(layer, "__cWid")), Int(layer, "__cHei"));
                var names = Objects(defs.GetValueOrDefault(Int(layer, "layerDefUid"))?["intGridValues"]).ToDictionary(v => Int(v, "value"), v => (string?)v["identifier"]);
                foreach (var value in numbers.Select((n, i) => (Number: (int)n, X: i % columns, Y: rows - 1 - (i / columns))).Where(n => n.Number > 0).GroupBy(n => n.Number).OrderBy(g => g.Key))
                {
                    var called = names.GetValueOrDefault(value.Key) is { Length: > 0 } said ? said : value.Key.ToString(CultureInfo.InvariantCulture);
                    into.Inside.Add(new ArtLayer(called)
                    {
                        CellWidth = own, CellHeight = own, Solid = ArtMap.IsWall(called) || into.Solid,
                        Numbers = [.. value.Select(n => new TileCell(n.X, n.Y, n.Number))],
                    });
                }

                into = into with { Solid = false }; // the numbers are the walls, not the pictures over them
            }

            map.Layers.Add(into);
        }

        return map;
    }

    private static ArtThing Entity(JObject entity, Dictionary<int, (ArtSet Set, string Image)> sets)
    {
        var (width, height) = (Int(entity, "width"), Int(entity, "height"));
        var (px, pivot) = (entity["px"]!, entity["__pivot"]);
        var middle = new Vector2((float)px[0]! + ((0.5f - ((float?)pivot?[0] ?? 0f)) * width), (float)px[1]! + ((0.5f - ((float?)pivot?[1] ?? 0f)) * height));
        ArtTile? look = entity["__tile"] is JObject tile && sets.TryGetValue(Int(tile, "tilesetUid"), out var set)
            ? new ArtTile(set.Image, Int(tile, "x"), Int(tile, "y"), Int(tile, "w"), Int(tile, "h")) : null;
        var type = (string?)entity["__identifier"] ?? "";
        return new ArtThing(type, type, middle, new Vector2(width, height), 0f, true, look, [], [.. Fields(entity), new MapProperty("iid", (string?)entity["iid"] ?? "")]);
    }

    private static IEnumerable<MapProperty> Fields(JObject of) => Objects(of["fieldInstances"]).Where(f => f["__value"] is { Type: not JTokenType.Null })
        .Select(f => new MapProperty((string?)f["__identifier"] ?? "", f["__value"] is JValue { Value: { } value } ? value is bool yes ? yes ? "true" : "false" : Convert.ToString(value, CultureInfo.InvariantCulture)! : f["__value"]!.ToString(Formatting.None)));

    private static IEnumerable<JObject> Objects(JToken? list) => (list as JArray)?.OfType<JObject>() ?? [];

    private static int Int(JObject of, string name) => (int?)(double?)of[name] ?? 0;

    private static JObject Load(string file)
    {
        try
        {
            return JObject.Parse(File.ReadAllText(file));
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            throw new ArtImportException($"{Path.GetFileName(file)} cannot be read: {ex.Message}", ex);
        }
    }
}

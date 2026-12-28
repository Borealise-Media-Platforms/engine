// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Borealise.Engine.Assets;
using Borealise.Engine.Graphics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build.ArtImport;

/// <param name="Files">What was written, by its path in Assets.</param>
/// <param name="Notes">What of the drawing could not be kept, for its author.</param>
public sealed record ArtImportResult(IReadOnlyList<string> Files, IReadOnlyList<string> Notes);

/// <summary>
/// Turns files of drawing programs and map editors that lie in Assets into assets next to them: an Aseprite file into a sprite sheet and an
/// animation for each tag, a Tiled map or the levels of an LDtk world into prefabs. Doing it again after a change writes the same files, so
/// what uses them stays connected.
/// </summary>
public static class ArtImporter
{
    /// <summary>The files it knows, by extension.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".aseprite", ".ase", ".tmx", ".ldtk"];

    public static bool Knows(string file) => Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    /// <summary>The files to import after some of Assets changed: themselves, and the maps that use a changed picture or tileset.</summary>
    public static IReadOnlyList<string> Affected(AssetDatabase assets, IEnumerable<string> changed)
    {
        ArgumentNullException.ThrowIfNull(assets);
        var paths = changed.ToHashSet(StringComparer.Ordinal);
        var found = paths.Where(Knows).ToHashSet(StringComparer.Ordinal);
        var names = paths.Where(p => IsPart(p)).Select(p => Path.GetFileName(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count > 0)
        {
            bool Uses(string path)
            {
                var text = File.ReadAllText(Path.Combine(assets.AssetsDirectory, path));
                return names.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));
            }

            var all = assets.Assets.Select(a => a.Path).ToList();
            names.UnionWith(all.Where(p => p.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) && Uses(p)).Select(p => Path.GetFileName(p)).ToList());
            found.UnionWith(all.Where(p => Path.GetExtension(p).ToUpperInvariant() is ".TMX" or ".LDTK" && Uses(p)));
        }

        return [.. found.Order(StringComparer.Ordinal)];
    }

    private static bool IsPart(string path) => Path.GetExtension(path).ToUpperInvariant() is ".TSX" or ".LDTKL" or ".PNG" or ".JPG" or ".JPEG" or ".BMP" or ".ASEPRITE" or ".ASE";

    /// <summary>Imports one file.</summary>
    /// <param name="source">Its path in Assets.</param>
    /// <param name="replacePrefab">Writes a prefab that is there already (its id, the new text); the editor updates its copies too. Null: just the file.</param>
    /// <exception cref="ArtImportException">The file cannot be imported; nothing was written.</exception>
    public static ArtImportResult Import(AssetDatabase assets, ComponentRegistry registry, string source, Action<Guid, string>? replacePrefab = null)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(source);
        var file = Path.Combine(assets.AssetsDirectory, source);
        try
        {
            return IsSprite(source) ? Sprite(assets, source, file) : Maps(assets, registry, source, file, replacePrefab);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            throw new ArtImportException(ex.Message, ex);
        }
    }

    private static ArtImportResult Sprite(AssetDatabase assets, string source, string file)
    {
        var art = AsepriteFile.Read(File.ReadAllBytes(file));
        var stem = Path.ChangeExtension(source, null).Replace('\\', '/');
        var columns = (int)Math.Ceiling(Math.Sqrt(art.Frames.Count * (double)art.Height / art.Width)); // about square, whole on every graphics card
        columns = Math.Clamp(columns, 1, art.Frames.Count);
        var (width, height) = (columns * art.Width, (art.Frames.Count + columns - 1) / columns * art.Height);
        if (width > 8192 || height > 8192)
        {
            throw new ArtImportException($"Its frames make a sheet of {width} x {height} pixels; at most 8192 each way work on every computer.");
        }

        var sheet = new Image(width, height, new byte[width * height * 4]);
        for (var i = 0; i < art.Frames.Count; i++)
        {
            var (left, top) = (i % columns * art.Width, i / columns * art.Height);
            for (var y = 0; y < art.Height; y++)
            {
                art.Frames[i].Pixels.AsSpan(y * art.Width * 4, art.Width * 4).CopyTo(sheet.Pixels.AsSpan((((top + y) * width) + left) * 4));
            }
        }

        var texture = Picture(assets, stem + ".png", sheet, art.Width);
        var clips = new Dictionary<string, byte[]>();
        var tags = art.Tags.Count > 0 ? art.Tags : art.Frames.Count > 1 ? [new AsepriteTag("", 0, art.Frames.Count - 1, 0, 0)] : [];
        foreach (var tag in tags)
        {
            var frames = Enumerable.Range(tag.From, Math.Max(0, Math.Min(tag.To, art.Frames.Count - 1) - tag.From + 1)).ToList();
            var pingPong = tag.Direction is 2 or 3 && tag.Repeat == 0 && frames.Count > 2;
            if (frames.Count == 0)
            {
                continue;
            }

            if (tag.Direction is 1 or 3)
            {
                frames.Reverse();
            }

            if (tag.Direction is 2 or 3 && !pingPong)
            {
                frames.AddRange(frames.Skip(1).Take(frames.Count - 2).Reverse().ToList());
            }

            frames = [.. Enumerable.Repeat(frames, tag.Repeat is > 0 and <= 20 ? tag.Repeat : 1).SelectMany(f => f)];
            var path = tag.Name.Length == 0 ? stem + SpriteAnimationClip.Extension : $"{stem}-{FileName(tag.Name)}{SpriteAnimationClip.Extension}";
            var (rate, durations) = Timed([.. frames.Select(f => art.Durations[f])]);
            var clip = new JObject
            {
                ["schemaVersion"] = SpriteAnimationClip.CurrentSchemaVersion,
                ["texture"] = new AssetRef(texture).ToString(),
                ["frameWidth"] = art.Width,
                ["frameHeight"] = art.Height,
                ["columns"] = columns,
                ["frames"] = new JArray(frames),
                ["frameRate"] = rate,
                ["loop"] = tag.Repeat == 0,
            };
            if (pingPong)
            {
                clip["pingPong"] = true;
            }

            if (durations.Count > 0)
            {
                clip["durations"] = new JObject(durations.Select(d => new JProperty(d.Key.ToString(CultureInfo.InvariantCulture), d.Value)));
            }

            Keep(Path.Combine(assets.AssetsDirectory, path), clip, frames);
            clips[path] = Utf8(clip.ToString());
        }

        Write(assets, clips);
        return new ArtImportResult([stem + ".png", .. clips.Keys], [.. art.Notes]);
    }

    /// <summary>The speed most of the frames have, and the seconds of the others.</summary>
    internal static (float Rate, IReadOnlyDictionary<int, float> Durations) Timed(IReadOnlyList<int> milliseconds)
    {
        var usual = milliseconds.GroupBy(m => m).MaxBy(g => g.Count())!.Key;
        return (Math.Min(1000f / usual, 240f), milliseconds.Index().Where(m => m.Item != usual).ToDictionary(m => m.Index, m => m.Item / 1000f));
    }

    /// <summary>Events and pivots are not drawn in Aseprite: those somebody gave the clip here go with their pictures into the new one.</summary>
    private static void Keep(string file, JObject clip, List<int> frames)
    {
        if (!File.Exists(file))
        {
            return;
        }

        JObject before;
        SpriteAnimationClip old;
        try
        {
            var text = File.ReadAllText(file);
            (before, old) = (JObject.Parse(text), SpriteAnimationClip.Parse(text, file));
        }
        catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or SerializationException)
        {
            return;
        }

        foreach (var name in new[] { "events", "pivots" })
        {
            var kept = new JObject();
            foreach (var property in (before[name] as JObject ?? []).Properties())
            {
                var at = int.Parse(property.Name, CultureInfo.InvariantCulture);
                at = at < frames.Count && frames[at] == old.Frames[at] ? at : frames.IndexOf(old.Frames[at]);
                if (at >= 0)
                {
                    kept[at.ToString(CultureInfo.InvariantCulture)] = property.Value;
                }
            }

            if (kept.Count > 0)
            {
                clip[name] = kept;
            }
        }

        if (before["pivot"] is { } pivot)
        {
            clip["pivot"] = pivot;
        }
    }

    private static ArtImportResult Maps(AssetDatabase assets, ComponentRegistry registry, string source, string file, Action<Guid, string>? replacePrefab)
    {
        var folder = (Path.GetDirectoryName(source) ?? "").Replace('\\', '/');
        var pictures = new Dictionary<string, Image>(StringComparer.Ordinal);
        Image Load(string path) => pictures.TryGetValue(path, out var known) ? known : pictures[path] = Open(path);

        var maps = Path.GetExtension(source).Equals(".tmx", StringComparison.OrdinalIgnoreCase) ? [TiledMap.Read(file, Load)] : LdtkMap.Read(file);
        var serializer = new SceneSerializer(registry, assets);
        var outputs = maps.Select(m => $"{(folder.Length > 0 ? folder + "/" : "")}{FileName(m.Name)}").ToList();
        var prefabs = new Dictionary<string, (Guid, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var prefab in assets.Assets.Where(a => a.Type == AssetTypes.Prefab && !outputs.Contains(Path.ChangeExtension(a.Path, null).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase)).OrderBy(a => a.Path, StringComparer.Ordinal))
        {
            prefabs.TryAdd(Path.GetFileNameWithoutExtension(prefab.Path), (prefab.Guid, File.ReadAllText(assets.FullPath(prefab.Guid))));
        }

        var writers = maps.Select(m => new MapWriter(m, Load, prefabs, serializer)).ToList();
        writers.ForEach(w => w.Draw()); // everything that can go wrong does so before a file is written
        var (written, notes) = (new List<string>(), new HashSet<string>());
        foreach (var ((map, writer), stem) in maps.Zip(writers).Zip(outputs))
        {
            var sheets = new Dictionary<(int Width, int Height), AssetRef>();
            foreach (var (size, sheet) in writer.Sheets)
            {
                var name = size == (map.CellWidth, map.CellHeight) ? $"{stem}-tiles.png" : $"{stem}-tiles-{size.Width}x{size.Height}.png";
                sheets[size] = new AssetRef(Picture(assets, name, sheet, map.CellWidth));
                written.Add(name);
            }

            var tileSets = new Dictionary<(int Width, int Height), AssetRef>();
            foreach (var (size, sheet) in sheets)
            {
                var name = Path.ChangeExtension(assets.TryGetPath(sheet.Guid, out var picture) ? picture.Replace('\\', '/') : stem, TileSet.Extension);
                if (writer.Tiles(size, sheet, Existing(assets, name)) is { } set)
                {
                    Write(assets, new Dictionary<string, byte[]> { [name] = Utf8(set.Serialize()) });
                    tileSets[size] = assets.TryGetGuid(name, out var made) ? new AssetRef(made) : throw new ArtImportException($"{name} was not taken into the project.");
                    written.Add(name);
                }
            }

            var parts = AssetRef.None;
            if (writer.Parts is { } others)
            {
                parts = new AssetRef(Picture(assets, $"{stem}-pictures.png", others, map.CellWidth));
                written.Add($"{stem}-pictures.png");
            }

            var json = writer.Prefab(sheets, tileSets, parts);
            var prefab = stem + ".brlsprefab";
            if (replacePrefab is not null && assets.TryGetGuid(prefab, out var there))
            {
                replacePrefab(there, json);
            }
            else
            {
                Write(assets, new Dictionary<string, byte[]> { [prefab] = Utf8(json) });
            }

            written.Add(prefab);
            notes.UnionWith(map.Notes);
        }

        return new ArtImportResult(written, [.. notes]);
    }

    /// <summary>The tile set that is there from before; null without one, or when it cannot be read.</summary>
    private static TileSet? Existing(AssetDatabase assets, string path)
    {
        try
        {
            var file = Path.Combine(assets.AssetsDirectory, path);
            return File.Exists(file) ? TileSet.Parse(File.ReadAllText(file), path) : null;
        }
        catch (SerializationException)
        {
            return null;
        }
    }

    /// <summary>A map's picture, which may be an Aseprite file: its first frame.</summary>
    private static Image Open(string path)
    {
        if (!File.Exists(path))
        {
            throw new ArtImportException($"The picture {path} is not there. Keep the pictures where the map looks for them.");
        }

        try
        {
            return IsSprite(path) ? AsepriteFile.Read(File.ReadAllBytes(path)).Frames[0] : Image.Load(path);
        }
        catch (InvalidDataException ex)
        {
            throw new ArtImportException(ex.Message, ex);
        }
    }

    private static bool IsSprite(string path) => Path.GetExtension(path).ToUpperInvariant() is ".ASEPRITE" or ".ASE";

    /// <summary>A picture of pixels, with sharp edges the first time: how it is shown is up to its settings from then on.</summary>
    private static Guid Picture(AssetDatabase assets, string path, Image image, int pixelsPerUnit)
    {
        var known = assets.TryGetGuid(path, out var guid);
        Write(assets, new Dictionary<string, byte[]> { [path] = PngFile.Encode(image) });
        if (known)
        {
            return guid;
        }

        guid = assets.TryGetGuid(path, out var made) ? made : throw new ArtImportException($"{path} was not taken into the project.");
        var settings = assets.GetSettings(guid);
        (settings["filter"], settings["generateMipmaps"], settings["pixelsPerUnit"]) = ("point", false, (float)pixelsPerUnit);
        assets.UpdateSettings(guid, settings);
        return guid;
    }

    /// <summary>Only what changed: an unchanged file would be imported again for nothing.</summary>
    private static void Write(AssetDatabase assets, Dictionary<string, byte[]> files)
    {
        var changed = files.Where(f => Path.Combine(assets.AssetsDirectory, f.Key) is var at && !(File.Exists(at) && File.ReadAllBytes(at).AsSpan().SequenceEqual(f.Value))).ToDictionary();
        if (changed.Count > 0)
        {
            assets.WriteFiles(changed);
        }
    }

    private static byte[] Utf8(string text) => new System.Text.UTF8Encoding(false).GetBytes(text);

    private static string FileName(string name)
    {
        var plain = string.Concat(name.Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ' ? c.ToString(CultureInfo.InvariantCulture) : "_")).Trim(' ', '.');
        return plain.Length > 0 ? plain : "unnamed";
    }
}

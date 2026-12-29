// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Assets;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>
/// A picture that is cut into sprites (UI-free): the cuts of its .meta, ways to make many at once, undo and redo, and saving. The other import
/// settings are left as they are, also when somebody changes them meanwhile.
/// </summary>
public sealed class SpriteCutDocument
{
    private readonly AssetDatabase _assets;
    private readonly List<SpriteCut[]> _undo = [];
    private readonly List<SpriteCut[]> _redo = [];
    private readonly JsonSerializer _json = BrlsJson.CreateSerializer();
    private SpriteCut[] _committed;
    private SpriteCut[] _saved;

    /// <exception cref="KeyNotFoundException">The project has no such asset.</exception>
    /// <exception cref="InvalidDataException">It is not a picture that can be read.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public SpriteCutDocument(AssetDatabase assets, Guid texture)
    {
        ArgumentNullException.ThrowIfNull(assets);
        (_assets, Texture) = (assets, texture);
        FullPath = assets.FullPath(texture);
        ReadPicture();
        var settings = assets.GetTextureSettings(texture);
        Cuts = settings.Sprites;
        CutFor = settings.SpritesSize is [> 0 and var width, > 0 and var height] ? new Vector2(width, height) : null;
        _committed = _saved = [.. Cuts];
        Disk.Took(MetaPath, File.ReadAllText(MetaPath));
    }

    public Guid Texture { get; }

    /// <summary>The picture's file.</summary>
    public string FullPath { get; private set; }

    /// <summary>Where the cuts are kept.</summary>
    public string MetaPath => FullPath + AssetDatabase.MetaExtension;

    /// <summary>What a series is called when nobody says.</summary>
    public string Name => Path.GetFileNameWithoutExtension(FullPath);

    /// <summary>The picture itself; an SVG as large as its document, whose units the cuts are in.</summary>
    public Image Picture { get; private set; } = null!;

    public Vector2 Size => new(Picture.Width, Picture.Height);

    /// <summary>The size of the picture the cuts were made on; null when nobody wrote it down.</summary>
    public Vector2? CutFor { get; private set; }

    /// <summary>The picture was replaced by one of another size since.</summary>
    public bool IsOtherSize => Cuts.Count > 0 && CutFor is { } cut && cut != Size;

    public List<SpriteCut> Cuts { get; private set; }

    public DiskFile Disk { get; } = new();

    public bool IsDirty => !_committed.SequenceEqual(_saved);

    /// <summary>The .meta as <see cref="Save"/> would write it, as of the last <see cref="Commit"/>.</summary>
    public string Committed
    {
        get
        {
            var meta = BrlsJson.Parse(File.ReadAllText(MetaPath));
            if (meta["settings"] is not JObject settings)
            {
                meta["settings"] = settings = [];
            }

            Put(settings, _committed);
            return BrlsJson.ToText(meta);
        }
    }

    /// <summary>The file was renamed or moved: it is saved there from now on.</summary>
    public void MovedTo(string fullPath) => FullPath = fullPath;

    /// <summary>Reads the picture again.</summary>
    public void ReadPicture() => Picture = Image.Load(FullPath);

    /// <summary>Whether a part of a cut is outside the picture.</summary>
    public bool IsOutside(SpriteCut cut)
    {
        ArgumentNullException.ThrowIfNull(cut);
        return cut.Rect.X < 0f || cut.Rect.Y < 0f || cut.Rect.X + cut.Rect.Width > Picture.Width || cut.Rect.Y + cut.Rect.Height > Picture.Height;
    }

    /// <summary>The cut at a place of the picture, the smallest when they lie over each other; -1 for none.</summary>
    public int At(Vector2 pixel) =>
        Enumerable.Range(0, Cuts.Count).Where(i => Cuts[i].Rect.Contains(pixel)).OrderBy(i => Cuts[i].Rect.Area).FirstOrDefault(-1);

    /// <summary>Whole pixels inside the picture, at least one.</summary>
    public Rect Fitted(Rect rect)
    {
        var (min, max) = (rect.Min, rect.Max);
        var left = Math.Clamp(MathF.Round(min.X), 0f, Picture.Width - 1f);
        var top = Math.Clamp(MathF.Round(min.Y), 0f, Picture.Height - 1f);
        return new Rect(left, top, Math.Clamp(MathF.Round(max.X) - left, 1f, Picture.Width - left), Math.Clamp(MathF.Round(max.Y) - top, 1f, Picture.Height - top));
    }

    /// <summary>A new cut at the end; says where it is.</summary>
    public int Add(Rect rect)
    {
        Cuts.Add(New(Fitted(rect), Free(Name)));
        return Cuts.Count - 1;
    }

    public void Remove(IEnumerable<int> cuts) => Known(cuts).OrderDescending().ToList().ForEach(Cuts.RemoveAt);

    /// <summary>Changes cuts, each on its own; their borders stay inside them.</summary>
    public void Change(IEnumerable<int> cuts, Func<SpriteCut, SpriteCut> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        foreach (var i in Known(cuts))
        {
            var cut = change(Cuts[i]);
            var (rect, border) = (cut.Rect, cut.Border);
            var (left, top) = (Math.Clamp(border.X, 0f, rect.Width), Math.Clamp(border.Y, 0f, rect.Height));
            Cuts[i] = cut with { Border = new Vector4(left, top, Math.Clamp(border.Z, 0f, rect.Width - left), Math.Clamp(border.W, 0f, rect.Height - top)) };
        }
    }

    /// <summary>Moves cuts together, no farther than the picture goes.</summary>
    public void Move(IEnumerable<int> cuts, Vector2 by)
    {
        var chosen = Known(cuts);
        if (chosen.Count == 0)
        {
            return;
        }

        var (min, max) = (chosen.Select(i => Cuts[i].Rect.Min).Aggregate(Vector2.Min), chosen.Select(i => Cuts[i].Rect.Max).Aggregate(Vector2.Max));
        static float Within(float by, float room, float after) => room + after <= 0f ? 0f : Math.Clamp(MathF.Round(by), -MathF.Max(0f, room), MathF.Max(0f, after));
        by = new Vector2(Within(by.X, min.X, Picture.Width - max.X), Within(by.Y, min.Y, Picture.Height - max.Y));
        chosen.ForEach(i => Cuts[i] = Cuts[i] with { Rect = new Rect(Cuts[i].Rect.Position + by, Cuts[i].Rect.Size) });
    }

    /// <summary>Gives cuts one name with numbers: walk_0, walk_1. One alone gets the name as it is.</summary>
    public void Rename(IEnumerable<int> cuts, string name)
    {
        var chosen = Known(cuts);
        for (var i = 0; i < chosen.Count; i++)
        {
            Cuts[chosen[i]] = Cuts[chosen[i]] with { Name = chosen.Count == 1 ? name : $"{name}_{i}" };
        }
    }

    /// <summary>
    /// What <see cref="Replace"/> would make of these places. One that lies mostly where a cut is now stays that cut, with its name, pivot and border,
    /// so cutting a sheet anew does not break what uses it.
    /// </summary>
    public IReadOnlyList<SpriteCut> Anew(IReadOnlyList<Rect> places, Vector2 pivot)
    {
        ArgumentNullException.ThrowIfNull(places);
        var (left, result) = (Cuts.ToList(), new List<SpriteCut>());
        foreach (var place in places.Select(Fitted))
        {
            var same = left.Select(c => (Cut: c, Shared: c.Rect.TryIntersect(place, out var both) ? both.Area / MathF.Max(c.Rect.Area, place.Area) : 0f)).Where(c => c.Shared > 0.5f).OrderByDescending(c => c.Shared).FirstOrDefault().Cut;
            if (same is not null)
            {
                left.Remove(same);
                result.Add(same with { Rect = place });
            }
            else
            {
                result.Add(New(place, "", pivot, result.Concat(Cuts)));
            }
        }

        var names = result.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        for (var (i, number) = (0, 0); i < result.Count; i++)
        {
            if (result[i].Name.Length == 0)
            {
                while (!names.Add($"{Name}_{number}"))
                {
                    number++;
                }

                result[i] = result[i] with { Name = $"{Name}_{number}" };
            }
        }

        return result;
    }

    /// <summary>Puts other cuts in the place of all there are.</summary>
    public void Replace(IReadOnlyList<SpriteCut> cuts)
    {
        ArgumentNullException.ThrowIfNull(cuts);
        Cuts.Clear();
        Cuts.AddRange(cuts);
    }

    /// <summary>The cells of a grid that have something in them.</summary>
    public IReadOnlyList<Rect> Cells(SheetGrid grid) => [.. grid.Fitted(Picture.Width).Rows(Picture).SelectMany(r => r.Cells).Select(grid.Fitted(Picture.Width).Cell).Where(c => c.X + c.Width <= Picture.Width && c.Y + c.Height <= Picture.Height)];

    /// <summary>The cuts as they would be on the picture there is now, when it is the old one in another size.</summary>
    public void ScaleWithPicture()
    {
        if (CutFor is not { } was || was == Size)
        {
            return;
        }

        var (x, y) = (Size.X / was.X, Size.Y / was.Y);
        Change(Enumerable.Range(0, Cuts.Count), c => c with
        {
            Rect = Fitted(new Rect(c.Rect.X * x, c.Rect.Y * y, c.Rect.Width * x, c.Rect.Height * y)),
            Border = new Vector4(MathF.Round(c.Border.X * x), MathF.Round(c.Border.Y * y), MathF.Round(c.Border.Z * x), MathF.Round(c.Border.W * y)),
        });
        CutFor = Size;
    }

    /// <summary>The files of the project that use one of these cuts, with the names of the cuts they use.</summary>
    /// <param name="open">Texts that are open with changes the files do not have yet, by their paths in Assets.</param>
    public IReadOnlyList<(string File, IReadOnlyList<string> Cuts)> Uses(IEnumerable<SpriteCut> cuts, IReadOnlyList<(string File, string Text)>? open = null)
    {
        var asked = cuts.Select(c => (c.Name, Text: new AssetRef(Texture, c.SubAsset).ToString())).ToList();
        if (asked.Count == 0)
        {
            return [];
        }

        var uses = new List<(string, IReadOnlyList<string>)>();
        foreach (var (file, text) in (open ?? []).Concat(_assets.GetDependents(Texture).Where(u => open?.Any(o => o.File == u.Path) != true).Select(u => (u.Path, File.ReadAllText(_assets.FullPath(u.Guid))))))
        {
            string[] used = [.. asked.Where(a => text.Contains(a.Text + "\"", StringComparison.OrdinalIgnoreCase)).Select(a => a.Name)];
            if (used.Length > 0)
            {
                uses.Add((file, used));
            }
        }

        return uses;
    }

    /// <summary>Records one undo step if the cuts changed since the last. Call when no edit is in progress.</summary>
    public void Commit()
    {
        if (!Cuts.SequenceEqual(_committed))
        {
            _undo.Add(_committed);
            _redo.Clear();
            _committed = [.. Cuts];
        }
    }

    public void Undo()
    {
        Commit();
        Step(_undo, _redo);
    }

    public void Redo() => Step(_redo, _undo);

    private void Step(List<SpriteCut[]> from, List<SpriteCut[]> to)
    {
        if (from.Count > 0)
        {
            to.Add(_committed);
            _committed = from[^1];
            from.RemoveAt(from.Count - 1);
            Replace(_committed);
        }
    }

    /// <summary>Looks whether something else changed the cuts, and takes that over when nothing is unsaved here.</summary>
    /// <exception cref="IOException">The file cannot be read now.</exception>
    public OutsideChange CheckDisk()
    {
        if (Disk.News(MetaPath) is not { } text)
        {
            return OutsideChange.None;
        }

        TextureImportSettings settings;
        try
        {
            settings = TextureImporter.Read(new TextureImporter().NormalizeSettings(BrlsJson.Parse(text)["settings"] as JObject ?? [], []));
        }
        catch (JsonException)
        {
            return OutsideChange.Broken;
        }

        if (Same(settings.Sprites, _saved))
        {
            Disk.Took(MetaPath, text); // the filter or another setting: not ours
            return OutsideChange.None;
        }

        if (IsDirty || !Cuts.SequenceEqual(_committed))
        {
            return OutsideChange.KeptMine;
        }

        _undo.Add(_committed);
        _redo.Clear();
        Replace(settings.Sprites);
        _committed = _saved = [.. Cuts];
        Disk.Took(MetaPath, text);
        return OutsideChange.Reloaded;
    }

    /// <summary>Writes the cuts into the .meta and imports the picture again. Returns what the import had to say.</summary>
    /// <exception cref="IOException">It cannot be written.</exception>
    public IReadOnlyList<string> Save()
    {
        Commit();
        var settings = _assets.GetSettings(Texture);
        Put(settings, _committed);
        var problems = _assets.UpdateSettings(Texture, settings);
        Disk.Took(MetaPath, File.ReadAllText(MetaPath));
        (_saved, CutFor) = (_committed, Size);
        return problems;
    }

    private void Put(JObject settings, SpriteCut[] cuts)
    {
        settings.Remove("sprites");
        settings.Remove("spritesSize");
        if (cuts.Length > 0)
        {
            settings["sprites"] = JArray.FromObject(cuts, _json);
            settings["spritesSize"] = new JArray(Picture.Width, Picture.Height);
        }
    }

    private bool Same(IEnumerable<SpriteCut> one, IEnumerable<SpriteCut> other) => JToken.DeepEquals(JArray.FromObject(one, _json), JArray.FromObject(other, _json));

    private SpriteCut New(Rect rect, string name, Vector2? pivot = null, IEnumerable<SpriteCut>? taken = null) =>
        new(SpriteCut.NewId((taken ?? Cuts).Concat(_saved)), name, rect, pivot ?? new Vector2(0.5f, 0.5f), default);

    private string Free(string name)
    {
        var names = Cuts.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        return Enumerable.Range(0, int.MaxValue).Select(i => $"{name}_{i}").First(n => !names.Contains(n));
    }

    private List<int> Known(IEnumerable<int> cuts) => [.. cuts.Where(c => c >= 0 && c < Cuts.Count).Distinct().Order()];
}

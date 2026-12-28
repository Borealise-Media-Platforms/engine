// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Services;

/// <summary>What a sprite animation does at its end.</summary>
public enum AnimationMode
{
    Loop,
    Once,
    PingPong,
    PingPongOnce,
}

/// <summary>One picture of a sprite animation that is edited.</summary>
/// <param name="Cell">Its place in the sheet.</param>
/// <param name="Seconds">How long it stays; null as long as the clip's speed says.</param>
/// <param name="Event">What the game hears when it shows; empty for nothing.</param>
/// <param name="Pivot">Where it is held; null as the clip says.</param>
public sealed record SpriteFrame(int Cell, float? Seconds = null, string Event = "", string Value = "", Vector2? Pivot = null);

/// <summary>
/// A sprite animation (<c>.brlsanim</c>) open in the Sprite Animation editor: its sheet, the frames in order, undo and redo by snapshots,
/// and saving (UI-free). A clip without frames can be edited too; <see cref="Problems"/> says what is missing. What the editor does not
/// know in the file stays there.
/// </summary>
public sealed class SpriteAnimationDocument
{
    private static readonly string[] ByFrame = ["durations", "events", "pivots"];
    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private JObject _file = [];
    private string _committed;
    private string _saved;
    private (string Json, SpriteAnimationClip? Clip, IReadOnlyList<string> Problems)? _parsed;

    /// <exception cref="SerializationException">The file is not JSON.</exception>
    public SpriteAnimationDocument(string fullPath)
    {
        FullPath = fullPath;
        var text = File.ReadAllText(fullPath);
        Load(text);
        Disk.Took(fullPath, text);
        _committed = _saved = Serialize();
    }

    public string FullPath { get; private set; }

    /// <summary>The file was renamed or moved: it is saved there from now on.</summary>
    public void MovedTo(string fullPath) => FullPath = fullPath;

    /// <summary>The sheet and how it is cut.</summary>
    public SheetGrid Sheet { get; set; }

    public float FrameRate { get; set; } = 10f;

    public AnimationMode Mode { get; set; }

    /// <summary>Where the frames without their own pivot are held; null leaves it to the sprite.</summary>
    public Vector2? Pivot { get; set; }

    public List<SpriteFrame> Frames { get; } = [];

    public bool IsDirty => _committed != _saved;

    /// <summary>What <see cref="Save"/> would write, as of the last <see cref="Commit"/>.</summary>
    public string Committed => _committed;

    /// <summary>The file as the editor last saw it.</summary>
    public DiskFile Disk { get; } = new();

    /// <summary>The clip as the game would play it; null while something is missing.</summary>
    public SpriteAnimationClip? Clip => Parsed().Clip;

    /// <summary>The mistakes the runtime would report.</summary>
    public IReadOnlyList<string> Problems => Parsed().Problems;

    /// <summary>A new clip; with a sheet it is cut as it seems to be meant.</summary>
    public static string NewJson(SheetGrid sheet) => new JObject
    {
        ["schemaVersion"] = SpriteAnimationClip.CurrentSchemaVersion,
        ["texture"] = sheet.Texture == Guid.Empty ? null : new AssetRef(sheet.Texture).ToString(),
        ["frameWidth"] = sheet.CellWidth,
        ["frameHeight"] = sheet.CellHeight,
        ["columns"] = sheet.Columns,
        ["frames"] = new JArray(),
        ["frameRate"] = 10,
        ["loop"] = true,
    }.ToString();

    /// <summary>Puts cells of the sheet in as frames, and says where the first one is.</summary>
    /// <param name="at">Before this frame; the count for the end.</param>
    public int Insert(int at, IEnumerable<int> cells)
    {
        at = Math.Clamp(at, 0, Frames.Count);
        Frames.InsertRange(at, cells.Select(c => new SpriteFrame(c)));
        return at;
    }

    /// <summary>Moves frames together before another one; they keep their order. Says where the first one is then.</summary>
    /// <param name="before">A place in the list as it is now; its count for the end.</param>
    public int Move(IEnumerable<int> frames, int before)
    {
        var chosen = Known(frames);
        var moved = chosen.Select(i => Frames[i]).ToList();
        var at = Math.Clamp(before, 0, Frames.Count) - chosen.Count(i => i < before);
        Remove(chosen);
        Frames.InsertRange(at, moved);
        return at;
    }

    public void Remove(IEnumerable<int> frames) => Known(frames).OrderDescending().ToList().ForEach(Frames.RemoveAt);

    /// <summary>Puts copies of frames after the last of them, and says where.</summary>
    public int Duplicate(IEnumerable<int> frames)
    {
        var chosen = Known(frames);
        var at = chosen.Count == 0 ? Frames.Count : chosen[^1] + 1;
        Frames.InsertRange(at, chosen.Select(i => Frames[i]).ToList());
        return at;
    }

    /// <summary>Changes frames, each on its own.</summary>
    public void Change(IEnumerable<int> frames, Func<SpriteFrame, SpriteFrame> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Known(frames).ForEach(i => Frames[i] = change(Frames[i]));
    }

    private List<int> Known(IEnumerable<int> frames) => [.. frames.Where(f => f >= 0 && f < Frames.Count).Distinct().Order()];

    /// <summary>A clip like this one of other frames, as its file's text: same sheet, speed and mode.</summary>
    public string Like(IEnumerable<int> cells)
    {
        var json = JObject.Parse(Serialize());
        ByFrame.ToList().ForEach(n => json.Remove(n));
        json["frames"] = new JArray(cells);
        return json.ToString();
    }

    /// <summary>Records one undo step if the clip changed since the last commit. Call when no edit is in progress.</summary>
    public void Commit()
    {
        var json = Serialize();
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
        Load(_committed);
    }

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

        try
        {
            Load(text);
        }
        catch (SerializationException)
        {
            return OutsideChange.Broken;
        }

        _undo.Add(_committed);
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

    public string Serialize()
    {
        static JToken Number(float value) => value == MathF.Floor(value) && MathF.Abs(value) < 1e7f ? new JValue((long)value) : new JValue(Math.Round(value, 4));
        static JArray Point(Vector2 at) => new(Number(at.X), Number(at.Y));
        var json = (JObject)_file.DeepClone();
        void Put(string name, JToken? value)
        {
            if (value is null)
            {
                json.Remove(name);
            }
            else
            {
                json[name] = value;
            }
        }

        JObject? Of(Func<SpriteFrame, JToken?> what)
        {
            var said = new JObject(Frames.Select((f, i) => (Value: what(f), At: i)).Where(f => f.Value is not null).Select(f => new JProperty(f.At.ToString(System.Globalization.CultureInfo.InvariantCulture), f.Value)));
            return said.Count > 0 ? said : null;
        }

        json["schemaVersion"] = SpriteAnimationClip.CurrentSchemaVersion;
        json["texture"] = Sheet.Texture == Guid.Empty ? null : new AssetRef(Sheet.Texture).ToString();
        (json["frameWidth"], json["frameHeight"], json["columns"]) = (Sheet.CellWidth, Sheet.CellHeight, Sheet.Columns);
        Put("margin", Sheet.Margin > 0 ? Sheet.Margin : null);
        Put("spacing", Sheet.Spacing > 0 ? Sheet.Spacing : null);
        (json["frames"], json["frameRate"]) = (new JArray(Frames.Select(f => f.Cell)), Number(FrameRate));
        json["loop"] = Mode is AnimationMode.Loop or AnimationMode.PingPong;
        Put("pingPong", Mode is AnimationMode.PingPong or AnimationMode.PingPongOnce ? true : null);
        Put("pivot", Pivot is { } pivot ? Point(pivot) : null);
        Put("durations", Of(f => f.Seconds is { } seconds ? Number(seconds) : null));
        Put("events", Of(f => f.Event.Length == 0 ? null : f.Value.Length == 0 ? f.Event : new JObject { ["name"] = f.Event, ["value"] = f.Value }));
        Put("pivots", Of(f => f.Pivot is { } own ? Point(own) : null));
        return json.ToString(Formatting.Indented);
    }

    private (string Json, SpriteAnimationClip? Clip, IReadOnlyList<string> Problems) Parsed()
    {
        var json = Serialize();
        if (_parsed is { } known && known.Json == json)
        {
            return known;
        }

        try
        {
            _parsed = (json, SpriteAnimationClip.Parse(json, Path.GetFileName(FullPath)), []);
        }
        catch (SerializationException ex)
        {
            _parsed = (json, null, [.. ex.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message).DefaultIfEmpty(ex.Message)]);
        }

        return _parsed.Value;
    }

    private void Load(string text)
    {
        JObject root;
        try
        {
            root = JObject.Parse(text);
        }
        catch (JsonException ex)
        {
            throw new SerializationException(Path.GetFileName(FullPath), ex.Message, [], ex);
        }

        static float? Number(JToken? token) => token?.Type is JTokenType.Integer or JTokenType.Float ? token.Value<float>() : null;
        static Vector2? Point(JToken? token) => token is JArray { Count: 2 } pair && Number(pair[0]) is { } x && Number(pair[1]) is { } y ? new Vector2(x, y) : null;
        int Whole(string name, int otherwise) => root[name] is { Type: JTokenType.Integer } token ? token.Value<int>() : otherwise;
        JToken? At(string name, int frame) => (root[name] as JObject)?[frame.ToString(System.Globalization.CultureInfo.InvariantCulture)];

        _file = root;
        Sheet = new SheetGrid(AssetRef.TryParse(root["texture"]?.Type == JTokenType.String ? (string?)root["texture"] : null, out var texture) ? texture.Guid : Guid.Empty,
            Whole("frameWidth", 16), Whole("frameHeight", 16), Whole("columns", 1), Whole("margin", 0), Whole("spacing", 0));
        FrameRate = Number(root["frameRate"]) ?? 10f;
        var (loop, back) = (root["loop"]?.Type != JTokenType.Boolean || (bool)root["loop"]!, root["pingPong"]?.Type == JTokenType.Boolean && (bool)root["pingPong"]!);
        Mode = loop ? back ? AnimationMode.PingPong : AnimationMode.Loop : back ? AnimationMode.PingPongOnce : AnimationMode.Once;
        Pivot = Point(root["pivot"]);
        Frames.Clear();
        foreach (var (cell, i) in (root["frames"] as JArray ?? []).Where(f => f.Type == JTokenType.Integer).Select((f, i) => ((int)f, i)))
        {
            var said = At("events", i);
            Frames.Add(new SpriteFrame(cell, Number(At("durations", i)), (string?)(said as JValue ?? said?["name"] as JValue) ?? "", ((said as JObject)?["value"] as JValue)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", Point(At("pivots", i))));
        }
    }
}

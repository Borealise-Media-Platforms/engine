// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Borealise.Engine.Mathematics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Serialization;

/// <summary>What a frame of an animation says when it shows: a name, and something with it when that is not enough ("hit", "2").</summary>
public readonly record struct AnimationEvent(string Name, string? Value = null)
{
    /// <summary><see cref="Value"/> as a number; 0 when it is none.</summary>
    public float Number => float.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0f;
}

/// <summary>
/// A sprite animation (<c>.brlsanim</c>): frames cut from a sprite sheet laid out as a grid, played one after the other.
/// Shared by the asset importer (validation, dependencies) and the runtime animator.
/// <code>
/// { "schemaVersion": 1, "texture": "asset:&lt;guid&gt;", "frameWidth": 16, "frameHeight": 16, "columns": 4,
///   "frames": [0, 1, 2, 3], "frameRate": 10, "loop": true, "pingPong": true,
///   "durations": { "3": 0.5 }, "events": { "1": "step", "3": { "name": "hit", "value": 2 } }, "pivots": { "3": [0.5, 0] } }
/// </code>
/// Frame <c>n</c> of the sheet is at column <c>n % columns</c>, row <c>n / columns</c>, counted from the image's top-left. The keys of
/// durations, events and pivots are places in <c>frames</c>, from 0. Everything after <c>loop</c> may be left out.
/// </summary>
public sealed class SpriteAnimationClip
{
    public const string Extension = ".brlsanim";
    public const int CurrentSchemaVersion = 1;
    private const string AssetPrefix = "asset:";
    private readonly int[] _order; // the frames of one round, there and back
    private readonly float[]? _ends; // when each of them is over; null when all take the same time

    private SpriteAnimationClip(Guid texture, int frameWidth, int frameHeight, int columns, int[] frames, float frameRate, bool loop, bool pingPong, IReadOnlyDictionary<int, float> durations)
    {
        (Texture, FrameWidth, FrameHeight, Columns, Frames) = (texture, frameWidth, frameHeight, columns, frames);
        (FrameRate, Loop, PingPong, Durations) = (frameRate, loop, pingPong, durations);
        var there = Enumerable.Range(0, frames.Length);
        _order = [.. pingPong ? there.Concat(there.Reverse().Skip(1).Take(loop ? frames.Length - 2 : frames.Length)) : there];
        if (durations.Count > 0)
        {
            var end = 0f;
            _ends = [.. _order.Select(f => end += DurationOf(f))];
        }
    }

    /// <summary>GUID of the sprite-sheet texture.</summary>
    public Guid Texture { get; }

    public int FrameWidth { get; }

    public int FrameHeight { get; }

    public int Columns { get; }

    /// <summary>Texels between the sheet's top-left edge and its first frame.</summary>
    public int Margin { get; private init; }

    /// <summary>Texels between neighbouring frames in the sheet, across and down.</summary>
    public int Spacing { get; private init; }

    /// <summary>Sheet indices in playback order (may repeat).</summary>
    public IReadOnlyList<int> Frames { get; }

    /// <summary>What happens when a frame of the clip (from 0) shows: <c>"events": { "2": "step" }</c>.</summary>
    public IReadOnlyDictionary<int, AnimationEvent> Events { get; private init; } = new Dictionary<int, AnimationEvent>();

    /// <summary>Seconds of the frames that do not take the time <see cref="FrameRate"/> gives.</summary>
    public IReadOnlyDictionary<int, float> Durations { get; }

    /// <summary>Pivots of single frames, (0, 0) bottom-left; the others have <see cref="Pivot"/>.</summary>
    public IReadOnlyDictionary<int, (float X, float Y)> Pivots { get; private init; } = new Dictionary<int, (float X, float Y)>();

    /// <summary>The pivot of all frames; null leaves the sprite its own.</summary>
    public (float X, float Y)? Pivot { get; private init; }

    /// <summary>Frames per second.</summary>
    public float FrameRate { get; }

    public bool Loop { get; }

    /// <summary>From the last frame it goes back to the first.</summary>
    public bool PingPong { get; }

    /// <summary>Seconds of one round.</summary>
    public float Duration => _ends is null ? _order.Length / FrameRate : _ends[^1];

    /// <summary>How many frames one round shows.</summary>
    public int Steps => _order.Length;

    /// <summary>Seconds a frame of the clip stays.</summary>
    public float DurationOf(int index) => Durations.TryGetValue(index, out var own) ? own : 1f / FrameRate;

    /// <summary>Texel rectangle of the <paramref name="index"/>-th frame of the clip.</summary>
    public Rect FrameRect(int index)
    {
        var sheetIndex = Frames[index];
        return new Rect(Margin + (sheetIndex % Columns * (FrameWidth + Spacing)), Margin + (sheetIndex / Columns * (FrameHeight + Spacing)), FrameWidth, FrameHeight);
    }

    /// <summary>Where a frame is held; null when the clip does not say.</summary>
    public (float X, float Y)? PivotOf(int index) => Pivots.TryGetValue(index, out var own) ? own : Pivot;

    /// <summary>Clip frame shown <paramref name="time"/> seconds after the start (clamped to the last frame when not looping).</summary>
    public int FrameAt(float time) => FrameOfStep(StepAt(time));

    /// <summary>How many frames have come before the one shown at a time, counted through the rounds.</summary>
    /// <param name="loop">Whether it starts again; null as the clip says.</param>
    public long StepAt(float time, bool? loop = null)
    {
        time = Math.Max(0f, time);
        long step;
        if (_ends is null)
        {
            step = (long)MathF.Floor(time * FrameRate);
        }
        else
        {
            var rounds = MathF.Floor(time / Duration);
            var at = Array.BinarySearch(_ends, time - (rounds * Duration));
            step = ((long)rounds * _order.Length) + Math.Min(at < 0 ? ~at : at + 1, _order.Length - 1);
        }

        return loop ?? Loop ? step : Math.Min(step, _order.Length - 1);
    }

    /// <summary>The clip frame a step (<see cref="StepAt"/>) shows.</summary>
    public int FrameOfStep(long step) => _order[(int)(step % _order.Length)];

    /// <exception cref="SerializationException">Malformed or invalid clip; <see cref="SerializationException.Diagnostics"/> lists every problem.</exception>
    public static SpriteAnimationClip Parse(string json, string sourceName)
    {
        var diagnostics = new List<SerializationDiagnostic>();
        void Error(string path, string message) => diagnostics.Add(new SerializationDiagnostic(DiagnosticSeverity.Error, path, message));

        JObject root;
        try
        {
            root = JObject.Parse(json);
            new JsonMigrationPipeline(CurrentSchemaVersion).Migrate(root, diagnostics);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new SerializationException(sourceName, ex.Message, diagnostics, ex);
        }

        var texture = Guid.Empty;
        if (root.Value<string>("texture") is not { } reference
            || !reference.StartsWith(AssetPrefix, StringComparison.Ordinal)
            || !Guid.TryParse(reference.AsSpan(AssetPrefix.Length), out texture))
        {
            Error("texture", $"Expected a texture reference \"{AssetPrefix}<guid>\".");
        }

        int Positive(string name, int fallback)
        {
            var value = root[name] is { Type: JTokenType.Integer } token ? token.Value<int>() : fallback;
            if (value <= 0)
            {
                Error(name, $"'{name}' must be a positive whole number.");
            }

            return value;
        }

        var width = Positive("frameWidth", 0);
        var height = Positive("frameHeight", 0);
        var columns = Positive("columns", 1);
        var rate = root["frameRate"] is { Type: JTokenType.Integer or JTokenType.Float } r ? r.Value<float>() : 10f;
        if (!(rate > 0f && rate <= 240f))
        {
            Error("frameRate", $"'frameRate' must be in (0, 240], got {rate.ToString(CultureInfo.InvariantCulture)}.");
        }

        var frames = new List<int>();
        if (root["frames"] is JArray list && list.Count > 0)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i] is { Type: JTokenType.Integer } frame && frame.Value<int>() >= 0)
                {
                    frames.Add(frame.Value<int>());
                }
                else
                {
                    Error($"frames[{i}]", "Frames are sheet indices: whole numbers >= 0.");
                }
            }
        }
        else
        {
            Error("frames", "'frames' must be a non-empty array of sheet indices.");
        }

        // Things said about single frames: { "<place in frames>": ... }.
        Dictionary<int, T> ByFrame<T>(string name, string expected, Func<JToken, T?> read)
            where T : struct
        {
            var found = new Dictionary<int, T>();
            foreach (var property in (root[name] as JObject ?? []).Properties())
            {
                if (int.TryParse(property.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var at) && at < frames.Count && read(property.Value) is { } value)
                {
                    found[at] = value;
                }
                else
                {
                    Error($"{name}.{property.Name}", expected);
                }
            }

            return found;
        }

        static float? Number(JToken? token) => token is { Type: JTokenType.Integer or JTokenType.Float } && float.IsFinite(token.Value<float>()) ? token.Value<float>() : null;
        static (float, float)? Point(JToken? token) => token is JArray { Count: 2 } pair && Number(pair[0]) is { } x && Number(pair[1]) is { } y ? (x, y) : null;
        int Texels(string name)
        {
            var value = root[name] is not { } token ? 0 : token.Type == JTokenType.Integer ? token.Value<int>() : -1;
            if (value < 0)
            {
                Error(name, $"'{name}' must be a whole number of texels, 0 or more.");
            }

            return value;
        }

        var events = ByFrame<AnimationEvent>("events", "An event is a frame of the clip, counted from 0, and a name or { \"name\", \"value\" }.", v => v switch
        {
            JValue { Type: JTokenType.String } name when (string?)name is { Length: > 0 } said => new AnimationEvent(said),
            JObject full when full["name"] is JValue { Type: JTokenType.String } name && (string?)name is { Length: > 0 } said
                && full["value"] is null or JValue => new AnimationEvent(said, (full["value"] as JValue)?.ToString(CultureInfo.InvariantCulture) is { Length: > 0 } value ? value : null),
            _ => null,
        });
        var durations = ByFrame<float>("durations", "A duration is a frame of the clip, counted from 0, and seconds: more than 0, at most 3600.", v => Number(v) is > 0f and <= 3600f and var seconds ? seconds : null);
        var pivots = ByFrame<(float X, float Y)>("pivots", "A pivot is a frame of the clip, counted from 0, and [x, y]: [0, 0] is the bottom left corner, [1, 1] the top right one.", v => Point(v));
        var pivot = Point(root["pivot"]);
        if (pivot is null && root["pivot"] is not null)
        {
            Error("pivot", "'pivot' is [x, y]: [0, 0] is the bottom left corner, [1, 1] the top right one.");
        }

        var (margin, spacing) = (Texels("margin"), Texels("spacing"));
        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            throw new SerializationException(sourceName, string.Join(" ", diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message)), diagnostics);
        }

        return new SpriteAnimationClip(texture, width, height, columns, [.. frames], rate, root.Value<bool?>("loop") ?? true, root.Value<bool?>("pingPong") ?? false, durations)
        {
            Margin = margin, Spacing = spacing, Events = events, Pivots = pivots, Pivot = pivot,
        };
    }
}

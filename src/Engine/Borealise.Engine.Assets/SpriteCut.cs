// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Borealise.Engine.Mathematics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Assets;

/// <summary>
/// One picture cut out of a texture, kept in the texture's import settings. References name it by its <see cref="Id"/>
/// (<c>asset:&lt;guid&gt;#sprite/7f3a</c>), so a new name breaks none.
/// </summary>
/// <param name="Rect">Its place, in pixels from the picture's top-left (an SVG's: in the document's units).</param>
/// <param name="Pivot">Where it is held: (0, 0) bottom-left, (0.5, 0.5) center.</param>
/// <param name="Border">The frame that keeps its size when the picture is stretched: left, top, right, bottom, in pixels.</param>
[JsonConverter(typeof(SpriteCutConverter))]
public sealed record SpriteCut(string Id, string Name, Rect Rect, Vector2 Pivot, Vector4 Border)
{
    /// <summary>The part of an asset reference before a cut's id.</summary>
    public const string SubAssetPrefix = "sprite/";

    /// <summary>What the .meta says of it that this engine does not know: written back as it was.</summary>
    public JObject? Unknown { get; init; }

    /// <summary>The part of an asset reference that names this cut.</summary>
    [JsonIgnore]
    public string SubAsset => SubAssetPrefix + Id;

    /// <summary>An id that none of <paramref name="taken"/> has.</summary>
    public static string NewId(IEnumerable<SpriteCut> taken)
    {
        var ids = taken.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        string id;
        do
        {
            id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..8];
        }
        while (ids.Contains(id));
        return id;
    }

    /// <summary>The cuts that can be read, and a word about each that cannot: one broken cut does not take the others with it.</summary>
    internal static JArray Readable(JToken value, ICollection<string> problems)
    {
        if (value is not JArray cuts)
        {
            problems.Add("Invalid texture setting 'sprites' reset to its default: expected a list.");
            return [];
        }

        var (readable, ids) = (new JArray(), new HashSet<string>(StringComparer.Ordinal));
        for (var i = 0; i < cuts.Count; i++)
        {
            try
            {
                var cut = SpriteCutConverter.Read(cuts[i]);
                if (ids.Add(cut.Id))
                {
                    readable.Add(cuts[i].DeepClone());
                }
                else
                {
                    problems.Add($"Cut {i} of 'sprites' left out: another one has the id '{cut.Id}'.");
                }
            }
            catch (JsonException ex)
            {
                problems.Add($"Cut {i} of 'sprites' left out: {ex.Message}");
            }
        }

        return readable;
    }
}

/// <summary>A cut in a .meta: <c>{ "id": "7f3a", "name": "walk_0", "rect": [0, 0, 16, 24], "pivot": [0.5, 0], "border": [0, 0, 0, 0] }</c>.</summary>
internal sealed class SpriteCutConverter : JsonConverter<SpriteCut>
{
    private static readonly string[] Known = ["id", "name", "rect", "pivot", "border"];

    public override void WriteJson(JsonWriter writer, SpriteCut? value, JsonSerializer serializer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is null)
        {
            writer.WriteNull();
            return;
        }

        var (rect, border) = (value.Rect, value.Border);
        var json = new JObject
        {
            ["id"] = value.Id,
            ["name"] = value.Name,
            ["rect"] = Numbers(rect.X, rect.Y, rect.Width, rect.Height),
            ["pivot"] = Numbers(value.Pivot.X, value.Pivot.Y),
            ["border"] = Numbers(border.X, border.Y, border.Z, border.W),
        };
        foreach (var property in value.Unknown?.Properties() ?? [])
        {
            json[property.Name] = property.Value.DeepClone();
        }

        json.WriteTo(writer);
    }

    public override SpriteCut ReadJson(JsonReader reader, Type objectType, SpriteCut? existingValue, bool hasExistingValue, JsonSerializer serializer) => Read(JToken.Load(reader));

    /// <exception cref="JsonException">It has no id, or no place.</exception>
    public static SpriteCut Read(JToken token)
    {
        if (token is not JObject json || json["id"] is not { Type: JTokenType.String } id || string.IsNullOrWhiteSpace((string)id!) || ((string)id!).Contains('#', StringComparison.Ordinal))
        {
            throw new JsonSerializationException("Expected an object with an \"id\".");
        }

        var rect = Numbers(json, "rect", 4) ?? throw new JsonSerializationException("Expected a \"rect\": [x, y, width, height].");
        if (rect[2] <= 0f || rect[3] <= 0f)
        {
            throw new JsonSerializationException("Its \"rect\" has no size.");
        }

        var pivot = Numbers(json, "pivot", 2) ?? [0.5f, 0.5f];
        var border = Numbers(json, "border", 4) ?? [0f, 0f, 0f, 0f];
        var unknown = new JObject(json.Properties().Where(p => !Known.Contains(p.Name)));
        return new SpriteCut((string)id!, json["name"] is { Type: JTokenType.String } name ? (string)name! : (string)id!, new Rect(rect[0], rect[1], rect[2], rect[3]),
            new Vector2(pivot[0], pivot[1]), new Vector4(Math.Max(0f, border[0]), Math.Max(0f, border[1]), Math.Max(0f, border[2]), Math.Max(0f, border[3])))
        {
            Unknown = unknown.Count > 0 ? unknown : null,
        };
    }

    /// <summary>Whole numbers stay whole: a .meta is read by people too.</summary>
    private static JArray Numbers(params float[] values) => new(values.Select(v => v == MathF.Truncate(v) && MathF.Abs(v) < 1e6f ? new JValue((long)v) : new JValue(v)));

    private static float[]? Numbers(JObject json, string name, int count)
    {
        if (json[name] is null or { Type: JTokenType.Null })
        {
            return null;
        }

        var values = json[name] is JArray array && array.Count == count && array.All(v => v.Type is JTokenType.Integer or JTokenType.Float) ? array.Select(v => (float)v).ToArray() : null;
        return values is not null && values.All(float.IsFinite) ? values : throw new JsonSerializationException($"Expected {count} numbers in \"{name}\".");
    }
}

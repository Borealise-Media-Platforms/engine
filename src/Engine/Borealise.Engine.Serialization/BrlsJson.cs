// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Borealise.Engine.Serialization.Converters;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace Borealise.Engine.Serialization;

/// <summary>
/// Canonical Json.NET configuration for every engine file (projects, scenes, assets, missions).
/// Polymorphic type names are never read from data: <see cref="TypeNameHandling.None"/> plus
/// <see cref="MetadataPropertyHandling.Ignore"/> means a "$type" property is treated as an
/// unknown member and rejected. Polymorphism goes through explicit registries instead.
/// </summary>
public static class BrlsJson
{
    public static JsonSerializerSettings CreateSettings()
    {
        var settings = new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Error,
            DateParseHandling = DateParseHandling.None,
            FloatParseHandling = FloatParseHandling.Double,
            Culture = CultureInfo.InvariantCulture,
            Formatting = Formatting.Indented,
            MaxDepth = 64,
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
        };

        foreach (var converter in CreateConverters())
        {
            settings.Converters.Add(converter);
        }

        return settings;
    }

    public static JsonSerializer CreateSerializer() => JsonSerializer.Create(CreateSettings());

    public static IReadOnlyList<JsonConverter> CreateConverters() =>
    [
        new Vector2Converter(),
        new Vector3Converter(),
        new Vector4Converter(),
        new QuaternionConverter(),
        new ColorConverter(),
        new RectConverter(),
        new BoundsConverter(),
        new Matrix4x4Converter(),
        new StringEnumConverter(new CamelCaseNamingStrategy(), allowIntegerValues: false),
    ];

    public static string Serialize<T>(T value)
    {
        using var text = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        CreateSerializer().Serialize(text, value, typeof(T));
        return text.ToString();
    }

    /// <summary>
    /// The indented text of a file that people keep in version control: lines end the same on every system, so saving on
    /// another one does not show the whole file as changed.
    /// </summary>
    public static string ToText(JToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        using var text = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using var writer = new JsonTextWriter(text) { Formatting = Formatting.Indented };
        token.WriteTo(writer);
        return text.ToString();
    }

    /// <summary>Reads an object to write it back later: texts that look like dates stay the texts they are.</summary>
    /// <exception cref="JsonException">The text is not one JSON object.</exception>
    public static JObject Parse(string json)
    {
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
        var result = JObject.Load(reader);
        while (reader.Read())
        {
            // Anything after the object is an error, which the reader reports.
        }

        return result;
    }

    /// <exception cref="JsonException">The text is malformed or does not match <typeparamref name="T"/>.</exception>
    public static T Deserialize<T>(string json) =>
        JsonConvert.DeserializeObject<T>(json, CreateSettings())
        ?? throw new JsonSerializationException($"JSON 'null' is not a valid {typeof(T).Name}.");
}

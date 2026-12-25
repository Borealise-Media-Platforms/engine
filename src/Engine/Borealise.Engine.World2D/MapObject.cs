// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;

namespace Borealise.Engine;

/// <summary>A property somebody gave a thing in a map editor.</summary>
public readonly record struct MapProperty(string Name, string Value);

/// <summary>
/// What a map editor (Tiled, LDtk) says about a thing that came from it: its type, its size and its properties. Game code finds things
/// by type and reads what the level's author wrote: <c>GetComponent&lt;MapObject&gt;().Number("speed", 3)</c>.
/// </summary>
[ComponentId("Borealise.Engine.MapObject")]
public sealed class MapObject : Component
{
    /// <summary>The type (class) in the map editor.</summary>
    [SerializeField]
    public string Type { get; set; } = "";

    /// <summary>Width and height in units; the object stands in the middle of it. Zero for a point.</summary>
    [SerializeField]
    public Vector2 Size { get; set; }

    /// <summary>The corners of a polygon or of a path, from the object's position.</summary>
    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<Vector2> Points { get; set; } = [];

    [SerializeField]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public List<MapProperty> Properties { get; set; } = [];

    /// <summary>A property as it was written, or null. Names are not case sensitive.</summary>
    public string? Text(string name) => Properties.Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Select(p => p.Value).FirstOrDefault();

    public float Number(string name, float otherwise = 0f) => float.TryParse(Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : otherwise;

    /// <summary>Whether a property is there and says true.</summary>
    public bool Is(string name) => string.Equals(Text(name), "true", StringComparison.OrdinalIgnoreCase);
}

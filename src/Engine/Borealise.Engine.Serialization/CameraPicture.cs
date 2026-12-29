// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Serialization;

/// <summary>
/// A picture that a camera draws while the game runs (<c>.brlsview</c>): a sprite, an image of the interface or a material shows it
/// like any other texture. A map in a corner, a monitor, a mirror, a second player's view.
/// </summary>
public sealed class CameraPicture
{
    public const string Extension = ".brlsview";

    /// <summary>The largest side a picture can have.</summary>
    public const int Largest = 4096;

    /// <summary>In pixels.</summary>
    public int Width { get; set; } = 256;

    public int Height { get; set; } = 256;

    /// <summary>Soft when it is shown larger or smaller; off keeps hard pixels.</summary>
    public bool Smooth { get; set; } = true;

    /// <exception cref="SerializationException">It is not JSON, or the size cannot be.</exception>
    public static CameraPicture Parse(string json, string source)
    {
        CameraPicture? picture;
        try
        {
            picture = JsonConvert.DeserializeObject<CameraPicture>(json, new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
        }
        catch (JsonException ex)
        {
            throw new SerializationException(source, ex.Message, [], ex);
        }

        return picture is { Width: >= 1 and <= Largest, Height: >= 1 and <= Largest } ? picture
            : throw new SerializationException(source, $"the width and height of a camera picture are from 1 to {Largest} pixels.", []);
    }

    public string ToJson() => BrlsJson.ToText(new JObject { ["width"] = Width, ["height"] = Height, ["smooth"] = Smooth }) + "\n";
}

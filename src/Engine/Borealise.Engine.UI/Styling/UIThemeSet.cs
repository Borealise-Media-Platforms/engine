// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Reactivity;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.UI;

/// <summary>The colors and shapes of one look of a game's screens, as the editor's Theme panel sets them.</summary>
public sealed record UIThemeColors
{
    public string Name { get; init; } = "Dark";

    public Color Text { get; init; } = new(0.92f, 0.93f, 0.95f, 1f);

    /// <summary>Text of what cannot be pressed, and scroll bars.</summary>
    public Color Muted { get; init; } = new(0.55f, 0.57f, 0.62f, 1f);

    /// <summary>Bars, sliders, what has the keyboard, and important buttons.</summary>
    public Color Accent { get; init; } = new(0.27f, 0.55f, 1f, 1f);

    /// <summary>Buttons, and the empty part of bars. Under the pointer they get a little lighter, or darker in a light theme.</summary>
    public Color Button { get; init; } = new(0.18f, 0.19f, 0.22f, 1f);

    /// <summary>Windows and what is behind counters.</summary>
    public Color Window { get; init; } = new(0.10f, 0.11f, 0.13f, 0.96f);

    /// <summary>Where the player types, and opened lists.</summary>
    public Color Field { get; init; } = new(0.07f, 0.075f, 0.09f, 1f);

    public Color Border { get; init; } = new(0.30f, 0.32f, 0.36f, 1f);

    /// <summary>Over the game, behind a pause menu.</summary>
    public Color Shade { get; init; } = new(0f, 0f, 0f, 0.6f);

    public float BorderWidth { get; init; } = 1f;

    /// <summary>Round corners of buttons; windows are a little rounder.</summary>
    public float Rounding { get; init; } = 6f;

    public float TextSize { get; init; } = 18f;

    /// <summary>None for the engine's own.</summary>
    public AssetRef Font { get; init; }

    /// <summary>Looks to begin with.</summary>
    public static IReadOnlyList<UIThemeColors> Ready { get; } =
    [
        new(),
        new()
        {
            Name = "Light", Text = Hex("1A1C21"), Muted = Hex("6B707A"), Accent = Hex("216EF2"), Button = Hex("E6E8ED"), Window = Hex("F7F7FAFA"),
            Field = Hex("FFFFFF"), Border = Hex("B3B8C2"), Shade = Hex("FFFFFF99"),
        },
        new()
        {
            Name = "Forest", Text = Hex("F1F5E8"), Muted = Hex("9BAA8C"), Accent = Hex("8BC34A"), Button = Hex("2F4A33"), Window = Hex("1B2A1EF5"),
            Field = Hex("131E16"), Border = Hex("4F6F50"), Shade = Hex("08120A99"), Rounding = 10f,
        },
        new()
        {
            Name = "Candy", Text = Hex("4A2140"), Muted = Hex("9C6F90"), Accent = Hex("D6336C"), Button = Hex("FFD6E7"), Window = Hex("FFF0F6FA"),
            Field = Hex("FFFFFF"), Border = Hex("F0A3C4"), Shade = Hex("FFE3EF99"), BorderWidth = 2f, Rounding = 18f,
        },
        new()
        {
            Name = "Arcade", Text = Hex("F5F3FF"), Muted = Hex("8F86B8"), Accent = Hex("00E5FF"), Button = Hex("2A1B5E"), Window = Hex("120A33F5"),
            Field = Hex("0A0520"), Border = Hex("FF2FD0"), Shade = Hex("05021499"), BorderWidth = 2f, Rounding = 0f,
        },
    ];

    private static Color Hex(string text) => Color.TryParseHex(text, out var color) ? color : throw new ArgumentException(text);
}

/// <summary>
/// The looks a game has for its <see cref="UIDocument"/> screens: the asset <c>UIThemes.json</c>, made in the editor. One is shown on all of
/// them at once; the player's choice is kept with <see cref="Save"/>. Without the file the screens have <see cref="UITheme.Dark"/>.
/// </summary>
public sealed class UIThemeSet
{
    public const string FileName = "UIThemes.json";

    private const string Saved = "ui.theme";
    private readonly Signal<UIThemeColors?> _current = Signal.Create<UIThemeColors?>(null);

    private List<UIThemeColors> _themes = [];

    public IReadOnlyList<string> Names => [.. _themes.Select(t => t.Name)];

    /// <summary>The one that shows; null in a game without themes. Read in a binding it is followed.</summary>
    public UIThemeColors? Current => _current.Value;

    /// <summary>Takes the looks of a file's text: the player's choice shows, else the first.</summary>
    /// <exception cref="SerializationException">The text is no list of themes.</exception>
    public void Load(string json, string source = FileName)
    {
        _themes = [.. Read(json, source)];
        var chosen = Save.Get(Saved, "");
        _current.Value = _themes.Find(t => t.Name == chosen) ?? _themes.FirstOrDefault();
    }

    /// <summary>Shows a look on every screen and remembers it; false when the game has none of that name.</summary>
    public bool Use(string name)
    {
        if (_themes.Find(t => t.Name == name) is not { } theme)
        {
            return false;
        }

        _current.Value = theme;
        Save.Set(Saved, name);
        return true;
    }

    /// <summary>The next look, after the last the first.</summary>
    public void Next()
    {
        if (_themes.Count > 0)
        {
            Use(_themes[(_themes.FindIndex(t => t.Name == _current.Peek()?.Name) + 1) % _themes.Count].Name);
        }
    }

    /// <summary>The looks in a file's text. What an entry does not say is as in <see cref="UIThemeColors"/>.</summary>
    /// <exception cref="SerializationException">The text is no list of themes.</exception>
    public static IReadOnlyList<UIThemeColors> Read(string json, string source = FileName)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            if (JToken.Parse(json) is not JObject root || root["themes"] is not JArray themes)
            {
                throw new SerializationException(source, "Expected { \"themes\": [ ... ] }.", []);
            }

            return [.. themes.OfType<JObject>().Select((t, i) => One(t, i, source)).DistinctBy(t => t.Name)];
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidCastException or OverflowException)
        {
            throw new SerializationException(source, ex.Message, [], ex);
        }
    }

    public static string Write(IEnumerable<UIThemeColors> themes)
    {
        ArgumentNullException.ThrowIfNull(themes);
        return new JObject
        {
            ["themes"] = new JArray(themes.Select(t => new JObject
            {
                ["name"] = t.Name, ["text"] = t.Text.ToHex(), ["muted"] = t.Muted.ToHex(), ["accent"] = t.Accent.ToHex(), ["button"] = t.Button.ToHex(),
                ["window"] = t.Window.ToHex(), ["field"] = t.Field.ToHex(), ["border"] = t.Border.ToHex(), ["shade"] = t.Shade.ToHex(),
                ["borderWidth"] = t.BorderWidth, ["rounding"] = t.Rounding, ["textSize"] = t.TextSize, ["font"] = t.Font.IsNone ? null : t.Font.ToString(),
            })),
        }.ToString(Formatting.Indented) + "\n";
    }

    private static UIThemeColors One(JObject t, int index, string source)
    {
        var plain = new UIThemeColors();
        Color Of(string key, Color otherwise) => (string?)t[key] is not { } text ? otherwise
            : Color.TryParseHex(text, out var color) ? color : throw new SerializationException(source, $"themes[{index}].{key}: '{text}' is no color such as #1E90FF.", []);
        float Number(string key, float otherwise, float from, float to) => (float?)t[key] is { } number && float.IsFinite(number) ? Math.Clamp(number, from, to) : otherwise;
        return new UIThemeColors
        {
            Name = (string?)t["name"] is { Length: > 0 } name ? name : $"Theme {index + 1}",
            Text = Of("text", plain.Text), Muted = Of("muted", plain.Muted), Accent = Of("accent", plain.Accent), Button = Of("button", plain.Button),
            Window = Of("window", plain.Window), Field = Of("field", plain.Field), Border = Of("border", plain.Border), Shade = Of("shade", plain.Shade),
            BorderWidth = Number("borderWidth", plain.BorderWidth, 0f, 20f), Rounding = Number("rounding", plain.Rounding, 0f, 100f), TextSize = Number("textSize", plain.TextSize, 4f, 200f),
            Font = (string?)t["font"] is { Length: > 0 } font && Guid.TryParse(font.Replace(AssetRef.Prefix, "", StringComparison.Ordinal), out var guid) ? new AssetRef(guid) : AssetRef.None,
        };
    }
}

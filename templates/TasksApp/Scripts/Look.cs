using Borealise.Engine;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Reactivity;
using Borealise.Engine.UI;

namespace {{Identifier}};

/// <summary>The theme and the colour the user chose, kept between runs. Everything drawn with the design follows at once.</summary>
public sealed class Look
{
    /// <summary>For the dark theme, for the light one, and the text on each.</summary>
    public static readonly (string Name, Color Dark, Color Light)[] Colors =
    [
        ("Violet", DesignTokens.Hex(0xC077CE), DesignTokens.Hex(0x8B3FA0)),
        ("Blue", DesignTokens.Hex(0x6FB1F0), DesignTokens.Hex(0x2563B8)),
        ("Green", DesignTokens.Hex(0x6FD39B), DesignTokens.Hex(0x1B7F4B)),
        ("Orange", DesignTokens.Hex(0xF5A65B), DesignTokens.Hex(0xA8500A)),
    ];

    public Signal<bool> Light { get; } = Signal.Create(Save.Get("light", false));

    public Signal<int> Color { get; } = Signal.Create(Math.Clamp(Save.Get("color", 0), 0, Colors.Length - 1));

    /// <summary>Call it inside Mount or an Effect: it follows both signals.</summary>
    public void Apply()
    {
        var (light, color) = (Light.Value, Color.Value);
        var accent = light ? Colors[color].Light : Colors[color].Dark;
        Color Soft(float alpha) => new(accent.R, accent.G, accent.B, alpha);
        Design.Current.Value = (light ? DesignTokens.Light() : DesignTokens.Midnight()) with
        {
            Accent = accent, AccentHover = Soft(0.88f), AccentPressed = Soft(0.76f), AccentSoft = Soft(0.16f), AccentLine = Soft(0.45f),
        };
        Save.Set("light", light);
        Save.Set("color", color);
    }
}

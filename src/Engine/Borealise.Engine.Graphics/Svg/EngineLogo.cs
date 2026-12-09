// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Graphics.Svg;

/// <summary>
/// The Borealise.Engine logo (docs/images/brlsengine-logo.svg, embedded in this assembly): the fox on its rounded violet
/// tile and "Borealise Engine" in white, 826 x 160 SVG units, for splash branding, the Project Hub and the like; and the
/// tile alone (docs/images/brlsengine-icon.svg), the window and executable icon of games that set none. The rasterizer
/// draws the tile's gradient in its first color; the PNGs beside the SVGs are the full renders, for documents.
/// </summary>
public static class EngineLogo
{
    private const string Resource = "Borealise.Engine.Graphics.brlsengine-logo.svg";
    private const string IconResource = "Borealise.Engine.Graphics.brlsengine-icon.svg";

    /// <summary>The SVG document.</summary>
    public static byte[] Svg() => Read(Resource);

    /// <summary>The engine's square icon, <paramref name="size"/> pixels on a side.</summary>
    public static Image Icon(int size = 256) => SvgRasterizer.Render(Read(IconResource), "brlsengine-icon.svg", size / 256f).Image;

    private static byte[] Read(string resource)
    {
        using var stream = typeof(EngineLogo).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"The engine logo resource '{resource}' is missing from the build.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The logo <paramref name="width"/> pixels wide (height by the aspect ratio), in its colors or multiplied by <paramref name="color"/>.</summary>
    public static Image Render(int width, Mathematics.Color? color = null) =>
        SvgRasterizer.Render(Svg(), "brlsengine-logo.svg", width / 826f, color).Image;
}

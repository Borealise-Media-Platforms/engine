// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

namespace Borealise.Engine.Graphics.Svg;

/// <summary>
/// The Borealise.Engine wordmark (docs/images/mnvtengine-logo.svg, embedded in this assembly): white artwork, 711 x 172 SVG
/// units, for splash branding, the Project Hub and the like; and the engine's square icon (the M on a dark tile,
/// docs/images/mnvtengine-icon.svg), the window and executable icon of games that set none.
/// </summary>
public static class EngineLogo
{
    private const string Resource = "Borealise.Engine.Graphics.mnvtengine-logo.svg";
    private const string IconResource = "Borealise.Engine.Graphics.mnvtengine-icon.svg";

    /// <summary>The SVG document.</summary>
    public static byte[] Svg() => Read(Resource);

    /// <summary>The engine's square icon, <paramref name="size"/> pixels on a side.</summary>
    public static Image Icon(int size = 256) => SvgRasterizer.Render(Read(IconResource), "mnvtengine-icon.svg", size / 256f).Image;

    private static byte[] Read(string resource)
    {
        using var stream = typeof(EngineLogo).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"The engine logo resource '{resource}' is missing from the build.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The wordmark <paramref name="width"/> pixels wide (height by the aspect ratio), white or in <paramref name="color"/>.</summary>
    public static Image Render(int width, Mathematics.Color? color = null) =>
        SvgRasterizer.Render(Svg(), "mnvtengine-logo.svg", width / 711f, color).Image;
}

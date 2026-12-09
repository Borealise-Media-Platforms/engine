// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Graphics.Svg;

namespace Borealise.Engine.CrashReporting.Tests;

/// <summary>
/// The crash window's logo is the engine logo with dark lettering (docs/images/brlsengine-logo-dark.svg), embedded as a PNG
/// because the crash handler loads no engine code. Set <c>BRLS_UPDATE_LOGO=1</c> to regenerate it after the logo changes.
/// </summary>
public sealed class CrashLogoTests
{
    public const float Scale = 0.3f; // about as wide as the wordmark before it (249 px)

    [Fact]
    public void TheEmbeddedWordmark_IsTheEngineLogo()
    {
        var svg = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "brlsengine-logo-dark.svg"));
        var expected = SvgRasterizer.Render(svg, "brlsengine-logo-dark.svg", Scale).Image;
        if (Environment.GetEnvironmentVariable("BRLS_UPDATE_LOGO") == "1")
        {
            var target = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Engine", "Borealise.Engine.CrashHandler", "Resources", "logo-dark.png"));
            using var file = File.Create(target);
            new StbImageWriteSharp.ImageWriter().WritePng(expected.Pixels, expected.Width, expected.Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, file);
            return;
        }

        using var stream = typeof(CrashHandler).Assembly.GetManifestResourceStream("Borealise.Engine.CrashReporting.logo-dark.png");
        Assert.NotNull(stream);
        var embedded = StbImageSharp.ImageResult.FromStream(stream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        Assert.Equal((expected.Width, expected.Height), (embedded.Width, embedded.Height));
        Assert.Equal(expected.Pixels, embedded.Data); // regenerate with BRLS_UPDATE_LOGO=1 if the logo or the rasterizer changed
    }
}

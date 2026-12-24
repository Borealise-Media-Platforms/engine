// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Graphics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build.Tests;

public sealed class AndroidIconTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-android-icon-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void APng_ReadsBackAsItWas()
    {
        var pixels = new byte[5 * 3 * 4];
        new Random(1).NextBytes(pixels);
        var read = Image.Decode(PngFile.Encode(new Image(5, 3, pixels)));
        Assert.Equal((5, 3), (read.Width, read.Height));
        Assert.Equal(pixels, read.Pixels);
    }

    [Fact]
    public void TheIcon_IsInsideTheShownPart_WithItsOwnBackground_AndAShapeForTheNotification()
    {
        List<BuildDiagnostic> diagnostics = [];
        var folder = AndroidIcon.Write(new GameProject(), Path.Combine(_root, "res"), diagnostics);

        Assert.Empty(diagnostics);
        var front = Image.Load(Path.Combine(folder, "mipmap-xxxhdpi", "ic_launcher_foreground.png"));
        Assert.Equal((432, 432), (front.Width, front.Height));
        Assert.Equal(0, Alpha(front, 40, 216)); // outside the part launchers show
        Assert.Equal(255, Alpha(front, 216, 216));
        var small = Image.Load(Path.Combine(folder, "drawable-xxxhdpi", "ic_notification.png"));
        Assert.Contains(Enumerable.Range(0, 96 * 96), i => small.Pixels[(i * 4) + 3] > 200);
        Assert.Contains(Enumerable.Range(0, 96 * 96), i => small.Pixels[(i * 4) + 3] == 0);
        Assert.Contains("ic_launcher_monochrome", File.ReadAllText(Path.Combine(folder, "mipmap-anydpi-v26", "ic_launcher.xml")), StringComparison.Ordinal);
    }

    [Fact]
    public void ASilhouette_IsTheMark_NotItsBackground()
    {
        var icon = new Image(2, 1, [10, 20, 30, 255, 210, 220, 230, 255]);
        var mark = AndroidIcon.Silhouette(icon, AndroidIcon.Background(icon));
        Assert.Equal(new byte[] { 255, 255, 255, 0, 255, 255, 255, 255 }, mark.Pixels);
    }

    private static byte Alpha(Image image, int x, int y) => image.Pixels[(((y * image.Width) + x) * 4) + 3];
}

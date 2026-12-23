// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Globalization;
using Borealise.Engine.Graphics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// The launcher icon of an Android build, made from the project's window icon as <see cref="ExecutableIcon"/> does for
/// Windows. Android cuts it to the phone's own shape (circle, squircle), so it is an adaptive icon: the image inside the
/// part every shape shows, on its own background colour. Themed icons and the notification take only a shape
/// (<see cref="Silhouette"/>): a whole icon would be a plain square there.
/// </summary>
public static class AndroidIcon
{
    private const int Canvas = 432; // 108 dp at the largest density; Android scales it down
    private const int Shown = 252; // shapes are cut from the middle 288 (72 dp): a round one would touch a mark that fills them
    private const int Small = 96; // 24 dp, a notification's icon

    /// <summary>Writes an Android resource folder and returns its path.</summary>
    public static string Write(GameProject project, string directory, List<BuildDiagnostic> diagnostics)
    {
        var icon = ExecutableIcon.Load(project, diagnostics);
        var background = Background(icon);
        var mark = Silhouette(icon, background);
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        Png(Path.Combine(directory, "mipmap-xxxhdpi", "ic_launcher_foreground.png"), Centred(icon, Canvas, Shown));
        Png(Path.Combine(directory, "mipmap-xxxhdpi", "ic_launcher_monochrome.png"), Centred(mark, Canvas, Shown));
        Png(Path.Combine(directory, "drawable-xxxhdpi", "ic_notification.png"), Centred(Cropped(mark), Small, Small - 8));
        Text(Path.Combine(directory, "values", "ic_launcher_background.xml"),
            string.Create(CultureInfo.InvariantCulture, $"<resources><color name=\"ic_launcher_background\">#{background.R:X2}{background.G:X2}{background.B:X2}</color></resources>"));
        Text(Path.Combine(directory, "mipmap-anydpi-v26", "ic_launcher.xml"), """
            <adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
              <background android:drawable="@color/ic_launcher_background" />
              <foreground android:drawable="@mipmap/ic_launcher_foreground" />
              <monochrome android:drawable="@mipmap/ic_launcher_monochrome" />
            </adaptive-icon>
            """);
        return directory;
    }

    /// <summary>The colour of the icon's corner, black where that is see-through.</summary>
    public static (byte R, byte G, byte B) Background(Image icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        return icon.Pixels[3] < 128 ? ((byte)0, (byte)0, (byte)0) : (icon.Pixels[0], icon.Pixels[1], icon.Pixels[2]);
    }

    /// <summary>White where the icon differs from its background, as opaque as it differs.</summary>
    public static Image Silhouette(Image icon, (byte R, byte G, byte B) background)
    {
        ArgumentNullException.ThrowIfNull(icon);
        var pixels = new byte[icon.Pixels.Length];
        var strongest = 1;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var differs = Math.Max(Math.Abs(icon.Pixels[i] - background.R), Math.Max(Math.Abs(icon.Pixels[i + 1] - background.G), Math.Abs(icon.Pixels[i + 2] - background.B)));
            pixels[i + 3] = (byte)(differs * icon.Pixels[i + 3] / 255);
            strongest = Math.Max(strongest, pixels[i + 3]);
        }

        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (255, 255, 255, (byte)(pixels[i + 3] * 255 / strongest));
        }

        return new Image(icon.Width, icon.Height, pixels);
    }

    /// <summary>The image without its empty edges.</summary>
    private static Image Cropped(Image image)
    {
        int left = image.Width, top = image.Height, right = -1, bottom = -1;
        for (var i = 0; i < image.Width * image.Height; i++)
        {
            if (image.Pixels[(i * 4) + 3] > 16)
            {
                var (x, y) = (i % image.Width, i / image.Width);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
            }
        }

        if (right < 0)
        {
            return image;
        }

        var (w, h) = (right - left + 1, bottom - top + 1);
        var pixels = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            image.Pixels.AsSpan((((top + y) * image.Width) + left) * 4, w * 4).CopyTo(pixels.AsSpan(y * w * 4));
        }

        return new Image(w, h, pixels);
    }

    /// <summary>The image, <paramref name="longest"/> pixels on its longer side, in the middle of a see-through square.</summary>
    private static Image Centred(Image image, int canvas, int longest)
    {
        var scale = longest / (float)Math.Max(image.Width, image.Height);
        var (w, h) = (Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        var pixels = new byte[canvas * canvas * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                Sample(image, x / scale, y / scale, 1 / scale, pixels.AsSpan(((((canvas - h) / 2) + y) * canvas * 4) + ((((canvas - w) / 2) + x) * 4), 4));
            }
        }

        return new Image(canvas, canvas, pixels);
    }

    /// <summary>The average of the square at (<paramref name="x"/>, <paramref name="y"/>), colours weighed by their opacity.</summary>
    private static void Sample(Image image, float x, float y, float size, Span<byte> to)
    {
        float r = 0, g = 0, b = 0, a = 0, area = 0;
        for (var sy = (int)y; sy < Math.Min(image.Height, y + size); sy++)
        {
            for (var sx = (int)x; sx < Math.Min(image.Width, x + size); sx++)
            {
                var part = (Math.Min(sx + 1, x + size) - Math.Max(sx, x)) * (Math.Min(sy + 1, y + size) - Math.Max(sy, y));
                var i = ((sy * image.Width) + sx) * 4;
                var alpha = image.Pixels[i + 3] * part;
                (r, g, b, a, area) = (r + (image.Pixels[i] * alpha), g + (image.Pixels[i + 1] * alpha), b + (image.Pixels[i + 2] * alpha), a + alpha, area + part);
            }
        }

        if (a > 0)
        {
            (to[0], to[1], to[2], to[3]) = ((byte)MathF.Round(r / a), (byte)MathF.Round(g / a), (byte)MathF.Round(b / a), (byte)MathF.Round(a / area));
        }
    }

    private static void Png(string path, Image image)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, PngFile.Encode(image));
    }

    private static void Text(string path, string xml)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + xml);
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Svg;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Build;

/// <summary>
/// The Windows icon of a game's executable (<c>ApplicationIcon</c>, through BrlsIcon): the project's window icon, or the
/// engine's icon when it sets none or it cannot be read, so an exported game never shows the generic program icon.
/// </summary>
public static class ExecutableIcon
{
    private const int MaxSize = 256; // the largest size an .ico entry holds

    /// <summary>Writes <c>&lt;directory&gt;/game.ico</c> and returns its path, with a warning when the project's icon could not be used.</summary>
    public static string Write(GameProject project, string directory, List<BuildDiagnostic> diagnostics)
    {
        var image = Load(project, diagnostics);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "game.ico");
        File.WriteAllBytes(path, Encode(image));
        return path;
    }

    /// <summary>The project's window icon, or the engine's with a warning when it cannot be read.</summary>
    internal static Image Load(GameProject project, List<BuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(diagnostics);
        var image = EngineLogo.Icon(MaxSize);
        if (project.Window.Icon is { Length: > 0 } icon)
        {
            try
            {
                image = Image.Load(project.ResolveAsset(icon));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
            {
                diagnostics.Add(BuildDiagnostic.Warning("BRLB410", $"The window icon '{icon}' could not be read ({ex.Message}); the executable gets the engine's icon.", icon));
            }
        }

        return image;
    }

    /// <summary>An .ico file with the image at the standard sizes up to 256 pixels, as 32-bit bitmaps (alpha kept).</summary>
    public static byte[] Encode(Image image)
    {
        var entries = RuntimeWindow.IconsFrom(image).Where(i => i.Width <= MaxSize && i.Height <= MaxSize).OrderByDescending(i => i.Width).ToList();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)1); // icon
        writer.Write((ushort)entries.Count);
        var offset = 6 + (16 * entries.Count);
        var bitmaps = entries.Select(Bitmap).ToList();
        for (var i = 0; i < entries.Count; i++)
        {
            writer.Write((byte)(entries[i].Width % MaxSize)); // 0 means 256
            writer.Write((byte)(entries[i].Height % MaxSize));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(bitmaps[i].Length);
            writer.Write(offset);
            offset += bitmaps[i].Length;
        }

        bitmaps.ForEach(writer.Write);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>One entry: a BITMAPINFOHEADER, BGRA rows from the bottom up, and an empty AND mask (alpha does the masking).</summary>
    private static byte[] Bitmap(WindowIcon icon)
    {
        var (w, h) = (icon.Width, icon.Height);
        var maskStride = ((w + 31) / 32) * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(40);
        writer.Write(w);
        writer.Write(h * 2); // colour rows and mask rows
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write((w * h * 4) + (maskStride * h));
        writer.Write(0L);
        writer.Write(0L);
        for (var y = h - 1; y >= 0; y--)
        {
            for (var x = 0; x < w; x++)
            {
                var p = ((y * w) + x) * 4;
                writer.Write(icon.Rgba[p + 2]);
                writer.Write(icon.Rgba[p + 1]);
                writer.Write(icon.Rgba[p]);
                writer.Write(icon.Rgba[p + 3]);
            }
        }

        writer.Write(new byte[maskStride * h]);
        writer.Flush();
        return stream.ToArray();
    }
}

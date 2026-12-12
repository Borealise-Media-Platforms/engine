// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-12.

using Borealise.Engine.Core.Logging;

namespace Borealise.Engine.Graphics.Text;

/// <summary>
/// The last fallback of every font: the operating system's own fonts for scripts no shipped font covers (Chinese,
/// Japanese, Korean, Thai and other symbols), so a track title in Japanese reads as Japanese instead of boxes. Each
/// file loads only when a character first needs it (CJK fonts are tens of megabytes); missing files are skipped.
/// </summary>
internal static class SystemFonts
{
    private static readonly GameLog Log = GameLog.For(typeof(SystemFonts));
    private static readonly Lazy<Font?>[] Faces = [.. Candidates().Select(path => new Lazy<Font?>(() => Load(path)))];

    /// <summary>The first system font with a glyph for <paramref name="codePoint"/>, or null.</summary>
    public static (Font Font, int Glyph)? Resolve(int codePoint)
    {
        if (codePoint < 0x0590)
        {
            return null; // Latin, Greek and Cyrillic: the shipped fonts have them, or nothing on the system will help
        }

        foreach (var face in Faces)
        {
            if (face.Value is { } font && font.GlyphIndex(codePoint) is var glyph and not 0)
            {
                return (font, glyph);
            }
        }

        return null;
    }

    // shortcut: no system fonts in the browser (no file access), Chinese and Japanese stay boxes on the web build.
    internal static IEnumerable<string> Candidates()
    {
        if (OperatingSystem.IsWindows())
        {
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string[] files = ["msyh.ttc", "YuGothM.ttc", "meiryo.ttc", "malgun.ttf", "LeelawUI.ttf", "seguisym.ttf"];
            return files.Select(f => Path.Combine(fonts, f));
        }

        if (OperatingSystem.IsAndroid())
        {
            return ["/system/fonts/NotoSansCJK-Regular.ttc", "/system/fonts/DroidSansFallback.ttf", "/system/fonts/NotoSansThai-Regular.ttf", "/system/fonts/NotoSansSymbols-Regular-Subsetted.ttf"];
        }

        if (OperatingSystem.IsMacOS())
        {
            return ["/System/Library/Fonts/Hiragino Sans GB.ttc", "/System/Library/Fonts/AppleSDGothicNeo.ttc", "/Library/Fonts/Arial Unicode.ttf"];
        }

        if (OperatingSystem.IsLinux())
        {
            return ["/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc", "/usr/share/fonts/noto-cjk/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/google-noto-cjk/NotoSansCJK-Regular.ttc", "/usr/share/fonts/truetype/wqy/wqy-microhei.ttc",
                "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf", "/usr/share/fonts/truetype/noto/NotoSansThai-Regular.ttf"];
        }

        return [];
    }

    private static Font? Load(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return Font.LoadFile(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Warn($"System font {path} could not be used as a fallback: {e.Message}");
            return null;
        }
    }
}

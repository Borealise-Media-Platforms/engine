// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Avalonia.Media.Imaging;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>Small images of texture files for the Project list, kept until the file changes.</summary>
internal sealed class Thumbnails(EditorApp editor)
{
    private readonly Dictionary<string, (DateTime Written, Bitmap? Image)> _thumbnails = [];

    /// <summary>A texture's image for its row, decoded small once per change of the file; null when it cannot be read.</summary>
    public Bitmap? For(string path)
    {
        var full = Path.Combine(editor.ShellContext.Session.Assets.AssetsDirectory, path);
        var written = File.GetLastWriteTimeUtc(full);
        if (_thumbnails.TryGetValue(path, out var cached) && cached.Written == written)
        {
            return cached.Image;
        }

        Bitmap? image = null;
        if (Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp")
        {
            try
            {
                using var stream = File.OpenRead(full);
                image = Bitmap.DecodeToWidth(stream, 32);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                EditorLog.ActionFailed(editor.ShellContext.Logger, ex, $"Read thumbnail of {path}");
            }
        }

        _thumbnails[path] = (written, image);
        return image;
    }
}

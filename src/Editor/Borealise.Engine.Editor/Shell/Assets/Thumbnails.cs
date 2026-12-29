// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;
using Rect = Borealise.Engine.Mathematics.Rect;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// Small pictures of files for the Project panel, asset fields and pickers. They are made one after another in the background, the ones
/// asked for last first (that is where the user looks), and kept until the file changes or many newer ones came.
/// </summary>
internal sealed class Thumbnails(EditorApp editor)
{
    private const int MostKept = 600;
    private const int MostWaiting = 200;
    private const long LargestFile = 64L << 20;
    private readonly Dictionary<(Guid Guid, Rect? Part), Kept> _kept = [];
    private readonly List<Wanted> _waiting = []; // the last one is next
    private readonly HashSet<(Guid, Rect?, string)> _asked = [];
    private (string File, string Hash, Graphics.Image Image)? _sheet; // while many cuts of one picture are made
    private long _clock;
    private bool _working;

    /// <summary>A picture asked for before is there now.</summary>
    public event Action? Ready;

    private sealed record Wanted(Guid Guid, Rect? Part, string Hash, string Type, string File);

    private sealed class Kept(string hash, Bitmap? picture)
    {
        public string Hash { get; } = hash;

        public Bitmap? Picture { get; } = picture;

        public long Used { get; set; }
    }

    /// <summary>The picture of an asset; null when it has none, or not yet (then <see cref="Ready"/> tells).</summary>
    /// <param name="part">Only this part of a picture.</param>
    public Bitmap? For(Guid guid, Rect? part = null)
    {
        if (editor.ShellContext.Session.Assets.Get(guid) is not { } record || (record.Type != AssetTypes.Texture && !AssetPreview.IsFor(record.Type)))
        {
            return null;
        }

        var hash = record.SourceHash;
        if (_kept.TryGetValue((guid, part), out var kept))
        {
            kept.Used = ++_clock;
            if (kept.Hash == hash)
            {
                return kept.Picture;
            }
        }

        if (_asked.Add((guid, part, hash)))
        {
            _waiting.Add(new Wanted(guid, part, hash, record.Type, editor.ShellContext.Session.Assets.FullPath(guid)));
            if (_waiting.Count > MostWaiting)
            {
                _asked.Remove((_waiting[0].Guid, _waiting[0].Part, _waiting[0].Hash)); // scrolled away long ago; it is asked for again when it shows
                _waiting.RemoveAt(0);
            }

            if (!_working)
            {
                _working = true;
                _ = WorkAsync();
            }
        }

        return kept?.Picture; // the old one until the new one is there
    }

    private async Task WorkAsync()
    {
        while (_waiting.Count > 0)
        {
            var next = _waiting[^1];
            _waiting.RemoveAt(_waiting.Count - 1);
            var picture = await MakeAsync(next).ConfigureAwait(true); // back on the UI thread, which owns the lists
            _asked.Remove((next.Guid, next.Part, next.Hash));
            _kept[(next.Guid, next.Part)] = new Kept(next.Hash, picture) { Used = ++_clock };
            if (_kept.Count > MostKept)
            {
                foreach (var old in _kept.OrderBy(k => k.Value.Used).Take(MostKept / 4).Select(k => k.Key).ToList())
                {
                    _kept.Remove(old); // not disposed: a panel may be drawing it now
                }
            }

            Ready?.Invoke();
        }

        (_working, _sheet) = (false, null);
    }

    private async Task<Bitmap?> MakeAsync(Wanted wanted)
    {
        try
        {
            if (wanted.Type == AssetTypes.Texture)
            {
                if (wanted.Part is not { } cut)
                {
                    return await Task.Run(() => Whole(wanted.File)).ConfigureAwait(true);
                }

                if (_sheet is not { } sheet || sheet.File != wanted.File || sheet.Hash != wanted.Hash)
                {
                    _sheet = sheet = (wanted.File, wanted.Hash, await Task.Run(() => Graphics.Image.Load(wanted.File)).ConfigureAwait(true));
                }

                return await Task.Run(() => Engine(sheet.Image, cut)).ConfigureAwait(true);
            }

            var preview = await Task.Run(() => AssetPreview.Of(wanted.Type, wanted.File)).ConfigureAwait(true);
            var assets = editor.ShellContext.Session.Assets;
            if (preview is null || assets.Get(preview.Texture) is not { Type: AssetTypes.Texture })
            {
                return null;
            }

            var picture = assets.FullPath(preview.Texture);
            var part = preview.Part;
            if (preview.Cut is not null && editor.ShellCut(new AssetRef(preview.Texture, preview.Cut)) is { Rect: var place })
            {
                part = part is { } inside ? new Rect(place.X + inside.X, place.Y + inside.Y, inside.Width, inside.Height) : place;
            }

            return await Task.Run(() => part is null ? Whole(picture) : Engine(Graphics.Image.Load(picture), part)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Any file can be damaged in any way, and the import tells about it. Here it only has no picture.
            EditorLog.ActionFailed(editor.ShellContext.Logger, ex, $"Make a preview of {Path.GetFileName(wanted.File)}");
            return null;
        }
    }

    private static Bitmap? Whole(string file)
    {
        if (new FileInfo(file) is not { Exists: true, Length: < LargestFile })
        {
            return null;
        }

        if (Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".bmp"))
        {
            return Engine(Graphics.Image.Load(file), null);
        }

        using var stream = File.OpenRead(file);
        var whole = new Bitmap(stream);
        var longest = Math.Max(whole.PixelSize.Width, whole.PixelSize.Height);
        if (longest <= AssetPreview.Most)
        {
            return whole;
        }

        using (whole)
        {
            var scale = (double)AssetPreview.Most / longest;
            return whole.CreateScaledBitmap(new PixelSize(Math.Max(1, (int)(whole.PixelSize.Width * scale)), Math.Max(1, (int)(whole.PixelSize.Height * scale))), BitmapInterpolationMode.MediumQuality);
        }
    }

    /// <summary>With the engine's own decoder: formats only it knows, and a part of a sheet.</summary>
    private static Bitmap Engine(Graphics.Image image, Rect? part)
    {
        var (width, height, pixels) = AssetPreview.Small(image, part);
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            return new Bitmap(PixelFormat.Rgba8888, AlphaFormat.Premul, pin.AddrOfPinnedObject(), new PixelSize(width, height), new Vector(96, 96), width * 4);
        }
        finally
        {
            pin.Free();
        }
    }
}

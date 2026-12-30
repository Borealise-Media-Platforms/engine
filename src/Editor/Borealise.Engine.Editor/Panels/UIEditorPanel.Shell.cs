// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// What the shell's UI Editor tab (<c>Shell/UIEditor</c>) uses: the open document, the preview's resolution, and the
/// preview's pixels. The shell cannot show an engine texture, so while its tab shows, the rendered preview is read
/// back after a change, a few times a second at most (RGBA rows, top first).
/// </summary>
internal sealed partial class UIEditorPanel
{
    private readonly CopyPace _copies = new(TimeSpan.FromMilliseconds(200));
    private byte[] _pixels = [];
    private (byte[] Pixels, int Width, int Height)? _capture;

    /// <summary>The resolutions the preview offers, by name.</summary>
    public static IReadOnlyList<string> ResolutionNames => [.. Resolutions.Select(r => r.Name)];

    public UILayoutDocument? Document => _document;

    /// <summary>Lets the document go, with what is not saved in it.</summary>
    public void Close() => (_document, _error) = (null, null);

    /// <summary>The last problem (opening, saving, a value that did not parse); the shell clears it.</summary>
    public string? Error
    {
        get => _error;
        set => _error = value;
    }

    /// <summary>The index in <see cref="ResolutionNames"/> the preview renders at.</summary>
    public int Resolution
    {
        get => _resolution;
        set => _resolution = Math.Clamp(value, 0, Resolutions.Length - 1);
    }

    /// <summary>The preview's size in layout pixels.</summary>
    public (int Width, int Height) PreviewSize => (Resolutions[_resolution].Width, Resolutions[_resolution].Height);

    /// <summary>What the preview makes of the texts (<see cref="UITextPreview"/>); not saved.</summary>
    public Func<string, string>? Texts
    {
        get => _preview.TextPreview;
        set
        {
            _preview.TextPreview = value;
            CaptureSoon();
        }
    }

    /// <summary>The game's translations, as rows; empty without any.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Translations()
    {
        var assets = _context.Session.Assets;
        var table = assets.Assets.Where(a => Path.GetFileName(a.Path).Equals(Language.FileName, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Path, StringComparer.Ordinal).FirstOrDefault();
        return table is null ? [] : Language.ReadTable(System.Text.Encoding.UTF8.GetString(assets.ReadAllBytes(table.Guid)));
    }

    /// <summary>Set while the shell's tab shows: the preview renders without the ImGui window.</summary>
    public bool ShellShown
    {
        get;
        set
        {
            if (value && !field)
            {
                CaptureSoon();
            }

            field = value;
        }
    }

    /// <summary>The newest preview pixels since the last call, if any. The next capture writes over them.</summary>
    public (byte[] Pixels, int Width, int Height)? TakeCapture()
    {
        var capture = _capture;
        _capture = null;
        return capture;
    }

    /// <summary>Asks for a capture on the next render, not waiting for the interval (an edit, a new resolution).</summary>
    public void CaptureSoon()
    {
        _copies.Soon();
        _devicesAsked = true;
    }

    private void CaptureForShell()
    {
        if (!ShellShown || !_context.Device.CanCopyColor || !_copies.Take(DateTime.UtcNow))
        {
            return;
        }

        var (width, height) = (_view.Target.Width, _view.Target.Height);
        if (_pixels.Length != width * height * 4)
        {
            _pixels = new byte[width * height * 4];
        }

        _context.Device.ReadPixels(_pixels);
        _capture = (_pixels, width, height);
    }
}

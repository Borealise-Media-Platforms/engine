// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// What the shell's UI Editor tab (<c>Shell/UIEditor</c>) uses: the open document, the preview's resolution, and the
/// preview's pixels. The shell cannot show an engine texture, so while its tab shows, the rendered preview is read
/// back a few times a second (RGBA rows, top first).
/// </summary>
internal sealed partial class UIEditorPanel
{
    private static readonly TimeSpan CaptureInterval = TimeSpan.FromMilliseconds(200);
    private DateTime _lastCapture;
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

    /// <summary>Set while the shell's tab shows: the preview renders without the ImGui window.</summary>
    public bool ShellShown { get; set; }

    /// <summary>The newest preview pixels since the last call, if any.</summary>
    public (byte[] Pixels, int Width, int Height)? TakeCapture()
    {
        var capture = _capture;
        _capture = null;
        return capture;
    }

    /// <summary>Asks for a capture on the next render, not waiting for the interval (an edit, a new resolution).</summary>
    public void CaptureSoon() => (_lastCapture, _devicesAsked) = (DateTime.MinValue, true);

    private void CaptureForShell()
    {
        if (!ShellShown || DateTime.UtcNow - _lastCapture < CaptureInterval || !_context.Device.CanCopyColor)
        {
            return;
        }

        _lastCapture = DateTime.UtcNow;
        var (width, height) = (_view.Target.Width, _view.Target.Height);
        var pixels = new byte[width * height * 4];
        _context.Device.ReadPixels(pixels);
        _capture = (pixels, width, height);
    }
}

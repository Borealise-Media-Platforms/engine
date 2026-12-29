// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Panels;

/// <summary>One screen the layout was tried on: its picture (RGBA rows, top first) and what does not fit on it, in pixels of the picture.</summary>
internal sealed record DeviceShot(int Resolution, byte[] Pixels, int Width, int Height, IReadOnlyList<Rect> Off);

/// <summary>The same layout on other screens, drawn again only after a change (now and then while something in it moves by itself).</summary>
internal sealed partial class UIEditorPanel
{
    private static readonly TimeSpan DevicesInterval = TimeSpan.FromSeconds(2), DevicesAtMost = TimeSpan.FromMilliseconds(150);
    private readonly Dictionary<int, ViewTarget> _deviceViews = [];
    private DateTime _lastDevices;
    private bool _devicesAsked = true, _moves;
    private List<DeviceShot>? _devices;

    /// <summary>The indices in <see cref="ResolutionNames"/> shown beside the one that is edited.</summary>
    public static IReadOnlyList<int> Devices { get; } = [.. Enumerable.Range(0, Resolutions.Length).Where(i => Resolutions[i].Beside)];

    public bool ShowDevices { get; set; } = true;

    /// <summary>How the layout is shown in the game, from its object in the scene.</summary>
    public UIDesign Design { get; set; }

    /// <summary>Pixels of the preview for one of the layout.</summary>
    public float LayoutScale { get; private set; } = 1f;

    /// <summary>What <see cref="UIChecks"/> found on the screens that are shown, the edited one first.</summary>
    public IReadOnlyList<UIWarning> Warnings { get; private set; } = [];

    /// <summary>The size of the edited screen in the layout's pixels.</summary>
    public Vector2 LayoutSize => _preview.Size;

    private List<UIWarning>? _found;

    /// <summary>After the edited screen was laid out, as the last.</summary>
    private void Check(UILayoutDocument document)
    {
        if (_found is { } others)
        {
            Warnings = UIChecks.Together([.. UIChecks.Look(document.Root, _preview, Resolutions[_resolution].Name, Resolutions[_resolution].Touch), .. others]);
            _found = null;
        }
    }

    public IReadOnlyList<DeviceShot>? TakeDevices()
    {
        var shots = _devices;
        _devices = null;
        return shots;
    }

    /// <returns>Whether they were drawn: the preview was laid out for them then.</returns>
    private bool DrawDevices(UILayoutDocument document)
    {
        if (!ShellShown || !ShowDevices || !(_devicesAsked || _moves) || DateTime.UtcNow - _lastDevices < (_devicesAsked ? DevicesAtMost : DevicesInterval) || !_context.Device.CanCopyColor)
        {
            return false;
        }

        (_lastDevices, _devicesAsked, _moves) = (DateTime.UtcNow, false, false);
        List<DeviceShot> shots = [];
        List<UIWarning> warnings = [];
        foreach (var index in Devices.Where(i => i != _resolution))
        {
            if (!_deviceViews.TryGetValue(index, out var view))
            {
                _deviceViews[index] = view = new ViewTarget(_context, $"UIEditor{index}");
            }

            DrawOn(view, index, 0f);
            var (width, height) = (view.Target.Width, view.Target.Height);
            var pixels = new byte[width * height * 4];
            _context.Device.ReadPixels(pixels);
            var scale = _preview.Scale;
            warnings.AddRange(UIChecks.Look(document.Root, _preview, Resolutions[index].Name, Resolutions[index].Touch));
            shots.Add(new DeviceShot(index, pixels, width, height, [.. UIPlacement.OffScreen(document.Root, _preview.Size).Select(e => new Rect(e.Bounds.X * scale, e.Bounds.Y * scale, e.Bounds.Width * scale, e.Bounds.Height * scale))]));
        }

        _devices = shots;
        _found = warnings;
        return true;
    }

    /// <returns>Whether it is another picture than the last time.</returns>
    private bool DrawOn(ViewTarget view, int resolution, float deltaSeconds)
    {
        var (_, width, height, _, touch) = Resolutions[resolution];
        _preview.FingerSize = touch ? Design.Finger : 0f;
        view.Request(width, height);
        view.EnsureSize();
        _noInput.BeginFrame();
        _preview.Update(_noInput.ForUI, new Vector2(width, height), 1f, deltaSeconds);
        _context.Device.SetRenderTarget(view.Target);
        _context.Device.Clear(new Color(0.11f, 0.12f, 0.14f, 1f));
        var changed = _previewUI.NeedsDraw;
        _previewUI.Render(_context.GameUI, view.Target.Width, view.Target.Height);
        return changed;
    }
}

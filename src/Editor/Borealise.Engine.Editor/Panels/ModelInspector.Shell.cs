// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Assets.Models;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// What the shell's model editor in Properties (<c>Shell/Properties/ModelEditor</c>) uses: the workflow and the loaded
/// model, the import settings being edited, the last operation's report, the preview's orbit, and the preview's
/// pixels, read back a few times a second while the editor shows (RGBA rows, top first).
/// </summary>
internal sealed partial class ModelInspector
{
    private DateTime _lastCapture;
    private (byte[] Pixels, int Width, int Height)? _capture;

    /// <summary>Set while the shell shows a model: the preview renders without the ImGui Inspector.</summary>
    public bool ShellShown { get; set; }

    public ModelWorkflow? Workflow => _workflow;

    public ModelData? Model => _model;

    public string? Error => _error;

    /// <summary>The import settings as edited, not yet applied.</summary>
    public ModelImportSettings Settings
    {
        get => _settings;
        set => _settings = value;
    }

    /// <summary>The import settings the model was imported with.</summary>
    public ModelImportSettings Applied => _applied;

    public IReadOnlyList<string> Report => _report;

    /// <summary>References to meshes renamed in the source, once searched.</summary>
    public IReadOnlyList<MissingMeshReference>? Missing => _missing;

    /// <summary>Opens or reloads the model of <paramref name="guid"/> when it changed (another asset, a reimport).</summary>
    public void Open(Guid guid) => Sync(guid);

    /// <summary>Runs a workflow step: failures go to <see cref="Report"/> and the log; the model reloads after.</summary>
    public void Act(string action, Action step) => Run(action, step);

    /// <summary>Replaces the report (the extract and relink steps return theirs).</summary>
    public void SetReport(IEnumerable<string> lines) => _report = [.. lines];

    /// <summary>Searches the saved scenes and prefabs for references to renamed meshes.</summary>
    public void FindMissing() => Run("Find missing mesh references", () => _missing = _workflow?.FindMissingMeshReferences());

    public void Orbit(double dx, double dy)
    {
        _yaw -= (float)dx * 0.5f;
        _pitch = Math.Clamp(_pitch + ((float)dy * 0.5f), -85f, 85f);
        _lastCapture = DateTime.MinValue;
    }

    public void Zoom(double wheel)
    {
        _zoom = Math.Clamp(_zoom * MathF.Pow(0.85f, (float)wheel), 0.2f, 5f);
        _lastCapture = DateTime.MinValue;
    }

    public (byte[] Pixels, int Width, int Height)? TakeCapture()
    {
        var capture = _capture;
        _capture = null;
        return capture;
    }

    private void CaptureForShell()
    {
        if (!ShellShown || _preview is null || _model is null || DateTime.UtcNow - _lastCapture < TimeSpan.FromMilliseconds(100) || !context.Device.CanCopyColor)
        {
            return;
        }

        _lastCapture = DateTime.UtcNow;
        var target = _preview.Target;
        var pixels = new byte[target.Width * target.Height * 4];
        context.Device.SetRenderTarget(target);
        context.Device.ReadPixels(pixels);
        context.Device.SetRenderTarget(null);
        _capture = (pixels, target.Width, target.Height);
    }
}

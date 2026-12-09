// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Materials;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Panels;

/// <summary>
/// What the shell's material editor in Properties (<c>Shell/Properties/MaterialEditor</c>) uses: the document, the
/// material built from it (for a custom shader's properties), saving, and the preview sphere's pixels, read back a
/// few times a second while the editor shows (RGBA rows, top first).
/// </summary>
internal sealed partial class MaterialInspector
{
    private DateTime _lastCapture;
    private (byte[] Pixels, int Width, int Height)? _capture;

    /// <summary>Set while the shell shows a material: the preview renders without the ImGui Inspector.</summary>
    public bool ShellShown { get; set; }

    /// <summary>The last problem (opening, building the shader, saving).</summary>
    public string? Error => _error;

    /// <summary>The material as built, or null when its shader did not build.</summary>
    public Material? Built => _material;

    /// <summary>The document of <paramref name="guid"/>, opened if another one is open.</summary>
    public MaterialDocument? Document(Guid guid)
    {
        if (_document?.Guid != guid)
        {
            Open(guid);
        }

        return _document;
    }

    /// <summary>A preview exists only for mesh materials; a sprite material shows on sprites in the scene.</summary>
    public static bool HasPreview(MaterialDefinition definition) => IsMeshMaterial(definition);

    /// <summary>Writes the edits to the file (one undo step); false with <see cref="Error"/> set when it could not.</summary>
    public bool Save()
    {
        if (_document is not { } document)
        {
            return false;
        }

        try
        {
            document.Commit();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _error = $"Could not save: {ex.Message}";
            EditorLog.ActionFailed(context.Logger, ex, $"Save material {document.Path}");
            return false;
        }
    }

    /// <summary>The project's assets, for the texture slots.</summary>
    public AssetDatabase Assets => context.Session.Assets;

    /// <summary>An asset's path in Assets, or empty when it is missing.</summary>
    public string PathOf(Guid guid) => AssetPath(guid);

    /// <summary>The shader asset at a path, or null with <see cref="Error"/> set.</summary>
    public Guid? ShaderAt(string path) => ShaderAsset(path);

    public (byte[] Pixels, int Width, int Height)? TakeCapture()
    {
        var capture = _capture;
        _capture = null;
        return capture;
    }

    private void CaptureForShell()
    {
        if (!ShellShown || _preview is null || DateTime.UtcNow - _lastCapture < TimeSpan.FromMilliseconds(250) || !context.Device.CanCopyColor)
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

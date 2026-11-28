// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-11-28.

using System.Runtime.InteropServices.JavaScript;

namespace MNVTEngine.Graphics.WebGL;

/// <summary>The calls into wwwroot/mnvt-webgl.js, imported as <see cref="Module"/>.</summary>
internal static partial class WebGLInterop
{
    public const string Module = "mnvt-webgl";

    /// <summary>Creates the WebGL2 context on the canvas; the renderer's name, or "" when the browser has no WebGL2.</summary>
    [JSImport("init", Module)]
    public static partial string Init(string canvasId);

    /// <summary>Compiles and links; the active uniforms ("name\ttype\tsize\n" each), or "E\tstage\tlog".</summary>
    [JSImport("createProgram", Module)]
    public static partial string CreateProgram(int id, string vertex, string fragment);

    [JSImport("flush", Module)]
    public static partial void Flush([JSMarshalAs<JSType.MemoryView>] Span<byte> stream);

    [JSImport("readPixels", Module)]
    public static partial void ReadPixels([JSMarshalAs<JSType.MemoryView>] Span<byte> destination, int width, int height);
}

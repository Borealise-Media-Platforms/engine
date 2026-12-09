// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-04.

using System.Runtime.InteropServices.JavaScript;

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>The calls into mnvt.js (web/src/webgl), imported as <see cref="Module"/>.</summary>
internal static partial class WebGLInterop
{
    public const string Module = "mnvt-webgl";

    /// <summary>Creates the WebGL2 context on the canvas; the renderer's name, or "" when the browser has no WebGL2.</summary>
    [JSImport("webgl.init", Module)]
    public static partial string Init(string canvasId);

    /// <summary>Compiles and links; the active uniforms ("name\ttype\tsize\n" each), or "E\tstage\tlog".</summary>
    [JSImport("webgl.createProgram", Module)]
    public static partial string CreateProgram(int id, string vertex, string fragment);

    [JSImport("webgl.flush", Module)]
    public static partial void Flush([JSMarshalAs<JSType.MemoryView>] Span<byte> stream);

    [JSImport("webgl.readPixels", Module)]
    public static partial void ReadPixels([JSMarshalAs<JSType.MemoryView>] Span<byte> destination, int width, int height);
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>
/// Runs the device's GL work: in a browser the page's script (<see cref="BrowserGl"/>), on a desktop a GL 3.3 context
/// (Borealise.Engine.Graphics.OpenGL). The device records and checks everything; this only executes.
/// </summary>
internal interface IGlExecutor
{
    /// <summary>True for desktop GL 3.3 (shaders get <c>#version 330 core</c>), false for WebGL2 (GLSL ES 3.00).</summary>
    bool Desktop { get; }

    /// <summary>Compiles and links; the active uniforms ("name\ttype\tsize\n" each), or "E\tstage\tlog".</summary>
    string CreateProgram(int id, string vertex, string fragment);

    /// <summary>Runs a frame's commands (<see cref="WebGLStream"/>).</summary>
    void Flush(Span<byte> stream);

    /// <summary>The bound target as RGBA8, row 0 at the top.</summary>
    void ReadPixels(Span<byte> destination, int width, int height);

    /// <summary>Shows the frame: a desktop swaps buffers; a browser shows the canvas itself.</summary>
    void Present();
}

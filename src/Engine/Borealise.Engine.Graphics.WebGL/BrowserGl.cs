// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using System.Runtime.Versioning;

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>WebGL2 through the page's executor (brls.js, web/src/webgl).</summary>
[SupportedOSPlatform("browser")]
internal sealed class BrowserGl : IGlExecutor
{
    public bool Desktop => false;

    public string CreateProgram(int id, string vertex, string fragment) => WebGLInterop.CreateProgram(id, vertex, fragment);

    public void Flush(Span<byte> stream) => WebGLInterop.Flush(stream);

    public void ReadPixels(Span<byte> destination, int width, int height) => WebGLInterop.ReadPixels(destination, width, height);

    public void Present()
    {
        // The browser shows the canvas when the frame's callback returns.
    }
}

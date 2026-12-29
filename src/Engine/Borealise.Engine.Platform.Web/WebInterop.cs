// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Borealise.Engine.Platform.Web;

/// <summary>The calls into brls.js (web/src/platform), imported as <see cref="Module"/>.</summary>
[SupportedOSPlatform("browser")]
internal static partial class WebInterop
{
    public const string Module = "brls-web";

    /// <summary>Hooks the DOM events; <paramref name="keyCodes"/> are the KeyboardEvent.code of each <see cref="Key"/> by value ("" for none).</summary>
    [JSImport("web.init", Module)]
    public static partial bool Init(string canvasId, string[] keyCodes);

    /// <summary>Writes the header and the queued events (see <see cref="WebEvents"/>); returns the Int32 words written.</summary>
    [JSImport("web.drain", Module)]
    public static partial int Drain([JSMarshalAs<JSType.MemoryView>] Span<byte> destination);

    [JSImport("web.start", Module)]
    public static partial void Start([JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> frame);

    [JSImport("web.stop", Module)]
    public static partial void Stop();

    /// <summary>The first scene runs: the page's start screen goes.</summary>
    [JSImport("web.started", Module)]
    public static partial void Started();

    [JSImport("web.setTitle", Module)]
    public static partial void SetTitle(string title);

    [JSImport("web.setFullscreen", Module)]
    public static partial void SetFullscreen(bool on);

    [JSImport("web.setSize", Module)]
    public static partial void SetSize(int width, int height);

    /// <summary>A focused text field wants typing: the next touch on the canvas focuses the hidden input that opens a phone's keyboard.</summary>
    [JSImport("web.setTextEntry", Module)]
    public static partial void SetTextEntry(bool on, string name, bool password, float bottom);

    [JSImport("web.holdMouse", Module)]
    public static partial void HoldMouse(bool on);

    [JSImport("web.rumble", Module)]
    public static partial void Rumble(int place, float low, float high, float milliseconds);

    /// <summary>The <c>(pointer: coarse)</c> media query: the main pointer is a finger. Unlike the user agent it also knows an iPad, which says it is a Mac.</summary>
    [JSImport("web.touchScreen", Module)]
    public static partial bool TouchScreen();

    [JSImport("web.clipboard", Module)]
    public static partial string? Clipboard();

    [JSImport("web.setClipboard", Module)]
    public static partial void SetClipboard(string text);

    [JSImport("web.openUrl", Module)]
    public static partial void OpenUrl(string url);
}

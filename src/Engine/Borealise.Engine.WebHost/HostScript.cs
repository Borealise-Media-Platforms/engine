// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-04.

using System.Runtime.InteropServices.JavaScript;

namespace Borealise.Engine.WebHost;

/// <summary>
/// The page's one script, <c>mnvt.&lt;hash&gt;.js?built=&lt;time&gt;</c> (web/src): it is imported by the address the page
/// loaded it from, which it publishes as <c>mnvtScript</c>, so .NET gets the module that started it and not a second
/// copy, as any other address would.
/// </summary>
internal static class HostScript
{
    /// <summary>The address to import it from; <c>../mnvt.js</c> (beside <c>_framework/</c>) for a page that did not say.</summary>
    public static string Url => JSHost.GlobalThis.GetPropertyAsString("mnvtScript") ?? "../mnvt.js";
}

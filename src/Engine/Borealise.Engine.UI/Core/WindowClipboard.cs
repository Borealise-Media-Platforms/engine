// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Platform;

namespace Borealise.Engine.UI;

/// <summary>The window's system clipboard for UI text fields.</summary>
public sealed class WindowClipboard(IGameWindow window) : IClipboard
{
    public string? GetText() => window.ClipboardText;

    public void SetText(string text) => window.ClipboardText = text;
}

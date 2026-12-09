// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Platform;

namespace Borealise.Engine.Editor;

/// <summary>
/// The ImGui panels' font: JetBrains Mono (OFL, <c>Resources/Fonts</c> beside the editor), the same on every system;
/// the system text font when the file is missing (a build that left it out).
/// </summary>
internal static class EditorFonts
{
    /// <summary>The ImGui text and code font, or the system one.</summary>
    public static string? Text { get; } = File.Exists(Bundled) ? Bundled : SystemFonts.Text;

    /// <summary>The code font (Script Editor, Console): the same JetBrains Mono, or the system monospace.</summary>
    public static string? Code { get; } = File.Exists(Bundled) ? Bundled : SystemFonts.Monospace;

    private static string Bundled => Path.Combine(AppContext.BaseDirectory, "Resources", "Fonts", "JetBrainsMono-Regular.ttf");
}

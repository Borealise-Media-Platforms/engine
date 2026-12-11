// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-11.

using System.Text.RegularExpressions;

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>
/// Turns the engine's GL-style GLSL 450 (docs/graphics/rendering.md) into GLSL ES 3.00 for WebGL2: the version line,
/// default precisions, and no <c>binding</c> qualifiers (samplers are bound by name). Vertex input and fragment output
/// <c>location</c>s stay: ES 3.00 has them.
/// </summary>
public static partial class GlslEs
{
    private const string Header = """
        #version 300 es
        precision highp float;
        precision highp int;
        precision highp sampler2D;
        """;

    /// <param name="desktop">For desktop GL 3.3 (<c>#version 330 core</c>, no precisions) instead of WebGL2.</param>
    public static string Translate(string glsl450, bool desktop = false)
    {
        ArgumentNullException.ThrowIfNull(glsl450);
        var body = Version().Replace(glsl450, "", 1);
        body = BindingOnly().Replace(body, "");
        body = BindingInList().Replace(body, "");
        return (desktop ? "#version 330 core" : Header) + "\n" + body.TrimStart('\r', '\n');
    }

    [GeneratedRegex(@"^\s*#version[^\n]*\n", RegexOptions.Multiline)]
    private static partial Regex Version();

    /// <summary><c>layout(binding = 0)</c> alone.</summary>
    [GeneratedRegex(@"layout\s*\(\s*binding\s*=\s*\d+\s*\)\s*")]
    private static partial Regex BindingOnly();

    /// <summary><c>binding = 0</c> among other layout qualifiers.</summary>
    [GeneratedRegex(@",\s*binding\s*=\s*\d+|binding\s*=\s*\d+\s*,\s*")]
    private static partial Regex BindingInList();
}

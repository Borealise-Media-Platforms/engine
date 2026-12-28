// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Graphics;

namespace Borealise.Engine.World2D.Rendering;

/// <summary>The shaders of 2D lights: made for the light buffer, never for sprites themselves, so any material can be lit.</summary>
public static class Light2DShaders
{
    /// <summary>One light, a quad of its reach. The draw's texture has the shadows: a row for each light, a texel for each direction.</summary>
    /// <remarks>
    /// <c>uLight</c>: color, bright core. <c>uCone</c>: direction, the cosines where a spot ends and where it is full (below -1: a point
    /// light). <c>uShade</c>: falloff, row (below 0: none), directions, strength. <c>uSoft</c>: samples to each side, blur to each side in
    /// directions, height; and the size of the light buffer in <c>uBuffer</c>.
    /// </remarks>
    public static ShaderSource Light { get; } = new("Builtin/Light2D", BuiltinShaders.Sprite.VertexGlsl, Fragment(bumps: false));

    /// <summary>The same for a view with normal maps: <c>uNormals</c> has the view's, as <see cref="Normals"/> drew them.</summary>
    public static ShaderSource BumpLight { get; } = new("Builtin/Light2DNormals", BuiltinShaders.Sprite.VertexGlsl, Fragment(bumps: true));

    /// <summary>
    /// Which way what a sprite covers faces. The vertex color has the sprite's turn (cosine, sine), its flips and its alpha; without a
    /// normal map (<c>uFlat</c> 1) it faces the viewer.
    /// </summary>
    public static ShaderSource Normals { get; } = new(
        "Builtin/SpriteNormals",
        BuiltinShaders.Sprite.VertexGlsl,
        """
        #version 450 core
        in vec2 vTexCoord;
        in vec4 vColor;

        layout(binding = 0) uniform sampler2D uTexture;
        layout(binding = 1) uniform sampler2D uNormalMap;
        uniform float uFlat;

        out vec4 fragColor;

        void main()
        {
            float alpha = texture(uTexture, vTexCoord).a * vColor.a;
            vec3 n = (texture(uNormalMap, vTexCoord).xyz * 2.0) - 1.0;
            float flips = floor((vColor.b * 3.0) + 0.5);
            n.x *= mod(flips, 2.0) > 0.5 ? -1.0 : 1.0;
            n.y *= flips > 1.5 ? -1.0 : 1.0;
            vec2 turn = (vColor.rg * 2.0) - 1.0;
            n.xy = vec2((n.x * turn.x) - (n.y * turn.y), (n.x * turn.y) + (n.y * turn.x));
            n = mix(n, vec3(0.0, 0.0, 1.0), uFlat);
            fragColor = vec4((n * 0.5) + 0.5, alpha);
        }
        """);

    private static string Fragment(bool bumps) =>
        """
        #version 450 core
        in vec2 vTexCoord;
        in vec4 vColor;

        layout(binding = 0) uniform sampler2D uTexture;

        """ + (bumps ? "layout(binding = 1) uniform sampler2D uNormals;\n" : "") +
        """
        uniform vec4 uLight;
        uniform vec4 uCone;
        uniform vec4 uShade;
        uniform vec4 uSoft;
        uniform vec4 uBuffer;

        out vec4 fragColor;

        float reach(float direction)
        {
            vec2 two = texelFetch(uTexture, ivec2(int(mod(direction + uShade.z, uShade.z)), int(uShade.y)), 0).rg;
            return ((two.x * 255.0 * 256.0) + (two.y * 255.0)) / 65535.0;
        }

        // How much light gets as far as this in a direction between two of the row's, 0 to 1.
        float passes(float direction, float far)
        {
            float first = floor(direction);
            return mix(step(far, reach(first)), step(far, reach(first + 1.0)), direction - first);
        }

        void main()
        {
            vec2 p = vec2((vTexCoord.x * 2.0) - 1.0, 1.0 - (vTexCoord.y * 2.0));
            float far = length(p);
            float bright = pow(max(0.0, 1.0 - max(0.0, (far - uLight.w) / (1.0 - uLight.w))), uShade.x);
            if (bright <= 0.0)
            {
                discard;
            }

            if (uCone.z > -1.5)
            {
                bright *= smoothstep(uCone.z, uCone.w, dot(p / max(far, 0.0001), uCone.xy));
            }

            if (uShade.y > -0.5)
            {
                float direction = (atan(p.y, p.x) * 0.15915494 * uShade.z) - 0.5;
                int side = int(uSoft.x);
                float open = 0.0;
                for (int i = -side; i <= side; i++)
                {
                    open += passes(direction + (float(i) * uSoft.y / max(uSoft.x, 1.0)), far);
                }

                bright *= 1.0 - (uShade.w * (1.0 - (open / ((2.0 * uSoft.x) + 1.0))));
            }

        """ + (bumps
            ? """
                vec3 n = normalize((texture(uNormals, gl_FragCoord.xy / uBuffer.xy).xyz * 2.0) - 1.0 + vec3(0.0, 0.0, 0.0001));
                vec3 to = normalize(vec3(-p, uSoft.z));
                bright *= clamp(dot(n, to) / to.z, 0.0, 2.0); // what faces the viewer is as bright as without a normal map

            """
            : "") +
        """
            fragColor = vec4(uLight.rgb * bright, 1.0);
        }
        """;
}

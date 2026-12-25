// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Graphics;

/// <summary>
/// One shader for every ready effect of a sprite, up to three at once. What a sprite looks like is numbers, so content of strangers
/// (worlds) can use it too: there is nothing in it that could run for long.
/// </summary>
public static class SpriteEffectShader
{
    /// <remarks>
    /// <c>uFrame</c>: the part of the texture, from its top left corner to its bottom right one. <c>uTexel</c>: the size of a texel; z is 1
    /// for tiles, whose picture goes on at the other side; w turns v so that it grows down the picture. <c>uEffectN</c>: which one, how
    /// much (0 to 1), how fast, how large in texels.
    /// </remarks>
    public static ShaderSource Source { get; } = new(
        "Builtin/SpriteEffect",
        """
        #version 450 core
        layout(location = 0) in vec2 aPosition;
        layout(location = 1) in vec2 aTexCoord;
        layout(location = 2) in vec4 aColor;

        uniform mat4 uViewProjection;

        out vec2 vTexCoord;
        out vec4 vColor;
        out vec2 vWorld;

        void main()
        {
            vTexCoord = aTexCoord;
            vColor = aColor;
            vWorld = aPosition;
            gl_Position = uViewProjection * vec4(aPosition, 0.0, 1.0);
        }
        """,
        """
        #version 450 core
        in vec2 vTexCoord;
        in vec4 vColor;
        in vec2 vWorld;

        layout(binding = 0) uniform sampler2D uTexture;
        uniform vec4 uFrame;
        uniform vec4 uTexel;
        uniform float uTime;
        uniform vec4 uEffect0;
        uniform vec4 uEffect1;
        uniform vec4 uEffect2;
        uniform vec4 uColor0;
        uniform vec4 uColor1;
        uniform vec4 uColor2;

        out vec4 fragColor;

        vec2 gSize;
        vec2 gDx;
        vec2 gDy;

        float hash(vec2 p)
        {
            p = fract(p * vec2(0.1031, 0.1030));
            p += dot(p, p.yx + 33.33);
            return fract((p.x + p.y) * p.x);
        }

        float noise(vec2 p)
        {
            vec2 cell = floor(p);
            vec2 f = fract(p);
            f = f * f * (3.0 - (2.0 * f));
            return mix(mix(hash(cell), hash(cell + vec2(1.0, 0.0)), f.x), mix(hash(cell + vec2(0.0, 1.0)), hash(cell + vec2(1.0, 1.0)), f.x), f.y);
        }

        vec3 hue(float h)
        {
            return clamp(abs(fract(h + vec3(0.0, 0.6667, 0.3333)) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
        }

        // The picture at a place counted in its texels, from its top left corner; nothing outside.
        vec4 at(vec2 t)
        {
            if (uTexel.z > 0.5)
            {
                t = mod(t, gSize);
            }
            else if (t.x < 0.0 || t.y < 0.0 || t.x > gSize.x || t.y > gSize.y)
            {
                return vec4(0.0);
            }

            t = clamp(t, vec2(0.5), max(gSize - 0.5, vec2(0.5)));
            return textureGrad(uTexture, uFrame.xy + (t * uTexel.xy * vec2(1.0, uTexel.w)), gDx, gDy);
        }

        // Where to look instead: effects that move the picture.
        vec2 bend(vec4 e, vec2 t, vec2 q)
        {
            float time = uTime * e.z;
            if (e.x == 7.0) // glitch
            {
                float beat = floor(time * 8.0);
                float row = floor(t.y / e.w);
                float torn = step(1.0 - (0.35 * e.y), hash(vec2(row, beat)));
                t.x += torn * (hash(vec2(beat, row + 7.0)) - 0.5) * gSize.x * 0.5 * e.y;
            }
            else if (e.x == 9.0) // wave
            {
                t += vec2(sin((q.y / e.w) + (time * 3.0)), cos((q.x / e.w) + (time * 2.3))) * e.y * e.w * 0.35;
            }
            else if (e.x == 10.0) // fire
            {
                t.x += (noise(vec2(q.x / e.w, (q.y / e.w) + (time * 4.0))) - 0.5) * e.w * e.y * (1.0 - (0.6 * t.y / gSize.y));
            }
            else if (e.x == 11.0) // pixels
            {
                float side = max(1.0, e.w * e.y);
                t = (floor(t / side) + 0.5) * side;
            }
            else if (e.x == 12.0) // ghost
            {
                t.x += sin((t.y / e.w) + (time * 2.5)) * e.y * e.w * 0.25 * (t.y / gSize.y);
            }
            else if (e.x == 16.0) // sway
            {
                float high = 1.0 - (t.y / gSize.y);
                t.x += (sin((time * 1.7) + (vWorld.x * 0.2)) + (0.4 * sin((time * 3.9) + (vWorld.x * 0.25)))) * high * high * e.w * e.y;
            }

            return t;
        }

        // What stands behind the picture: a rim, a glow, a shadow.
        vec4 behind(vec4 e, vec4 tint, vec2 t)
        {
            float found = 0.0;
            if (e.x == 1.0) // outline
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = float(i) * 0.785398;
                    found = max(found, at(t + (vec2(cos(a), sin(a)) * e.w)).a);
                }

                found = step(0.4, found);
            }
            else if (e.x == 2.0) // glow
            {
                for (int i = 0; i < 24; i++)
                {
                    float a = float(i) * 2.399963;
                    float far = (float(i) + 1.0) / 24.0;
                    found += at(t + (vec2(cos(a), sin(a)) * e.w * sqrt(far))).a * (1.2 - far);
                }

                found = min(1.0, found / 9.0) * (0.75 + (0.25 * sin(uTime * e.z * 3.0)));
            }
            else if (e.x == 15.0) // shadow
            {
                found = at(t - vec2(e.w, e.w)).a * 0.5;
            }

            return vec4(tint.rgb, found * tint.a * e.y);
        }

        // Effects that change colours. t is a place of the picture, p the place on the sprite before anything moved.
        vec4 paint(vec4 e, vec4 tint, vec4 c, vec2 t, vec2 p, vec2 q)
        {
            float time = uTime * e.z;
            float grey = dot(c.rgb, vec3(0.3, 0.59, 0.11));
            if (e.x == 3.0) // tint
            {
                c.rgb = mix(c.rgb, tint.rgb, e.y);
            }
            else if (e.x == 4.0) // rainbow
            {
                vec3 bow = hue(((q.x + q.y) / (e.w * 8.0)) - (time * 0.35));
                c.rgb = mix(c.rgb, bow * (0.35 + (0.9 * grey)), e.y);
            }
            else if (e.x == 5.0) // shine
            {
                float along = (p.x + (p.y * 0.5)) / (gSize.x + (gSize.y * 0.5));
                float band = abs(along - (fract(time * 0.4) * 2.4) + 0.7) * (gSize.x / e.w);
                c.rgb += tint.rgb * e.y * 0.9 * (1.0 - smoothstep(0.4, 1.0, band));
            }
            else if (e.x == 6.0) // hologram
            {
                float line = 0.65 + (0.35 * step(0.5, fract((p.y / (e.w * 2.0)) - (time * 0.8))));
                float sweep = 1.0 - smoothstep(0.0, 0.12, abs(fract((p.y / gSize.y) - (time * 0.3)) - 0.5));
                vec3 light = tint.rgb * (0.35 + grey + (0.5 * sweep));
                float flicker = 0.85 + (0.15 * hash(vec2(floor(time * 14.0), 3.0)));
                c = mix(c, vec4(light, c.a * line * flicker * 0.85), e.y);
            }
            else if (e.x == 7.0) // glitch
            {
                float apart = 1.5 * e.y * step(0.6, hash(vec2(floor(time * 6.0), 1.0)));
                c.r = mix(c.r, at(t + vec2(apart, 0.0)).r, 0.9);
                c.b = mix(c.b, at(t - vec2(apart, 0.0)).b, 0.9);
            }
            else if (e.x == 8.0) // dissolve
            {
                float n = (noise(q / e.w) * 0.7) + (noise(q / (e.w * 0.4)) * 0.3);
                float left = n - ((e.y * 1.2) - 0.1);
                c.rgb = mix(c.rgb, tint.rgb * 1.3, (1.0 - smoothstep(0.0, 0.12, left)) * step(0.001, e.y));
                c.a *= step(0.0, left);
            }
            else if (e.x == 9.0) // wave
            {
                float crest = sin((q.x / e.w) + (time * 2.0) + (2.0 * noise(q / (e.w * 2.0)))) * sin((q.y / e.w) - (time * 1.4));
                c.rgb += tint.rgb * e.y * 0.35 * smoothstep(0.75, 1.0, crest);
            }
            else if (e.x == 10.0) // fire
            {
                float n = noise(vec2(q.x / e.w, (q.y / e.w) + (time * 5.0)));
                float heat = clamp((n * 1.1) + (0.5 * p.y / gSize.y) - 0.15, 0.0, 1.0);
                vec3 flame = mix(tint.rgb * 0.45, mix(tint.rgb, vec3(1.0, 0.95, 0.6), smoothstep(0.55, 0.95, heat)), smoothstep(0.15, 0.6, heat));
                c.rgb = mix(c.rgb, flame * (0.6 + (0.7 * grey)), e.y * 0.85);
            }
            else if (e.x == 12.0) // ghost
            {
                c.rgb = mix(c.rgb, tint.rgb * (0.5 + (0.7 * grey)), e.y * 0.8);
                c.a *= 1.0 - (e.y * (0.25 + (0.65 * smoothstep(0.45, 1.0, p.y / gSize.y))));
            }
            else if (e.x == 13.0) // ice
            {
                float crack = abs(noise(q / e.w) - 0.5);
                float spark = step(0.985, hash(floor(q) + floor(time * 3.0)));
                c.rgb = mix(c.rgb, tint.rgb * (0.45 + (0.75 * grey)), e.y * 0.8);
                c.rgb += e.y * ((0.35 * (1.0 - smoothstep(0.0, 0.05, crack))) + (0.7 * spark));
            }
            else if (e.x == 14.0) // grey
            {
                c.rgb = mix(c.rgb, grey * tint.rgb, e.y);
            }

            return c;
        }

        vec4 over(vec4 top, vec4 under)
        {
            float a = top.a + (under.a * (1.0 - top.a));
            return vec4(((top.rgb * top.a) + (under.rgb * under.a * (1.0 - top.a))) / max(a, 0.0001), a);
        }

        void main()
        {
            gDx = dFdx(vTexCoord);
            gDy = dFdy(vTexCoord);
            vec2 far = uTexel.xy * vec2(1.0, uTexel.w);
            gSize = (uFrame.zw - uFrame.xy) / far;
            vec2 p = (vTexCoord - uFrame.xy) / far;
            vec2 q = uTexel.z > 0.5 ? vec2(vWorld.x, -vWorld.y) * gSize.x : p; // goes on from tile to tile
            vec2 t = bend(uEffect2, bend(uEffect1, bend(uEffect0, p, q), q), q);
            vec4 c = at(t);
            c = paint(uEffect0, uColor0, c, t, p, q);
            c = paint(uEffect1, uColor1, c, t, p, q);
            c = paint(uEffect2, uColor2, c, t, p, q);
            c = over(c, behind(uEffect0, uColor0, t));
            c = over(c, behind(uEffect1, uColor1, t));
            c = over(c, behind(uEffect2, uColor2, t));
            fragColor = clamp(c, 0.0, 1.0) * vColor;
        }
        """);
}

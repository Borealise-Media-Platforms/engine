// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-28.

namespace Borealise.Engine.Graphics;

/// <summary>
/// Shader program source: GLSL <c>#version 450 core</c> in GL style (loose <c>uniform</c>s, <c>in</c>/<c>out</c> without
/// locations). The Vulkan backend compiles it to SPIR-V under Vulkan relaxed rules and links stages by name.
/// Reserved names: <c>uViewProjection</c> (mat4) and <c>uTexture</c> (sampler2D, binding 0, the only texture).
/// </summary>
public sealed record ShaderSource(string Name, string VertexGlsl, string FragmentGlsl);

public enum ShaderPropertyKind
{
    Float,
    Int,
    Vector2,
    Vector4,
    Matrix4x4,
    Texture,
}

/// <summary>A value a material can set on a shader: a uniform or a sampler (by name).</summary>
public sealed record ShaderProperty(string Name, ShaderPropertyKind Kind);

public abstract class Shader : GraphicsResource
{
    protected Shader(GraphicsResourceTracker? tracker, string debugName)
        : base(tracker, debugName)
    {
    }

    /// <summary>True if the linked program has an active uniform with this name.</summary>
    public abstract bool HasUniform(string name);

    /// <summary>Uniforms and samplers materials can set (without the renderer's own, see <see cref="Material.ReservedNames"/>).</summary>
    public abstract IReadOnlyList<ShaderProperty> Properties { get; }
}

public sealed class ShaderCompilationException(string shaderName, string stage, string log)
    : Exception($"Shader '{shaderName}' failed to {(stage == "link" ? "link" : $"compile ({stage} stage)")}:{Environment.NewLine}{log}")
{
    public string ShaderName { get; } = shaderName;

    /// <summary>"vertex", "fragment" or "link".</summary>
    public string Stage { get; } = stage;

    public string Log { get; } = log;
}

public static class BuiltinShaders
{
    /// <summary>Textured, vertex-colored sprite shader used by <see cref="SpriteBatch"/>. Matches <see cref="SpriteVertex.Layout"/>.</summary>
    public static ShaderSource Sprite { get; } = new(
        "Builtin/Sprite",
        """
        #version 450 core
        layout(location = 0) in vec2 aPosition;
        layout(location = 1) in vec2 aTexCoord;
        layout(location = 2) in vec4 aColor;

        uniform mat4 uViewProjection;

        out vec2 vTexCoord;
        out vec4 vColor;

        void main()
        {
            vTexCoord = aTexCoord;
            vColor = aColor;
            gl_Position = uViewProjection * vec4(aPosition, 0.0, 1.0);
        }
        """,
        """
        #version 450 core
        in vec2 vTexCoord;
        in vec4 vColor;

        layout(binding = 0) uniform sampler2D uTexture;

        out vec4 fragColor;

        void main()
        {
            fragColor = texture(uTexture, vTexCoord) * vColor;
        }
        """);

    /// <summary>
    /// Full-screen color grading of a drawn frame (2D post-processing): <c>uGrade</c> is saturation, brightness,
    /// contrast and vignette; <c>uTint</c> multiplies the result. Uses the sprite vertex layout.
    /// </summary>
    public static ShaderSource PostProcess2D { get; } = new(
        "Builtin/PostProcess2D",
        Sprite.VertexGlsl,
        """
        #version 450 core
        in vec2 vTexCoord;
        in vec4 vColor;

        layout(binding = 0) uniform sampler2D uTexture;
        uniform vec4 uGrade;
        uniform vec4 uTint;

        out vec4 fragColor;

        void main()
        {
            vec3 rgb = texture(uTexture, vTexCoord).rgb * vColor.rgb;
            float luma = dot(rgb, vec3(0.2126, 0.7152, 0.0722));
            rgb = mix(vec3(luma), rgb, uGrade.x);
            rgb = ((rgb - 0.5) * uGrade.z) + 0.5;
            rgb *= uGrade.y * uTint.rgb;
            float edge = length(vTexCoord - 0.5) * 1.41421356;
            rgb *= 1.0 - (uGrade.w * smoothstep(0.4, 1.0, edge));
            fragColor = vec4(clamp(rgb, 0.0, 1.0), 1.0);
        }
        """);
}

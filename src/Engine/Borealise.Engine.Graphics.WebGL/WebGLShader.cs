// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>An active uniform of a linked program: its index in the browser's location table, and its kind (null: a sampler).</summary>
internal readonly record struct WebGLUniform(int Index, string Name, UniformKind? Kind, bool IsArray);

/// <summary>A linked WebGL program and its active uniforms, as the browser reported them.</summary>
internal sealed class WebGLShader : Shader, IWebGLObject
{
    private const int GlFloat = 0x1406, GlInt = 0x1404, GlVec2 = 0x8B50, GlVec4 = 0x8B52, GlMat4 = 0x8B5C, GlSampler2D = 0x8B5E;

    private readonly WebGLGraphicsDevice _device;
    private readonly Dictionary<string, WebGLUniform> _byName;

    public WebGLShader(WebGLGraphicsDevice device, int id, string name, string uniformList)
        : base(device.Resources, name)
    {
        (_device, Id) = (device, id);
        List<WebGLUniform> uniforms = [];
        foreach (var line in uniformList.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            var type = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            var isArray = parts[0].EndsWith("[0]", StringComparison.Ordinal) || parts[2] != "1";
            UniformKind? kind = type switch
            {
                GlFloat => UniformKind.Float,
                GlInt => UniformKind.Int,
                GlVec2 => UniformKind.Vector2,
                GlVec4 => UniformKind.Vector4,
                GlMat4 => UniformKind.Matrix4x4,
                GlSampler2D => null,
                _ => throw new ShaderCompilationException(name, "link", $"Uniform '{parts[0]}' has a type (0x{type:X}) WebGL rendering does not support."),
            };
            uniforms.Add(new WebGLUniform(uniforms.Count, parts[0].Replace("[0]", "", StringComparison.Ordinal), kind, isArray));
        }

        Uniforms = uniforms;
        _byName = uniforms.ToDictionary(u => u.Name, StringComparer.Ordinal);
        Samplers = [.. uniforms.Where(u => u.Kind is null)];
        Values = [.. uniforms.Where(u => u.Kind is not null && !u.IsArray)];
        PerDraw = [.. Values.Select(u => u.Name is "uViewProjection" or "uModel" or "uNormalMatrix")];
        Sent = new UniformValue?[Values.Count];
        Properties = [
            .. uniforms.Where(u => u.Kind is { } && !u.IsArray && !Material.IsRendererOwned(u.Name)).Select(u => new ShaderProperty(u.Name, (ShaderPropertyKind)(int)u.Kind!.Value))
                .OrderBy(p => p.Name, StringComparer.Ordinal),
            .. Samplers.Where(s => s.Name != "uTexture" && !Material.RendererNames.Contains(s.Name)).Select(s => new ShaderProperty(s.Name, ShaderPropertyKind.Texture)),
        ];
    }

    public int Id { get; }

    public IReadOnlyList<WebGLUniform> Uniforms { get; }

    /// <summary>The samplers, in texture unit order.</summary>
    public IReadOnlyList<WebGLUniform> Samplers { get; }

    /// <summary>The non-array value uniforms.</summary>
    public IReadOnlyList<WebGLUniform> Values { get; }

    /// <summary>Which of <see cref="Values"/> come from the draw instead of the material.</summary>
    public bool[] PerDraw { get; }

    /// <summary>What each of <see cref="Values"/> holds: a program keeps its uniforms until they are set again. Null: never set.</summary>
    public UniformValue?[] Sent { get; }

    /// <summary>The material whose values the program holds, and its <see cref="Material.Version"/> then.</summary>
    public (Material? Material, int Version) Holds { get; set; }

    public override IReadOnlyList<ShaderProperty> Properties { get; }

    public override bool HasUniform(string name) => _byName.ContainsKey(name);

    protected override void ReleaseCore() => _device.Delete(WebGLOp.DeleteProgram, Id);
}

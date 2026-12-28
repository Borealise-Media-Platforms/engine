// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Materials;
using Borealise.Engine.Serialization;
using EngineColor = Borealise.Engine.Mathematics.Color;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// A material's properties: those a built-in shader documents (colors, ranges, numbers, texture slots, with their
/// defaults), or those a custom shader declares. A property set in the material gets a Reset button that returns it to
/// the shader's default.
/// </summary>
internal sealed class MaterialPropertyRows(MaterialInspector inspector, MaterialDocument document, Action<Action> edit, List<Action> refreshes)
{
    private MaterialDefinition Definition => document.Definition;

    public List<Control> Build()
    {
        var documented = MaterialShaders.PropertiesOf(Definition.Builtin);
        if (documented.Count > 0)
        {
            return [.. documented.SelectMany(Documented)];
        }

        if (inspector.Built is not { } material)
        {
            return [Note("The shader did not build; see the error above.")];
        }

        return material.Shader.Properties.Count == 0 ? [Note("This shader has no properties.")] : [.. material.Shader.Properties.SelectMany(Reflected)];
    }

    private IEnumerable<Control> Documented(MaterialPropertyInfo info)
    {
        var row = info.UI switch
        {
            MaterialPropertyUI.Texture => Texture(info.Name, info.Label),
            MaterialPropertyUI.Color or MaterialPropertyUI.HdrColor => PropertyEditors.Color(info.Label, () => Numbers(info.Name) is { Length: 4 } n ? new EngineColor(n[0], n[1], n[2], n[3]) : new EngineColor(info.Default.X, info.Default.Y, info.Default.Z, info.Default.W), c => Set(info.Name, MaterialValue.Vector(c.R, c.G, c.B, c.A))),
            _ => PropertyEditors.Number(info.UI == MaterialPropertyUI.Range ? $"{info.Label} ({info.Min:0.##}-{info.Max:0.##})" : info.Label, () => Numbers(info.Name) is { Length: >= 1 } n ? n[0] : info.Default.X, v => Set(info.Name, MaterialValue.Number(info.UI == MaterialPropertyUI.Range ? (float)Math.Clamp(v, info.Min, info.Max) : (float)v)), info.UI == MaterialPropertyUI.Range ? (info.Max - info.Min) / 100 : 0.01),
        };
        if (info.Tooltip is { } tip)
        {
            ToolTip.SetTip(row, tip);
        }

        return With(row, info.Name);
    }

    private IEnumerable<Control> Reflected(ShaderProperty property)
    {
        var name = property.Name;
        float At(int i) => Numbers(name) is { } n && i < n.Length ? n[i] : 0f;
        PropertyRow row = property.Kind switch
        {
            ShaderPropertyKind.Texture => Texture(name, name),
            ShaderPropertyKind.Float or ShaderPropertyKind.Int => PropertyEditors.Number(name, () => At(0), v => Set(name, MaterialValue.Number(property.Kind == ShaderPropertyKind.Int ? MathF.Round((float)v) : (float)v)), 0.01, property.Kind == ShaderPropertyKind.Int),
            ShaderPropertyKind.Vector2 => PropertyEditors.Vector(name, 2, () => [At(0), At(1)], v => Set(name, MaterialValue.Vector((float)v[0], (float)v[1])), 0.01),
            ShaderPropertyKind.Vector4 when name.Contains("Color", StringComparison.OrdinalIgnoreCase) || name.Contains("Tint", StringComparison.OrdinalIgnoreCase) =>
                PropertyEditors.Color(name, () => new EngineColor(At(0), At(1), At(2), At(3)), c => Set(name, MaterialValue.Vector(c.R, c.G, c.B, c.A))),
            ShaderPropertyKind.Vector4 => PropertyEditors.Vector(name, 4, () => [At(0), At(1), At(2), At(3)], v => Set(name, MaterialValue.Vector((float)v[0], (float)v[1], (float)v[2], (float)v[3])), 0.01),
            _ => PropertyEditors.ReadOnly(name, () => $"{property.Kind} (set from code)", "Set from code"),
        };
        return With(row, name);
    }

    /// <summary>A texture slot: picked from the project's textures, with None to clear it.</summary>
    private PropertyRow Texture(string name, string label)
    {
        var assets = inspector.Assets;
        return PropertyEditors.Pick(
            label,
            () => [("None", null), .. assets.Assets.Where(a => AssetTypes.Fits(a.Type, AssetTypes.Texture)).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)a.Guid))],
            () => Definition.Properties.TryGetValue(name, out var value) && value.Texture is { } guid ? inspector.PathOf(guid) is { Length: > 0 } path ? path : "(missing)" : "None",
            value => edit(() =>
            {
                if (value is Guid guid)
                {
                    Definition.Properties[name] = MaterialValue.TextureAsset(guid);
                }
                else
                {
                    Definition.Properties.Remove(name);
                }
            }));
    }

    private IEnumerable<Control> With(PropertyRow row, string name)
    {
        refreshes.Add(row.Refresh);
        row.Refresh();
        yield return row;
        if (Definition.Properties.ContainsKey(name))
        {
            var reset = new Button { Content = $"Reset {name}", FontSize = 11, Padding = new Thickness(6, 1), Margin = new Thickness(0, 0, 0, 4) };
            reset.Click += (_, _) => edit(() => document.ResetProperty(name));
            yield return reset;
        }
    }

    private float[]? Numbers(string name) => Definition.Properties.TryGetValue(name, out var value) ? value.Numbers : null;

    private void Set(string name, MaterialValue value) => edit(() => Definition.Properties[name] = value);

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted };
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using System.Globalization;
using Avalonia.Controls;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI;
using KeyEventArgs = Avalonia.Input.KeyEventArgs;
using TextBlock = Avalonia.Controls.TextBlock;
using TextBox = Avalonia.Controls.TextBox;
using Button = Avalonia.Controls.Button;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>
/// One row per UI property or style value, by its type. A nullable value (a style left to the theme) is typed as
/// text, or picked with "(default)", where empty or "(default)" clears it. Units, margins, vectors and assets are typed
/// (120, 50%, auto; left, top, right, bottom; x, y; Textures/logo.png or asset:guid); a value that does not parse is
/// reported through <c>fail</c> and left as it was.
/// </summary>
internal sealed class UIValueRows(Func<string, AssetRef?> parseAsset, Func<AssetRef, string> assetText, Action<string> fail)
{
    private const string Default = "(default)";

    public PropertyRow? For(string label, Type type, Func<object?> get, Action<object?> set)
    {
        ArgumentNullException.ThrowIfNull(type);
        var nullable = Nullable.GetUnderlyingType(type);
        var value = nullable ?? type;
        if (value.IsEnum || value == typeof(bool))
        {
            var names = value == typeof(bool) ? ["true", "false"] : Enum.GetNames(value);
            return PropertyEditors.Choice(label, nullable is null ? names : [Default, .. names], () => Name(get()), v =>
                set(v == Default ? null : value == typeof(bool) ? v == "true" : Enum.Parse(value, v)));
        }

        if (nullable is null)
        {
            switch (get())
            {
                case string or null when type == typeof(string):
                    return PropertyEditors.Text(label, () => get() as string ?? "", v => set(v));
                case float:
                    return PropertyEditors.Number(label, () => (float)get()!, v => set((float)v), 0.5);
                case int:
                    return PropertyEditors.Number(label, () => (int)get()!, v => set((int)v), 1, integer: true);
                case Thickness:
                    return PropertyEditors.Vector(label, 4, () => get() is Thickness t ? [t.Left, t.Top, t.Right, t.Bottom] : [0, 0, 0, 0], v => set(new Thickness((float)v[0], (float)v[1], (float)v[2], (float)v[3])), 0.5);
                case Vector2:
                    return PropertyEditors.Vector(label, 2, () => get() is Vector2 p ? [p.X, p.Y] : [0, 0], v => set(new Vector2((float)v[0], (float)v[1])), 0.01);
                case Color:
                    return PropertyEditors.Color(label, () => (Color)get()!, v => set(v));
                case List<string> list:
                    return Lines(label, list, set);
                default:
                    break;
            }
        }

        if (value == typeof(string) || value == typeof(float) || value == typeof(int) || value == typeof(UIUnit) || value == typeof(Thickness)
            || value == typeof(Vector2) || value == typeof(Color) || value == typeof(AssetRef))
        {
            return PropertyEditors.Text(label, () => Format(get()), text =>
            {
                if (text.Trim().Length == 0 && (nullable is not null || value == typeof(AssetRef)))
                {
                    set(nullable is not null ? null : AssetRef.None);
                }
                else if (Parse(value, text.Trim()) is { } parsed)
                {
                    set(parsed);
                }
                else
                {
                    fail($"{label}: '{text}' is not a valid {value.Name}.");
                }
            });
        }

        return PropertyEditors.ReadOnly(label, () => Convert.ToString(get(), CultureInfo.InvariantCulture) ?? "", "Not editable here");
    }

    /// <summary>A typed value back from its text, or null when it does not parse.</summary>
    public object? Parse(Type type, string text)
    {
        ArgumentNullException.ThrowIfNull(type);
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        float[]? numbers = parts.All(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) ? [.. parts.Select(p => float.Parse(p, CultureInfo.InvariantCulture))] : null;
        try
        {
            return type switch
            {
                _ when type == typeof(string) => text,
                _ when type == typeof(float) => numbers is [var f] ? f : null,
                _ when type == typeof(int) => numbers is [var i] ? (int)MathF.Round(i) : null,
                _ when type == typeof(UIUnit) => UIUnit.Parse(text),
                _ when type == typeof(Thickness) => numbers switch { [var a] => new Thickness(a, a, a, a), [var l, var t, var r, var b] => new Thickness(l, t, r, b), _ => null },
                _ when type == typeof(Vector2) => numbers is [var x, var y] ? new Vector2(x, y) : null,
                _ when type == typeof(Color) => PropertyEditors.TryHex(text),
                _ when type == typeof(AssetRef) => parseAsset(text),
                _ => null,
            };
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public string Format(object? value) => value switch
    {
        null => "",
        float f => f.ToString("0.###", CultureInfo.InvariantCulture),
        Thickness t => string.Create(CultureInfo.InvariantCulture, $"{t.Left}, {t.Top}, {t.Right}, {t.Bottom}"),
        Vector2 v => string.Create(CultureInfo.InvariantCulture, $"{v.X}, {v.Y}"),
        Color c => PropertyEditors.Hex(c),
        AssetRef a => a.IsNone ? "" : assetText(a),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private static string Name(object? value) => value switch
    {
        null => Default,
        bool b => b ? "true" : "false",
        _ => value.ToString() ?? Default,
    };

    private static PropertyRow Lines(string label, List<string> list, Action<object?> set)
    {
        var box = new TextBox { AcceptsReturn = true, MinHeight = 60, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.NoWrap };
        box.LostFocus += (_, _) =>
        {
            var lines = (box.Text ?? "").Replace("\r", "", StringComparison.Ordinal).Split('\n');
            if (!lines.SequenceEqual(list))
            {
                list.Clear();
                list.AddRange(lines);
                set(list);
            }
        };
        ToolTip.SetTip(box, "One entry per line");
        return new PropertyRow(label, box, () =>
        {
            if (!box.IsFocused)
            {
                box.Text = string.Join('\n', list);
            }
        });
    }
}

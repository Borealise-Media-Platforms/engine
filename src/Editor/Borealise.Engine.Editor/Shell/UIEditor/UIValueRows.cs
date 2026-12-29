// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia.Controls;
using Borealise.Engine.Editor.Services;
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

    /// <summary>Makes the field of an asset, with its picture and a list to choose from; without it an asset is typed as a path.</summary>
    public Func<string, Assets.AssetWish, Func<AssetRef>, Action<AssetRef>, Func<string?>?, Func<int, bool>?, PropertyRow>? AssetRow { get; init; }

    /// <summary>The colors of the game's theme, offered where one is chosen.</summary>
    public Func<IReadOnlyList<(string Name, Color Color)>>? ThemeColors { get; init; }

    /// <param name="give">Takes the new value, and which part of it was typed when it is one side, X or Y.</param>
    /// <param name="differs">Whether a part of the value (a side, X or Y; 0 for the whole) is not the same on all the selected elements.</param>
    /// <param name="empty">What an empty number means, such as no limit; without it an empty field is a mistake.</param>
    /// <param name="without">The color it has when it has none of its own.</param>
    public PropertyRow? For(string label, Type type, Func<object?> get, Action<object?, int?> give, Func<int, bool>? differs = null, double? empty = null, Func<Color>? without = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        void Set(object? given) => give(given, null);
        var nullable = Nullable.GetUnderlyingType(type);
        var value = nullable ?? type;
        if (value.IsEnum || value == typeof(bool))
        {
            var names = value == typeof(bool) ? ["true", "false"] : Enum.GetNames(value);
            return PropertyEditors.Choice(label, nullable is null ? names : [Default, .. names], () => Name(get()), v =>
                Set(v == Default ? null : value == typeof(bool) ? v == "true" : Enum.Parse(value, v)), differs);
        }

        if (nullable == typeof(Color) && without is not null)
        {
            return PropertyEditors.ColorOrNone(label, () => get() as Color?, v => Set(v), without, ThemeColors, differs);
        }

        if (value == typeof(AssetRef) && AssetRow is { } field)
        {
            return field(label, Assets.AssetWish.Of(AssetTypes.Texture) with { Cuts = true }, () => get() is AssetRef asset ? asset : AssetRef.None, v => Set(v.IsNone && nullable is not null ? null : v), null, differs); // fonts are not among the properties
        }

        if (nullable is null)
        {
            switch (get())
            {
                case string or null when type == typeof(string):
                    return PropertyEditors.Text(label, () => get() as string ?? "", v => Set(v), differs: differs);
                case float:
                    return PropertyEditors.Number(label, () => (float)get()!, v => Set((float)v), 0.5, differs: differs, empty: empty);
                case int:
                    return PropertyEditors.Number(label, () => (int)get()!, v => Set((int)v), 1, integer: true, differs);
                case Thickness:
                    return PropertyEditors.Vector(label, 4, () => get() is Thickness t ? [t.Left, t.Top, t.Right, t.Bottom] : [0, 0, 0, 0], (v, part) => give(new Thickness((float)v[0], (float)v[1], (float)v[2], (float)v[3]), part), 0.5, ["L", "T", "R", "B"], differs);
                case Vector2:
                    return PropertyEditors.Vector(label, 2, () => get() is Vector2 p ? [p.X, p.Y] : [0, 0], (v, part) => give(new Vector2((float)v[0], (float)v[1]), part), 0.01, differs: differs);
                case Color:
                    return PropertyEditors.Color(label, () => (Color)get()!, v => Set(v), differs);
                case List<string>:
                    return Lines(label, () => get() as List<string> ?? [], Set, differs);
                default:
                    break;
            }
        }

        if (value == typeof(string) || value == typeof(float) || value == typeof(int) || value == typeof(UIUnit) || value == typeof(Thickness)
            || value == typeof(Vector2) || value == typeof(Rect) || value == typeof(Color) || value == typeof(AssetRef))
        {
            return PropertyEditors.Text(label, () => Format(get()), text =>
            {
                if (text.Trim().Length == 0 && (nullable is not null || value == typeof(AssetRef)))
                {
                    Set(nullable is not null ? null : AssetRef.None);
                }
                else if (Parse(value, text.Trim()) is { } parsed)
                {
                    Set(parsed);
                }
                else
                {
                    fail($"{label}: '{text}' is not a valid {value.Name}.");
                }
            }, differs: differs);
        }

        return PropertyEditors.ReadOnly(label, () => Convert.ToString(get(), CultureInfo.InvariantCulture) ?? "", "Not editable here");
    }

    /// <summary>What an empty field of a property means: no limit for a largest size.</summary>
    public static double? EmptyOf(string property) => property is nameof(UIElement.MaxWidth) or nameof(UIElement.MaxHeight) ? double.PositiveInfinity : null;

    /// <summary>A typed value back from its text, or null when it does not parse.</summary>
    public object? Parse(Type type, string text)
    {
        ArgumentNullException.ThrowIfNull(type);
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        float[]? numbers = parts.All(p => Sums.Read(p) is not null) ? [.. parts.Select(p => (float)Sums.Read(p)!.Value)] : null;
        try
        {
            return type switch
            {
                _ when type == typeof(string) => text,
                _ when type == typeof(float) => numbers is [var f] ? f : null,
                _ when type == typeof(int) => numbers is [var i] ? (int)MathF.Round(i) : null,
                _ when type == typeof(UIUnit) => Unit(text),
                _ when type == typeof(Thickness) => numbers switch { [var a] => new Thickness(a, a, a, a), [var l, var t, var r, var b] => new Thickness(l, t, r, b), _ => null },
                _ when type == typeof(Vector2) => numbers is [var x, var y] ? new Vector2(x, y) : null,
                _ when type == typeof(Rect) => numbers is [var x, var y, > 0f and var w, > 0f and var h] ? new Rect(x, y, w, h) : null,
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

    /// <summary>A length as layouts write it, or a sum of one: 1920/2, 100/3%.</summary>
    private static UIUnit Unit(string text) =>
        Sums.Result(text) is { } pixels ? UIUnit.Parse(pixels) : text.EndsWith('%') && Sums.Result(text[..^1]) is { } share ? UIUnit.Parse(share + "%") : UIUnit.Parse(text);

    public string Format(object? value) => value switch
    {
        null => "",
        float f => f.ToString("0.###", CultureInfo.InvariantCulture),
        Thickness t => string.Create(CultureInfo.InvariantCulture, $"{t.Left}, {t.Top}, {t.Right}, {t.Bottom}"),
        Vector2 v => string.Create(CultureInfo.InvariantCulture, $"{v.X}, {v.Y}"),
        Rect r => string.Create(CultureInfo.InvariantCulture, $"{r.X}, {r.Y}, {r.Width}, {r.Height}"),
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

    private static PropertyRow Lines(string label, Func<List<string>> get, Action<object?> set, Func<int, bool>? differs)
    {
        var box = new TextBox { AcceptsReturn = true, NewLine = "\n", MinHeight = 60, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.NoWrap };
        var shown = "";
        box.LostFocus += (_, _) =>
        {
            var text = (box.Text ?? "").Replace("\r", "", StringComparison.Ordinal);
            if (text != shown)
            {
                text = shown == PropertyEditors.Various ? text.Replace(shown, "", StringComparison.Ordinal) : text;
                shown = text;
                set(text.Length == 0 ? new List<string>() : text.Split('\n').ToList());
            }
        };
        ToolTip.SetTip(box, "One entry per line");
        return new PropertyRow(label, box, () =>
        {
            if (!box.IsFocused)
            {
                box.Text = shown = differs?.Invoke(0) == true ? PropertyEditors.Various : string.Join('\n', get());
            }
        });
    }
}

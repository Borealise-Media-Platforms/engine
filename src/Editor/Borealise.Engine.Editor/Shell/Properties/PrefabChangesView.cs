// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scenes;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>All that a prefab's copy has different, by object: what, the prefab's value and the one here, and a Revert and an Apply for each.</summary>
internal sealed class PrefabChangesView : ScrollViewer
{
    private readonly StackPanel _rows = new() { Spacing = 2, Margin = new Thickness(4) };
    private readonly Action<PrefabChange> _revert, _apply;

    public PrefabChangesView(Action<PrefabChange> revert, Action<PrefabChange> apply)
    {
        (_revert, _apply, Content) = (revert, apply, _rows);
        (Width, MaxHeight, HorizontalScrollBarVisibility) = (420, 420, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
    }

    public void Show(IReadOnlyList<PrefabChange> changes, EditorSession session, GameObject copy)
    {
        _rows.Children.Clear();
        foreach (var group in changes.GroupBy(c => (c.Object, c.ObjectName)))
        {
            _rows.Children.Add(new TextBlock { Text = group.Key.ObjectName, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = ShellTheme.Text, Margin = new Thickness(0, 6, 0, 2) });
            foreach (var change in group)
            {
                _rows.Children.Add(Row(change, session, copy));
            }
        }
    }

    private Grid Row(PrefabChange change, EditorSession session, GameObject copy)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,Auto,Auto"), ColumnSpacing = 6 };
        var what = Text(What(change), ShellTheme.Text);
        var values = Text(change.PointsOutside ? "points outside the prefab" : change.Kind == PrefabChangeKind.Value ? $"{Said(Turn(change, change.InPrefab), session, copy)}  →  {Said(Turn(change, change.Here), session, copy)}" : "", ShellTheme.Muted);
        Grid.SetColumn(values, 1);
        var revert = Act("Revert", "As in the prefab again", () => _revert(change));
        Grid.SetColumn(revert, 2);
        row.Children.AddRange([what, values, revert]);
        if (!change.PointsOutside)
        {
            var apply = Act("Apply", "Into the prefab and every other copy", () => _apply(change));
            Grid.SetColumn(apply, 3);
            row.Children.Add(apply);
        }

        return row;
    }

    private static TextBlock Text(string text, IBrush brush)
    {
        var block = new TextBlock { Text = text, FontSize = 12, Foreground = brush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(block, text);
        return block;
    }

    private static Button Act(string text, string tip, Action run)
    {
        var button = new Button { Content = text, FontSize = 11, Padding = new Thickness(8, 1), MinHeight = 0 };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => run();
        return button;
    }

    internal static string What(PrefabChange change)
    {
        var type = change.ComponentType is { } full ? InspectableMember.Nicify(full[(full.LastIndexOf('.') + 1)..]) : "";
        return change.Kind switch
        {
            PrefabChangeKind.ObjectAdded => "Added object",
            PrefabChangeKind.ObjectRemoved => "Removed object",
            PrefabChangeKind.ObjectMoved => "Put into another object",
            PrefabChangeKind.ComponentAdded => $"Added {type}",
            PrefabChangeKind.ComponentRemoved => $"Removed {type}",
            _ => $"{(type.Length > 0 ? type + ": " : "")}{change.Member switch
            {
                "localPosition" => "Position",
                "localRotation" => "Rotation",
                "localScale" => "Scale",
                { Length: > 0 } key => InspectableMember.Nicify(char.ToUpperInvariant(key[0]) + key[1..]),
                _ => "",
            }}",
        };
    }

    /// <summary>A turn in degrees, as the fields have it.</summary>
    private static JToken? Turn(PrefabChange change, JToken? value) =>
        change.Member == "localRotation" && value?.ToObject<Mathematics.Quaternion>().EulerAngles is { } degrees ? new JObject { ["x"] = degrees.X, ["y"] = degrees.Y, ["z"] = degrees.Z } : value;

    /// <summary>A value in a few words: a number, on and off, "1, 2", the name of a file or an object.</summary>
    internal static string Said(JToken? value, EditorSession session, GameObject copy) => value switch
    {
        null or JValue { Value: null } => "nothing",
        JValue { Value: bool on } => on ? "on" : "off",
        JValue { Type: JTokenType.Float or JTokenType.Integer } number => number.Value<double>().ToString("0.###", CultureInfo.InvariantCulture),
        JValue { Value: string text } when AssetRef.TryParse(text, out var asset) && !asset.IsNone => Path.GetFileName(session.Assets.Get(asset.Guid)?.Path) ?? "a missing file",
        JValue { Value: string text } when Guid.TryParse(text, out var id) => copy.Scene.FindById(id)?.Name ?? "a part of it",
        JValue one => $"\"{one.Value}\"",
        JArray list => Words.Count(list.Count, "entry").Replace("entrys", "entries", StringComparison.Ordinal),
        JObject { Count: <= 4 } parts when parts.Properties().All(p => p.Value.Type is JTokenType.Float or JTokenType.Integer) => string.Join(", ", parts.Properties().Select(p => Said(p.Value, session, copy))),
        _ => "other settings",
    };
}

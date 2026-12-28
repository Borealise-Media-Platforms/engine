// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.InputActions;

/// <summary>
/// A project's input actions: <c>Settings/Input.json</c>, made in the editor's Input tool and plain enough to write by hand. An exported
/// game has it in its runtime configuration.
/// </summary>
/// <example><code>
/// { "schemaVersion": 1, "actions": [
///   { "name": "jump", "kind": "button", "bindings": [ "keyboard/Space", "gamepad/A" ] },
///   { "name": "move", "kind": "vector", "bindings": [
///     { "up": "keyboard/W", "left": "keyboard/A", "down": "keyboard/S", "right": "keyboard/D" },
///     { "x": "gamepad/LeftX", "y": "gamepad/LeftY", "deadZone": 0.25 } ] } ] }
/// </code></example>
public sealed class InputMap
{
    /// <summary>Where it is in a project's folder.</summary>
    public const string File = "Settings/Input.json";

    public const int CurrentSchemaVersion = 1;

    private static readonly string[] PairNames = ["less", "more"], DirectionNames = ["up", "left", "down", "right"], StickNames = ["x", "y"];

    public List<InputActionDefinition> Actions { get; init; } = [];

    /// <exception cref="SerializationException">Not a file of input actions.</exception>
    public static InputMap Parse(string text, string name)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return Parse(JObject.Parse(text), name);
        }
        catch (JsonException ex)
        {
            throw new SerializationException(name, ex.Message, [], ex);
        }
    }

    /// <exception cref="SerializationException">Not input actions.</exception>
    public static InputMap Parse(JObject document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        try
        {
            if (document.Value<int?>("schemaVersion") is > CurrentSchemaVersion)
            {
                throw new InvalidDataException("It was made by a newer engine.");
            }

            var map = new InputMap();
            foreach (var item in List(document, "actions"))
            {
                var action = item as JObject ?? throw new InvalidDataException("An action is { \"name\": ..., \"kind\": ..., \"bindings\": [...] }.");
                var id = action.Value<string>("name");
                if (string.IsNullOrWhiteSpace(id) || map.Actions.Exists(a => a.Name == id))
                {
                    throw new InvalidDataException(string.IsNullOrWhiteSpace(id) ? "An action has no name." : $"The action '{id}' is there twice.");
                }

                map.Actions.Add(new InputActionDefinition { Name = id, Kind = KindOf(action.Value<string>("kind"), id), Bindings = [.. List(action, "bindings").Select(b => Binding(b, id))] });
            }

            return map;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or InvalidCastException or FormatException or OverflowException)
        {
            throw new SerializationException(name, ex.Message, [], ex);
        }
    }

    public string Serialize() => ToJson().ToString(Formatting.Indented) + "\n";

    public JObject ToJson() => new()
    {
        ["schemaVersion"] = CurrentSchemaVersion,
        ["actions"] = new JArray(Actions.Select(a => new JObject
        {
            ["name"] = a.Name,
            ["kind"] = NameOf(a.Kind),
            ["bindings"] = new JArray(a.Bindings.Select(Write)),
        })),
    };

    /// <summary>What is not right with it: controls that no device has, one key for two actions, actions without a control.</summary>
    public IReadOnlyList<(string Action, string Message)> Problems()
    {
        var found = new List<(string, string)>();
        foreach (var action in Actions)
        {
            if (!action.Defaults.Any())
            {
                found.Add((action.Name, "Nothing drives it yet."));
            }

            foreach (var set in action.Bindings.Where(b => b.Controls.Any(c => c.Length == 0) && b.Controls.Any(c => c.Length > 0)))
            {
                found.Add((action.Name, "A direction has no control."));
            }

            foreach (var binding in action.Defaults.Where(b => !InputControls.Accepts(b.Processor, b.Control)))
            {
                found.Add((action.Name, $"{InputControls.NameOfDevice(binding.Processor)} has no '{binding.Control}'."));
            }

            foreach (var binding in action.Defaults.DistinctBy(b => (b.Processor, b.Control)))
            {
                var others = Actions.Where(a => a != action && a.Defaults.Any(b => b.Processor == binding.Processor && b.Control == binding.Control)).Select(a => a.Name).ToList();
                if (others.Count > 0)
                {
                    found.Add((action.Name, $"{InputControls.NameOf(binding.Processor, binding.Control)} is also used by {string.Join(", ", others)}."));
                }
            }
        }

        return found;
    }

    public static string NameOf(InputActionKind kind) => kind.ToString().ToLowerInvariant();

    private static InputActionKind KindOf(string? kind, string action) => kind is null ? InputActionKind.Button
        : Enum.TryParse<InputActionKind>(kind, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed
        : throw new InvalidDataException($"'{action}' is of no known kind: '{kind}'. Use button, axis, vector or delta.");

    private static JArray List(JObject owner, string name) => owner[name] switch
    {
        null => [],
        JArray array => array,
        _ => throw new InvalidDataException($"\"{name}\" is not a list."),
    };

    private static InputBindingSet Binding(JToken token, string action)
    {
        if (token.Type == JTokenType.String)
        {
            return new InputBindingSet(InputBindingShape.One, Control(token, action));
        }

        if (token is not JObject item)
        {
            throw new InvalidDataException($"A binding of '{action}' is neither a control such as \"keyboard/Space\" nor an object.");
        }

        var (shape, names) = item.ContainsKey("control") ? (InputBindingShape.One, ["control"])
            : PairNames.Any(item.ContainsKey) ? (InputBindingShape.Pair, PairNames)
            : StickNames.Any(item.ContainsKey) ? (InputBindingShape.Stick, StickNames)
            : DirectionNames.Any(item.ContainsKey) ? (InputBindingShape.Directions, DirectionNames)
            : throw new InvalidDataException($"A binding of '{action}' names no control.");
        var set = new InputBindingSet(shape, [.. names.Select(n => item[n] is { } control ? Control(control, action) : "")])
        {
            Scale = item.Value<float?>("scale") ?? 1f,
            DeadZone = item.Value<float?>("deadZone"),
            Vertical = item.Value<bool?>("vertical") ?? false,
        };
        return float.IsFinite(set.Scale) && set.DeadZone is null or >= 0f and < 1f ? set : throw new InvalidDataException($"A binding of '{action}' has a scale or dead zone that cannot be: a dead zone is from 0 to 1.");
    }

    private static string Control(JToken token, string action)
    {
        var control = token.Value<string>() ?? "";
        return control.Length == 0 || InputBindingSet.Split(control) is { Device.Length: > 0, Control.Length: > 0 } ? control
            : throw new InvalidDataException($"'{control}' of '{action}' is not a device and a control, such as keyboard/Space.");
    }

    private static JToken Write(InputBindingSet set)
    {
        if (set is { Shape: InputBindingShape.One, Scale: 1f, DeadZone: null, Vertical: false })
        {
            return set.Controls[0];
        }

        var names = set.Shape switch { InputBindingShape.Pair => PairNames, InputBindingShape.Directions => DirectionNames, InputBindingShape.Stick => StickNames, _ => ["control"] };
        var item = new JObject(names.Select((n, i) => new JProperty(n, set.Controls[i])));
        if (set.Scale != 1f)
        {
            item["scale"] = set.Scale;
        }

        if (set.DeadZone is { } zone)
        {
            item["deadZone"] = zone;
        }

        if (set.Vertical)
        {
            item["vertical"] = true;
        }

        return item;
    }
}

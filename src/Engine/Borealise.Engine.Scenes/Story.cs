// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Globalization;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

/// <summary>
/// What has happened so far, as names with numbers: "met_elder" is 1 once you met the elder, "mushroom" is how many you carry. Conversations
/// (<see cref="Conversation"/>) change and ask for them, objects show and hide by them (<see cref="ShownWhen"/>). It stays when another scene is loaded;
/// <see cref="Keep"/> saves it.
/// </summary>
public static class Story
{
    private const string Kept = "borealise.story";
    private static Dictionary<string, int> s_values = [];

    /// <summary>Everything that is not 0.</summary>
    public static IReadOnlyDictionary<string, int> Values => s_values;

    /// <summary>A name that was never set is 0.</summary>
    public static int Get(string name) => s_values.GetValueOrDefault(name);

    public static void Set(string name, int value = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (value == 0)
        {
            s_values.Remove(name);
        }
        else
        {
            s_values[name] = value;
        }
    }

    public static void Add(string name, int number = 1) => Set(name, Get(name) + number);

    /// <summary>"met_elder", "not met_elder", "mushroom >= 3", and several of them with "and" between. Empty is always true.</summary>
    /// <exception cref="FormatException">It is not written like that.</exception>
    public static bool Is(string condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var all = true;
        foreach (var part in condition.Split(" and ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            all &= words switch
            {
                [var name] => Get(name) > 0,
                ["not", var name] => Get(name) <= 0,
                [var name, var sign, var number] when int.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && Compare(sign, Get(name), value) is { } right => right,
                _ => throw new FormatException($"'{part}' is not a condition. Write: name, not name, or name >= 3 (also > < <= = !=)"),
            };
        }

        return all;
    }

    /// <summary>A new game: nothing has happened.</summary>
    public static void Begin() => s_values = [];

    /// <summary>Saves it in a slot of <see cref="Save"/>.</summary>
    public static void Keep(string slot = "main") => Save.Slot(slot).Set(Kept, s_values);

    /// <summary>Takes up what <see cref="Keep"/> saved there.</summary>
    /// <returns>False when there is nothing; the story stays as it is.</returns>
    public static bool TakeUp(string slot = "main")
    {
        if (!Save.Slot(slot).Has(Kept))
        {
            return false;
        }

        s_values = Save.Slot(slot).Get(Kept, new Dictionary<string, int>());
        return true;
    }

    private static bool? Compare(string sign, int left, int right) => sign switch
    {
        ">=" => left >= right,
        ">" => left > right,
        "<" => left < right,
        "<=" => left <= right,
        "=" or "==" => left == right,
        "!=" => left != right,
        _ => null,
    };
}

/// <summary>
/// Shows its object only while something is true in the <see cref="Story"/>: a gate until it is open, a mushroom until it is taken. Hidden,
/// nothing on the object works, its collider neither.
/// </summary>
[ComponentId("Borealise.Engine.ShownWhen")]
public sealed class ShownWhen : Component
{
    private bool? _shown;
    private string? _wrong;

    /// <summary>As in <see cref="Story.Is"/>: <c>not taken</c>, <c>mushroom >= 3 and met_elder</c>.</summary>
    [SerializeField]
    public string Condition { get; set; } = "";

    public override void Start() => Look();

    public override void Update() => Look();

    private void Look()
    {
        if (Condition == _wrong)
        {
            return;
        }

        bool show;
        try
        {
            show = Story.Is(Condition);
        }
        catch (FormatException ex)
        {
            _wrong = Condition; // once, not every frame
            Log.Warn(ex.Message);
            return;
        }

        if (show == _shown)
        {
            return;
        }

        _shown = show;
        foreach (var other in GameObject.Components.Where(c => !ReferenceEquals(c, Transform) && !ReferenceEquals(c, this)).ToArray())
        {
            other.Enabled = show;
        }
    }
}

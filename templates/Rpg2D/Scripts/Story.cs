using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>
/// What has happened so far, as names with numbers: "met_elder" is 1 once you met the elder, "mushroom" is how many you carry.
/// Conversations change and ask for them (Dialog.cs), objects show and hide by them (ShownWhen). All of it is saved.
/// </summary>
public static class Story
{
    private static Dictionary<string, int> s_values = [];

    /// <summary>How many times the player can be hit at most.</summary>
    public static int MostHearts => 5 + Get("more_hearts");

    public static int Hearts { get; set; } = 5;

    /// <summary>Where the hero appears in the next scene: an object's name. Empty: where the hero stands in the scene.</summary>
    public static string Entrance { get; set; } = "";

    /// <summary>The exact place in a loaded game.</summary>
    public static Vector2? Place { get; set; }

    public static bool HasSave => Save.Slot("game").Exists;

    public static int Get(string name) => s_values.GetValueOrDefault(name);

    public static void Set(string name, int value) => s_values[name] = value;

    /// <summary>
    /// "met_elder", "not met_elder", "mushroom >= 3", and several of them with "and" between. Empty is always true.
    /// </summary>
    public static bool Is(string condition)
    {
        foreach (var part in condition.Split(" and ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var right = words switch
            {
                [var name] => Get(name) > 0,
                ["not", var name] => Get(name) <= 0,
                [var name, ">=", var number] when int.TryParse(number, out var least) => Get(name) >= least,
                [var name, "<", var number] when int.TryParse(number, out var most) => Get(name) < most,
                _ => throw new FormatException($"'{part}' is not a condition. Write: name, not name, name >= 3 or name < 3."),
            };
            if (!right)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A new game: nothing has happened.</summary>
    public static void Begin()
    {
        s_values = [];
        (Hearts, Entrance, Place) = (5, "", null);
        Save.Slot("game").Clear();
    }

    /// <summary>Keeps everything. The game does it in every new place and after every conversation.</summary>
    public static void Keep(string scene, Vector2 place)
    {
        var slot = Save.Slot("game");
        slot.Set("values", s_values);
        slot.Set("hearts", Hearts);
        slot.Set("scene", scene);
        slot.Set("place", place);
    }

    /// <summary>Takes the saved game up again. Returns the scene to load.</summary>
    public static string TakeUp()
    {
        var slot = Save.Slot("game");
        s_values = slot.Get("values", new Dictionary<string, int>());
        Hearts = Math.Max(3, slot.Get("hearts", 5)); // nobody goes on with a single heart
        (Entrance, Place) = ("", slot.Get("place", Vector2.Zero));
        return slot.Get("scene", "Village");
    }
}

/// <summary>
/// Shows its object only while the condition is true: a gate until it is open, a mushroom until it is taken, the light in the
/// lantern once it burns. Hidden, nothing on the object works, its collider neither.
/// </summary>
public sealed class ShownWhen : Component
{
    public string Condition = "not taken";

    private bool? _shown;

    public override void Start() => Look();

    public override void Update() => Look();

    private void Look()
    {
        var show = Story.Is(Condition);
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

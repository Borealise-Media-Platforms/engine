using Borealise.Engine;
using Borealise.Engine.Mathematics;

namespace {{Identifier}};

/// <summary>
/// The hero's way: hearts, and where to go on. What has happened is in the engine's Story: conversations change and ask for it,
/// objects show and hide by it (Shown When). All of it is saved.
/// </summary>
public static class Journey
{
    private const string Slot = "game";

    /// <summary>How many times the player can be hit at most.</summary>
    public static int MostHearts => 5 + Story.Get("more_hearts");

    public static int Hearts { get; set; } = 5;

    /// <summary>Where the hero appears in the next scene: an object's name. Empty: where the hero stands in the scene.</summary>
    public static string Entrance { get; set; } = "";

    /// <summary>The exact place in a loaded game.</summary>
    public static Vector2? Place { get; set; }

    public static bool HasSave => Save.Slot(Slot).Exists;

    /// <summary>A new game: nothing has happened.</summary>
    public static void Begin()
    {
        Story.Begin();
        (Hearts, Entrance, Place) = (5, "", null);
        Forget();
    }

    /// <summary>Keeps everything. The game does it in every new place and after every conversation.</summary>
    public static void Keep(string scene, Vector2 place)
    {
        Story.Keep(Slot);
        var slot = Save.Slot(Slot);
        slot.Set("hearts", Hearts);
        slot.Set("scene", scene);
        slot.Set("place", place);
    }

    /// <summary>Takes the saved game up again. Returns the scene to load.</summary>
    public static string TakeUp()
    {
        Story.TakeUp(Slot);
        var slot = Save.Slot(Slot);
        Hearts = Math.Max(3, slot.Get("hearts", 5)); // nobody goes on with a single heart
        (Entrance, Place) = ("", slot.Get("place", Vector2.Zero));
        return slot.Get("scene", "Village");
    }

    public static void Forget() => Save.Slot(Slot).Clear();
}

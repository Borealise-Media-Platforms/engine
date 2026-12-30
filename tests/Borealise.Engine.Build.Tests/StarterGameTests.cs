// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-30.

using System.Reflection;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Widgets = Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Build.Tests;

/// <summary>Plays the templates that are finished games to their end, as a player would: a change that makes one unwinnable fails here.</summary>
[Collection("Starter games")] // each compiles scripts: one after the other
public sealed class StarterGameTests
{
    [Fact]
    public async Task Platformer_IsRunToTheFlagOfItsLastLevel()
    {
        using var game = await StarterGame.CreateAsync("platformer-2d");
        game.Frames(30, Key.Right);
        Assert.Equal("Title", game.State);
        Assert.Equal(1.5f, game.One("Player").Transform.Position.X - 1f, 1f); // nothing moves behind the title

        game.Frames(1, Key.Enter);
        game.Frames(2);
        Assert.Equal(("Playing", 1), (game.State, game.Loads));

        game.Frames(1, Key.Escape);
        Assert.Equal("Paused", game.State);
        game.Frames(1);
        game.Frames(1, Key.Escape);
        Assert.Equal("Playing", game.State);

        game.One("Game").GetType().GetProperty("Hearts")!.SetValue(null, 9); // this player runs into things
        var (hearts, story) = (9, new List<string>());
        for (var frame = 0; frame < 60 * 150 && game.State is not ("Won" or "Lost"); frame++)
        {
            if (game.Rule<int>("Hearts") < hearts)
            {
                story.Add($"{game.Scene.Name} {game.One("Player").Transform.Position}");
            }

            hearts = game.Rule<int>("Hearts");
            game.Frames(1, RunnersKeys(game));
        }

        Assert.True(game.State == "Won", $"{game.State} in {game.Scene.Name} at x = {game.All("Player").FirstOrDefault()?.Transform.Position}, hurt at {string.Join("; ", story)}");
        Assert.Equal(2, game.Loads); // level 1 again from the title, then level 2
        Assert.True(game.Rule<int>("Score") > 300, $"{game.Rule<int>("Score")} points");

        game.Frames(2);
        game.Frames(1, Key.Enter);
        game.Frames(2);
        Assert.Equal(("Playing", 0, "Level1"), (game.State, game.Rule<int>("Score"), game.Scene.Name));
    }

    [Fact]
    public async Task Platformer_IsLost_WithoutHearts_AndCoinsCount()
    {
        using var game = await StarterGame.CreateAsync("platformer-2d");
        game.Frames(1, input => input.SetGamepad(new GamepadReading(Vector2.Zero, Vector2.Zero, 0f, 0f, GamepadReading.Bit(GamepadButton.A))));
        game.Frames(10);
        Assert.Equal(("Playing", 3), (game.State, game.Rule<int>("Hearts")));

        var player = game.One("Player");
        player.Transform.Position = game.Scene.Find("Coin 1")!.Transform.Position;
        game.Frames(3);
        Assert.Equal(10, game.Rule<int>("Score"));

        for (var fall = 0; fall < 3; fall++)
        {
            Assert.Equal(3 - fall, game.Rule<int>("Hearts"));
            player.Transform.Position = new Vector3(player.Transform.Position.X, -9f, 0f);
            game.Frames(3);
        }

        Assert.Equal("Lost", game.State);
    }

    [Fact]
    public async Task CoinYard_PlaysRounds_AlsoForOneAlone()
    {
        using var game = await StarterGame.CreateAsync("together-2d");
        for (var frame = 0; frame < 60 * 20 && !game.All("Racer").Any(); frame++) // until it knows that no server answers
        {
            game.Frames(1);
            Thread.Sleep(5); // no await here: the UI belongs to one thread
        }

        var racer = game.One("Racer");
        game.Frames(60 * 8);
        Assert.Equal("Playing", game.State);
        Assert.Equal(14, game.All("Coin").Count());

        for (var coins = 0; coins < 3; coins++)
        {
            racer.Transform.Position = game.All("Coin").First().Transform.Position;
            game.Frames(3);
        }

        Assert.True(StarterGame.Get<int>(racer, "Points") >= 3);
        var start = racer.Transform.Position = Vector3.Zero;
        game.Frames(20, Key.D);
        Assert.True(racer.Transform.Position.X > start.X + 1f);
        game.Frames(60 * 55);
        Assert.Equal("Over", game.State);
        game.Frames(60 * 8);
        Assert.Equal(("Playing", 0), (game.State, StarterGame.Get<int>(racer, "Points")));
    }

    [Fact]
    public async Task Arena_IsWon_ByBeatingAllItsWaves()
    {
        using var game = await StarterGame.CreateAsync("arena-2d");
        game.Frames(30);
        Assert.Equal("Title", game.State);
        var rules = game.One("Game"); // this player is not careful
        rules.GetType().GetField("StartHearts")!.SetValue(rules, 200);
        rules.GetType().GetProperty("Hearts")!.SetValue(rules, 200);
        game.Frames(1, Key.Enter);
        Assert.Equal("Playing", game.State);

        var spawner = game.One("Waves"); // the same enemies in the same places every time: in some places the boss gets stuck behind a wall
        spawner.GetType().GetField("_dice", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(spawner, new Random(4));
        var waves = new HashSet<int>();
        for (var frame = 0; frame < 60 * 600 && game.State == "Playing"; frame++)
        {
            waves.Add(StarterGame.Get<int>(game.One("Waves"), "Wave"));
            game.Frames(1, [Key.Space, .. FightersSteps(game)]);
        }

        Assert.True(game.State == "Won", $"{game.State} in wave {waves.Max()}, {game.Rule<int>("Hearts")} hearts");
        Assert.Equal(6, waves.Count); // before the first, and five
        Assert.True(game.Rule<int>("Score") > 1000);

        game.Frames(2);
        game.Frames(1, Key.Enter);
        game.Frames(2);
        Assert.Equal(("Playing", 0, 5, 1), (game.State, game.Rule<int>("Score"), game.Rule<int>("Hearts"), game.Loads));
    }

    [Fact]
    public async Task Arena_IsLost_ByStandingStill_AndAGamepadPlaysIt()
    {
        using var game = await StarterGame.CreateAsync("arena-2d");
        var pad = new GamepadReading(Vector2.Zero, Vector2.Zero, 0f, 0f, GamepadReading.Bit(GamepadButton.A));
        game.Frames(1, input => input.SetGamepad(pad));
        Assert.Equal("Playing", game.State);

        var start = game.One("Player").Transform.Position;
        game.Frames(20, input => input.SetGamepad(new GamepadReading(new Vector2(-1f, 0f), new Vector2(0f, 1f), 0f, 0f, 0)));
        Assert.True(game.One("Player").Transform.Position.X < start.X - 1f);
        Assert.NotEmpty(game.All("Shot")); // the right stick shoots

        game.Frames(1, input => input.SetGamepad(null));
        for (var second = 0; second < 90 && game.State == "Playing"; second++)
        {
            game.Frames(60);
        }

        Assert.Equal(("Lost", 0), (game.State, game.Rule<int>("Hearts")));
    }

    private static readonly string[] s_enemies = ["Chaser", "Dasher", "Shooter", "Boss"];

    // Where the marble goes, x and z; a hop is where the next ground is over a gap, a ferry where it has to wait for one.
    private static readonly (float X, float Z, string Do)[] s_course =
    [
        (0f, -6f, ""), (0f, -14.6f, ""), (2.4f, -15.4f, ""), (2.4f, -17.6f, ""), (-2.2f, -17.7f, ""), (-2.4f, -20.3f, ""), (2.3f, -20.4f, ""), (2.6f, -22.6f, ""), (0f, -23.2f, ""), (0f, -33.5f, ""),
        (0f, -36.4f, "ferry"), (0f, -48.4f, ""), (4.6f, -48.6f, ""), (4.7f, -55.4f, ""), (10f, -55.5f, ""), (17f, -55.5f, ""), (19.6f, -55.5f, "pad"), (28.5f, -57.5f, ""),
        (28.5f, -59.4f, ""), (28.5f, -62.4f, "hop"), (28.5f, -66.1f, "hop"), (28.5f, -69.8f, "hop"), (28.5f, -73.4f, "hop"), (28.5f, -78.5f, ""),
    ];

    [Fact]
    public async Task Island_IsLitByWalkingToEveryLantern()
    {
        using var game = await StarterGame.CreateAsync("island-3d");
        game.Frames(10, Key.W);
        Assert.Equal("Title", game.State);
        game.Frames(1, Key.Enter);
        var player = game.One("Player").GameObject;
        game.Frames(30, Key.W);
        Assert.InRange(player.Transform.Position.Z, 12.5f, 13.6f); // away from the camera
        game.Frames(1, Key.Escape);
        Assert.Equal(("Paused", false), (game.State, game.Input.MouseLocked));
        game.Frames(1);
        game.Frames(2, Key.Enter);
        Assert.True(game.Input.MouseLocked);

        // The engine finds the way for the player too, up the stairs and over the bridge, and the guards sleep.
        var guards = game.All("Guard").Select(g => g.GameObject).ToList();
        guards.ForEach(g => g.SetActive(false));
        var way = player.AddComponent<Agent3D>();
        way.Speed = 7f;
        void Go(Vector3 to, Func<bool> there, string what)
        {
            game.Scene.RunGameCode(() => way.GoTo(to), "test", "test", "test");
            for (var frame = 0; frame < 60 * 40 && !there(); frame++)
            {
                game.Frames(1);
            }

            Assert.True(there(), $"{what} at {to}: the player is at {player.Transform.Position}, {way.Way.Count} to go, looking {way.IsLooking}");
        }

        foreach (var (lantern, i) in game.All("Lantern").Select((l, i) => (l, i)).ToList())
        {
            var at = lantern.Transform.Position;
            Go(at + new Vector3(0f, 0f, 1f), () => game.Rule<int>("Lit") == i + 1, lantern.GameObject.Name);
        }

        Assert.Equal(3, game.Rule<int>("Hearts"));
        Go(new Vector3(0f, 0f, 17.8f), () => game.State == "Won", "Gate");
        game.Frames(1, Key.Enter);
        game.Frames(3);
        Assert.Equal(("Playing", 0, 1), (game.State, game.Rule<int>("Lit"), game.Loads));
    }

    [Fact]
    public async Task Island_GuardsWalkTheirRounds_AndCatchWhoStandsStill()
    {
        using var game = await StarterGame.CreateAsync("island-3d");
        game.Frames(1, Key.Enter);
        var player = game.One("Player").GameObject;
        player.Transform.Position = new Vector3(-16f, 0.1f, 14f); // far from everybody
        var guards = game.All("Guard").Select(g => g.GameObject).ToList();
        var been = guards.Select(_ => new HashSet<string>()).ToList();
        for (var frame = 0; frame < 60 * 75; frame++)
        {
            game.Frames(1);
            foreach (var (guard, seen) in guards.Zip(been))
            {
                foreach (var place in game.Scene.GameObjects.Where(g => g.Name.StartsWith(guard.Name + " Place", StringComparison.Ordinal) && Vector3.Distance(g.Transform.Position, guard.Transform.Position) < 1f))
                {
                    seen.Add(place.Name);
                }
            }
        }

        Assert.Equal([4, 4, 3], been.Select(b => b.Count)); // the second one also goes down from the hill and up again
        Assert.Equal("Playing", game.State);

        player.Transform.Position = new Vector3(2f, 0.1f, -1f);
        for (var second = 0; second < 90 && game.State == "Playing"; second++)
        {
            game.Frames(60);
        }

        Assert.Equal(("Lost", 0), (game.State, game.Rule<int>("Hearts")));
    }

    [Fact]
    public async Task Marble_RollsToTheGoal()
    {
        using var game = await StarterGame.CreateAsync("marble-3d");
        game.Frames(30, Key.W);
        Assert.Equal("Title", game.State);
        var marble = game.One("Marble");
        var start = marble.Transform.Position;
        Assert.Equal(2f, start.Z, 0.01f);
        game.Frames(1, Key.Enter);

        // A fall: the marble is back at the start, and it counts.
        marble.Transform.Position = new Vector3(20f, -9f, 0f);
        game.Frames(3);
        Assert.Equal((1, start.X), (game.Rule<int>("Falls"), marble.Transform.Position.X));

        var (at, stuck, story) = (0, 0, new List<string>());
        for (var frame = 0; frame < 60 * 240 && game.State == "Playing"; frame++)
        {
            var (falls, before) = (game.Rule<int>("Falls"), marble.Transform.Position);
            game.Frames(1, RollersKeys(game, marble, ref at, ref stuck));
            if (game.Rule<int>("Falls") > falls || stuck > 60 * 12)
            {
                story.Add($"{at}{(stuck > 60 * 12 ? " stuck" : "")} at {before}");
                stuck = 0; // again from the checkpoint it came back at
                var here = marble.Transform.Position;
                at = here.X > 10f ? 15 : here.Z < -30f ? 9 : 0;
            }
        }

        Assert.True(game.State == "Won", $"{game.State} on the way to {at} at {marble.Transform.Position}, {string.Join("; ", story)}");
        Assert.Equal(6, game.Rule<int>("AllCrystals"));
        Assert.True(game.Rule<int>("Crystals") >= 1);
        Assert.InRange(game.Rule<int>("Stars"), 1, 3);

        game.Frames(30);
        game.Frames(1, Key.Enter);
        game.Frames(2);
        Assert.Equal(("Playing", 0, 1), (game.State, game.Rule<int>("Crystals"), game.Loads));
    }

    private static Key[] RollersKeys(StarterGame game, Component marble, ref int at, ref int stuck)
    {
        var (x, z, what) = s_course[Math.Min(at, s_course.Length - 1)];
        var here = marble.Transform.Position;
        var speed = StarterGame.Get<Vector3>(marble, "Velocity");
        stuck++;
        var ferry = game.Scene.Find("Ferry")!.Transform.Position;
        var hop = false;
        var quick = 5f;
        if (what == "ferry")
        {
            var on = here.Z < -37.6f;
            z = on ? (ferry.Z < -44.7f ? -49f : ferry.Z) : ferry.Z > -40.3f ? ferry.Z : -36.2f;
            at += here.Z < -47.6f ? 1 : 0;
        }
        else if (what == "pad" ? here is { X: > 24f, Y: < 5.8f and > 5f } : MathF.Abs(here.X - x) < 0.7f && MathF.Abs(here.Z - z) < 0.7f)
        {
            (at, stuck) = (at + 1, 0);
        }
        else if (what == "hop")
        {
            hop = MathF.Abs(here.Z - z) is < 3.2f and > 2f && StarterGame.Get<bool>(marble, "Grounded");
            quick = 4.5f;
        }
        else if (what == "pad")
        {
            x = here.Y > 2.7f ? 28.5f : x;
        }

        var wish = Vector2.ClampMagnitude(new Vector2(x - here.X, z - here.Z) * 2.5f, quick) - new Vector2(speed.X, speed.Z);
        Key[] keys = [.. new[] { (wish.X > 0.5f, Key.D), (wish.X < -0.5f, Key.A), (wish.Y < -0.5f, Key.W), (wish.Y > 0.5f, Key.S), (hop, Key.Space) }.Where(k => k.Item1).Select(k => k.Item2)];
        return keys;
    }

    /// <summary>Away from what is near, and not into a corner.</summary>
    private static Key[] FightersSteps(StarterGame game)
    {
        var at = (Vector2)game.One("Player").Transform.Position;
        var way = -at * 0.08f;
        foreach (var threat in s_enemies.SelectMany(game.All))
        {
            var from = at - (Vector2)threat.Transform.Position;
            way += from.Normalized * (6f / MathF.Max(0.5f, from.SqrMagnitude)) + (from.Normalized.Perpendicular * 0.1f);
        }

        return [.. new[] { (way.X > 0.15f, Key.D), (way.X < -0.15f, Key.A), (way.Y > 0.15f, Key.W), (way.Y < -0.15f, Key.S) }.Where(k => k.Item1).Select(k => k.Item2)];
    }

    [Fact]
    public async Task Platformer_JumpsUpAWall_ItIsPressedAgainst()
    {
        using var game = await StarterGame.CreateAsync("platformer-2d");
        game.Frames(1, Key.Enter);
        game.Frames(2);
        game.RequestLoad("Scenes/Level2.brls");
        game.Frames(3);
        Assert.Equal(("Playing", "Level2"), (game.State, game.Scene.Name));
        var player = game.One("Player");
        player.Transform.Position = new Vector3(78.4f, 0.52f, 0f); // before a step of two rows of tiles
        game.Frames(40, Key.Right);
        Assert.InRange(player.Transform.Position.X, 78.6f, 78.8f);
        game.Frames(40, Key.Right, Key.Space);
        Assert.True(player.Transform.Position.X > 79f && player.Transform.Position.Y > 2f, $"at {player.Transform.Position}");
    }

    /// <summary>Holds right, jumps over what is in the way and at the end of the ground, and waits for platforms.</summary>
    private static Key[] RunnersKeys(StarterGame game)
    {
        // Right after a level was loaded its scripts have not started: the game still says Title.
        if (game.State != "Playing" || game.All("Player").FirstOrDefault() is not { } player)
        {
            return [];
        }

        var at = player.Transform.Position;
        var ground = game.Scene.Find("Ground")!.GetComponent<Tilemap>()!;
        var velocity = StarterGame.Get<Vector2>(player, "Velocity");
        var grounded = StarterGame.Get<bool>(player, "Grounded");
        var row = (int)MathF.Floor(at.Y + 0.1f);
        bool Solid(float x, int y) => ground.GetTile((int)MathF.Floor(x), y) >= 0;
        bool Floor(float x) => Enumerable.Range(1, 4).Any(d => Solid(x, row - d));
        float NextFloor() => Enumerable.Range(1, 60).Select(i => i * 0.25f).FirstOrDefault(d => Floor(at.X + d), 99f);

        // A gap too wide to jump has a platform going through it.
        var platform = game.All("MovingPlatform2D").Select(p => p.Transform.Position).Where(p => MathF.Abs(p.X - at.X) < 6f).OrderBy(p => MathF.Abs(p.X - at.X)).Cast<Vector3?>().FirstOrDefault();
        bool Wide(float from) => Enumerable.Range(0, 20).All(i => !Floor(from + (i * 0.25f)));
        Key[] To(float x, params Key[] also) => at.X < x - 0.3f ? [Key.Right, .. also] : at.X > x + 0.3f ? [Key.Left, .. also] : also;

        var over = !Floor(at.X - 0.25f) && !Floor(at.X + 0.25f);
        if (!grounded)
        {
            return over && platform is { } below && NextFloor() > 2.5f ? To(below.X, Key.Space) : velocity.Y > 0f ? [Key.Right, Key.Space] : [Key.Right];
        }

        if (over && platform is { } riding)
        {
            return NextFloor() < 4.6f && riding.Y > -1.5f ? [Key.Right, Key.Space] : To(riding.X);
        }

        if (!Floor(at.X + 0.6f))
        {
            return !Wide(at.X + 0.6f) ? [Key.Right, Key.Space]
                : platform is { } coming && MathF.Abs(coming.Y - row) < 1.2f ? coming.X - at.X < 2.4f ? [Key.Right] : coming.X - at.X < 4.5f ? [Key.Right, Key.Space] : [] : [];
        }

        var wall = Solid(at.X + 0.9f, row);
        var spikes = game.Scene.Find("Spikes")?.GetComponent<Tilemap>() is { } s && Enumerable.Range(1, 3).Any(d => s.GetTile((int)MathF.Floor(at.X + (d * 0.4f)), row) >= 0);
        var slime = game.All("Slime").Any(e => e.Transform.Position.X - at.X is > 0f and < 2.2f && MathF.Abs(e.Transform.Position.Y - at.Y) < 1f);
        return wall || spikes || slime ? [Key.Right, Key.Space] : [Key.Right];
    }

    [Fact]
    public async Task TasksApp_AddsSearchesTicksRemovesAndRemembers()
    {
        Save.SetFolder(null);
        using var app = await StarterGame.CreateAsync("tasks-app");
        app.Frames(40);
        var ui = UISystem.For(app.Scene)!.Contexts.Single();
        IEnumerable<UIElement> All() => ui.Root.Descendants();
        string[] Titles() => [.. All().OfType<Widgets.Checkbox>().Select(c => c.Parent!.Children.OfType<Widgets.Label>().First().Text)];
        Widgets.TextField Field(string name) => All().OfType<Widgets.TextField>().Single(f => f.Name == name);
        void Click(UIElement on)
        {
            app.Frames(1, i => i.SetMousePosition(on.Bounds.Center));
            app.Frames(1, i => i.SetMouseButton(MouseButton.Left, true));
            app.Frames(30, i => i.SetMouseButton(MouseButton.Left, false));
        }

        Assert.Equal(4, Titles().Length);
        Click(Field("New task"));
        Field("New task").Text = "Water the plants";
        app.Frames(1, Key.Enter);
        app.Frames(30);
        Assert.Equal(("Water the plants", 5, ""), (Titles()[0], Titles().Length, Field("New task").Text));

        Click(All().OfType<Widgets.Checkbox>().First());
        Assert.Contains("Water the plants", Titles()[3..]); // done ones are last
        Field("Search").Text = "PLANTS";
        app.Frames(30);
        Assert.Equal(["Water the plants"], Titles());
        Click(All().OfType<Widgets.Button>().Single(b => b.Tooltip == "Remove"));
        Assert.Empty(Titles());
        Field("Search").Text = "";
        ui.SetFocus(null);
        app.Frames(2, Key.ControlLeft);
        app.Frames(1, Key.ControlLeft, Key.Z);
        app.Frames(30);
        Assert.Contains("Water the plants", Titles());

        app.RequestLoad(app.Project.StartupScene); // as starting it again
        app.Frames(40);
        ui = UISystem.For(app.Scene)!.Contexts.Single();
        Assert.Contains("Water the plants", Titles());
        Click(ui.Root.Find("Ideas")!);
        Assert.Equal(["Change this app: its code is in Scripts"], Titles());
        Save.SetFolder(null);
    }

    /// <summary>Plays the role-playing game as somebody who takes the first answer everywhere and walks the shortest way.</summary>
    [Fact]
    public async Task Rpg_IsPlayedToItsEnd_ThenLost_AndTakenUpAgain()
    {
        Save.SetFolder(null); // forget what another test kept
        using var game = await StarterGame.CreateAsync("rpg-2d");
        game.Frames(5);
        Assert.Equal("Title", game.State);
        Assert.Equal(["en", "pl"], Language.All);
        Assert.Equal(("English", "Polski"), (Language.NameOf("en"), Language.NameOf("pl")));
        Language.Current = "en";
        Tap(game, Key.Enter);
        game.Frames(60);
        Assert.Equal(("Watching", "Village"), (game.State, game.Scene.Name)); // the opening plays, and the hero stands still
        Assert.StartsWith("Every night", Cutscene.CaptionIn(game.Scene), StringComparison.Ordinal);
        Tap(game, Key.Escape);
        game.Frames(2);
        Assert.Equal("Playing", game.State);

        Talk(game, "Gate"); // locked, and nothing happens
        Assert.Equal(0, StoryOf("gate_open"));
        Talk(game, "Elder Wren");
        Talk(game, "Bram");
        Talk(game, "Ida");
        Assert.Equal((1, 1, 1), (StoryOf("met_elder"), StoryOf("met_bram"), StoryOf("sword")));

        Leave(game, "To the Forest", "Forest");
        Hearts(game).SetValue(null, 60); // this player runs into things
        Talk(game, "Mushroom");
        Talk(game, "Chest");
        Talk(game, "Mushroom 2");
        Talk(game, "Mushroom 3");
        Assert.Equal((3, 1), (StoryOf("mushroom"), StoryOf("more_hearts")));
        Assert.True(game.Scene.Find("Open Chest")!.GetComponent<SpriteRenderer>()!.Enabled);
        Assert.False(game.Scene.Find("Mushroom")!.GetComponent<SpriteRenderer>()!.Enabled);

        Leave(game, "To the Village", "Village");
        Talk(game, "Bram");
        Assert.Equal((0, 1), (StoryOf("mushroom"), StoryOf("key")));
        Talk(game, "Gate");
        Leave(game, "To the Cave", "Cave");
        Talk(game, "Ember"); // the bot fights whatever is in the way
        if (StoryOf("ember") == 0)
        {
            Assert.Equal(0, StoryOf("guard_gone"));
            var (way, ember) = ((Vector2)game.Scene.Find("To the Village")!.Transform.Position, (Vector2)game.Scene.Find("Ember")!.Transform.Position);
            for (var i = 0; i < 40 && StoryOf("guard_gone") == 0; i++)
            {
                Hearts(game).SetValue(null, 60); // it plays the story, not the fight
                // Away from the ember first: beside it the key talks and does not hit. The guard comes along.
                Walk(game, () => way, Vector2.Distance(way, ember) - 2.5f, () => StoryOf("guard_gone") > 0, "the open");
                Fight(game, 120, onTheWay: true);
            }

            if (StoryOf("ember") == 0) // not taken in the fight
            {
                Talk(game, "Ember");
            }
        }

        Assert.Equal((1, 1), (StoryOf("guard_gone"), StoryOf("ember")));
        Leave(game, "To the Village", "Village");
        Talk(game, "Lantern");
        game.Frames(60 * 6);
        Assert.Equal("Won", game.State);
        Assert.True(game.Scene.FindObjectsOfType<GlobalLight2D>().Single().Intensity > 0.95f); // it is light again

        Tap(game, Key.Enter);
        game.Frames(60 * 11); // this time the opening is watched to its end
        Assert.Equal(("Playing", 0), (game.State, StoryOf("ember")));

        // The new game: lost in the forest, and taken up again there.
        Talk(game, "Ida");
        Hearts(game).SetValue(null, 1);
        Leave(game, "To the Forest", "Forest");
        var hero = game.One("Hero");
        game.Scene.RunGameCode(() => hero.GetType().GetMethod("Hurt")!.Invoke(hero, [Vector2.Zero]), "test", "Hurt", "Hero");
        Assert.Equal("Lost", game.State);
        game.Frames(2);
        Tap(game, Key.Enter);
        game.Frames(3);
        Assert.Equal(("Playing", "Forest", 1), (game.State, game.Scene.Name, StoryOf("sword")));
        Assert.Equal(3, Hearts(game).GetValue(null));
    }

    private static int StoryOf(string name) => Story.Get(name);

    private static PropertyInfo Hearts(StarterGame game) => game.One("Game").GetType().Assembly.GetTypes().Single(t => t.Name == "Journey").GetProperty("Hearts")!;

    private static void Tap(StarterGame game, Key key)
    {
        game.Frames(1, key);
        game.Frames(1);
    }

    private static void Talk(StarterGame game, string who)
    {
        var talker = game.Scene.Find(who)!;
        var reach = StarterGame.Get<float>(talker.Components.Single(c => c.GetType().Name == "Talker"), "Reach");
        for (var tries = 0; tries < 10 && game.State == "Playing"; tries++) // a shadow may push the player away just then
        {
            Walk(game, () => (Vector2)talker.Transform.Position, reach - 0.15f, () => false, who);
            for (var i = 0; i < 10 && game.State == "Playing"; i++)
            {
                Tap(game, Key.Space);
            }
        }

        Assert.True(game.State == "Talking", $"{who} says nothing");
        for (var i = 0; i < 200 && game.State == "Talking"; i++)
        {
            Tap(game, Key.Space);
        }

        Assert.True(game.State == "Playing", $"{who} never stops talking");
    }

    private static void Leave(StarterGame game, string exit, string scene)
    {
        var way = (Vector2)game.Scene.Find(exit)!.Transform.Position;
        Walk(game, () => way, 0f, () => game.Scene.Name == scene, exit);
        game.Frames(3);
        Assert.Equal("Playing", game.State);
    }

    /// <summary>Goes at the nearest shadow and hits it, for some frames.</summary>
    /// <param name="onTheWay">Leaves whoever stands near alone: the key that hits also talks and takes, and that is for <see cref="Talk"/>.</param>
    private static void Fight(StarterGame game, int frames, bool onTheWay = false)
    {
        for (var i = 0; i < frames && game.State == "Playing" && game.All("Shadow").Any(); i++)
        {
            var hero = game.One("Hero");
            var here = (Vector2)hero.Transform.Position;
            var way = (Vector2)game.All("Shadow").MinBy(s => Vector2.Distance((Vector2)s.Transform.Position, here))!.Transform.Position - here;
            var toward = Toward(way.Magnitude < 3f ? way : NextStep(game, here, here + way) - here, 0.2f); // around the walls
            var hits = i % 6 == 0 && !(onTheWay && hero.GetType().GetProperty("Near")!.GetValue(hero) is not null);
            game.Frames(1, hits ? [Key.Space, .. toward] : toward);
        }

        while (game.State == "Talking")
        {
            Tap(game, Key.Space);
        }
    }

    private static Key[] Toward(Vector2 way, float least) =>
        [.. new[] { (way.X > least, Key.D), (way.X < -least, Key.A), (way.Y > least, Key.W), (way.Y < -least, Key.S) }.Where(k => k.Item1).Select(k => k.Item2)];

    private static void Walk(StarterGame game, Func<Vector2> to, float near, Func<bool> there, string name)
    {
        var fought = -60;
        for (var frame = 0; frame < 60 * 90; frame++)
        {
            if (there() || (near > 0f && Vector2.Distance((Vector2)game.One("Hero").Transform.Position, to()) < near))
            {
                return;
            }

            Assert.Equal("Playing", game.State);
            if (StoryOf("more_hearts") > 0)
            {
                Hearts(game).SetValue(null, 60); // a heart it picks up on the way cuts them to what a player may have
            }

            var here = (Vector2)game.One("Hero").Transform.Position;
            if (frame - fought > 30 && StoryOf("sword") > 0 && game.All("Shadow").Any(s => Vector2.Distance((Vector2)s.Transform.Position, here) < 1.7f))
            {
                Fight(game, 30, onTheWay: true);
                fought = frame; // then on for a while: this one may be behind a wall
                continue;
            }

            game.Frames(1, Toward(NextStep(game, here, to()) - here, 0.12f));
        }

        Assert.Fail($"no way to {name} in {game.Scene.Name}, stuck at {game.One("Hero").Transform.Position}");
    }

    /// <summary>The middle of the next cell on the shortest way there; the place itself when it is near.</summary>
    private static Vector2 NextStep(StarterGame game, Vector2 from, Vector2 to)
    {
        var solid = game.Scene.Find("Solid")!.GetComponent<Tilemap>()!;
        var (start, goal) = (solid.WorldToCell(from), solid.WorldToCell(to));
        if (Vector2.Distance(from, to) < 1f)
        {
            return to;
        }

        var closed = game.Scene.FindObjectsOfType<BoxCollider2D>().Where(b => b.IsActiveAndEnabled && !b.IsTrigger)
            .SelectMany(b => new[] { -0.45f, 0.45f }.Select(side => solid.WorldToCell((Vector2)b.Transform.Position + b.Offset + new Vector2(b.Size.X > 1f ? side : 0f, 0f)))).ToHashSet();
        var after = new Dictionary<(int, int), (int X, int Y)> { [goal] = goal };
        var next = new Queue<(int X, int Y)>([goal]);
        while (next.TryDequeue(out var cell) && cell != start)
        {
            foreach (var beside in new[] { (cell.X + 1, cell.Y), (cell.X - 1, cell.Y), (cell.X, cell.Y + 1), (cell.X, cell.Y - 1) })
            {
                if (beside == start || (solid.GetTile(beside.Item1, beside.Item2) < 0 && !closed.Contains(beside) && beside.Item1 is >= 0 and < 40 && beside.Item2 is >= 0 and < 30 && !after.ContainsKey(beside)))
                {
                    after.TryAdd(beside, cell);
                    if (after[beside] == cell)
                    {
                        next.Enqueue(beside);
                    }
                }
            }
        }

        return after.TryGetValue(start, out var step) ? new Vector2(step.X + 0.5f, step.Y + 0.65f) : to;
    }
}

// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Mathematics;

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
        var platform = game.All("MovingPlatform").Select(p => p.Transform.Position).Where(p => MathF.Abs(p.X - at.X) < 6f).OrderBy(p => MathF.Abs(p.X - at.X)).Cast<Vector3?>().FirstOrDefault();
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
}

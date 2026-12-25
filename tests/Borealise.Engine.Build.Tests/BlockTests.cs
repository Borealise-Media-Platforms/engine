// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Reflection;
using Borealise.Engine.Build.Blocks;
using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Build.Tests;

/// <summary>Objects made of blocks: every block becomes C# that compiles, and a small game of them is played.</summary>
[Collection("Starter games")] // each compiles scripts: one after the other
public sealed class BlockTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-blocks-").FullName;
    private int _id;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private JObject B(string type, params (string Name, object Value)[] parts)
    {
        var block = new JObject { ["type"] = type, ["id"] = $"b{++_id}" };
        foreach (var (name, value) in parts)
        {
            if (value is JObject extra && name == "extraState")
            {
                block[name] = extra;
            }
            else if (value is JObject inner)
            {
                (block["inputs"] ??= new JObject())[name] = new JObject { ["block"] = inner };
            }
            else
            {
                (block["fields"] ??= new JObject())[name] = name == "VAR" ? new JObject { ["id"] = (string)value } : JToken.FromObject(value);
            }
        }

        return block;
    }

    private JObject N(double number) => B("math_number", ("NUM", number));

    private JObject S(string text) => B("text", ("TEXT", text));

    private JObject Me => B("be_me");

    private static JObject Then(params JObject[] blocks)
    {
        for (var i = blocks.Length - 1; i > 0; i--)
        {
            blocks[i - 1]["next"] = new JObject { ["block"] = blocks[i] };
        }

        return blocks[0];
    }

    private static string File(params JObject[] stacks) => new JObject
    {
        ["blocks"] = new JObject { ["blocks"] = new JArray(stacks.Cast<object>().ToArray()) },
        ["variables"] = new JArray(new[] { ("points", "Game"), ("speed", ""), ("words", "Text"), ("list", "Numbers"), ("names", "Texts"), ("życie 2", "") }.Select(v => new JObject { ["id"] = v.Item1, ["name"] = v.Item1, ["type"] = v.Item2 }).Cast<object>().ToArray()),
    }.ToString();

    private GameProject Project()
    {
        var engine = EngineLocation.FindRoot();
        return GameProject.Load(ProjectTemplates.Create(ProjectTemplates.List(EngineLocation.TemplatesDirectory(engine)).Single(t => t.Id == "empty-2d"), "Blocky", Path.Combine(_root, "Blocky"), engine));
    }

    private static async Task<ComponentRegistry> CompileAsync(GameProject project)
    {
        var registry = EngineModuleSet.CreateRegistry();
        var code = await DevelopmentScripts.LoadAsync(project, registry, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(code.Succeeded, string.Join("\n", code.Diagnostics));
        Assert.DoesNotContain(code.Diagnostics, d => !d.ToString().Contains("MSB3026", StringComparison.Ordinal)); // no warnings either
        return registry;
    }

    private static void Save(BlockPage page, string name, string file) => Assert.Equal("[]", page.Answer("PUT", "file", name, file)!["problems"]!.ToString(Newtonsoft.Json.Formatting.None));

    [Fact]
    public async Task EveryBlock_AndTheGamesOwn_CompilesWithoutAWarning()
    {
        var project = Project();
        using var page = BlockPage.Start(project);
        var number = 0;
        object? Sample(JObject arg) => arg switch
        {
            _ when arg["thing"] is not null => "Coin",
            _ when arg["asset"] is not null => "7e000000-0000-4000-8000-000000000001",
            _ when arg["pick"] is JArray pick => (string)pick[0]![0]!,
            _ when arg["num"] is { } n => (double)n,
            _ when arg["text"] is JArray text => (string)text[0]!,
            _ when arg["do"] is not null => B("be_timer_set"),
            _ when arg["var"] is { } variable => (variable is JArray many ? (string)many[0]! : (string)variable!) switch { "Game" => "points", "Text" => "words", _ => "list" },
            _ => (string?)arg["in"] switch { "Text" => S("a \"b\" {N}"), "Bool" => B("logic_boolean", ("BOOL", "TRUE")), "Object" => Me, _ => N(2) },
        };

        var stacks = new List<JObject>();
        foreach (var row in BlockCompiler.Table.OfType<JObject>())
        {
            var type = (string)row["type"]!;
            var block = B(type, [.. (row["args"] as JObject ?? []).Properties().Select(a => (a.Name, Sample((JObject)a.Value)!))]);
            var written = (string)row["kind"]! == "value" ? B("be_write", ("TEXT", block), ("PLACE", "top"), ("N", N(20))) : block;
            stacks.Add((string)row["kind"]! == "hat" ? Then(block, B("be_timer_set"))
                : type == "be_other" ? Then(B("be_touch_any"), written)
                : type == "be_made" ? Then(B("be_start"), B("be_make", ("A", "7e000000-0000-4000-8000-000000000001"), ("X", N(1)), ("Y", N(1)), ("DO", written)))
                : Then(B("be_start"), written));
            number++;
        }

        Assert.InRange(number, 80, 200);
        Assert.Equal(number, BlockCompiler.Table.Select(r => (string)r["type"]!).Distinct().Count());
        Save(page, "Everything", File([.. stacks]));

        var scripts = Path.GetDirectoryName(BlockPage.Folder(project))!;
        System.IO.File.WriteAllText(Path.Combine(scripts, "Door.cs"), """
            using Borealise.Engine;
            namespace MyGame;
            public sealed class Door : Component
            {
                [Block("open the door, %speed fast")]
                public void Open(float speed) => Speed += speed;
                [Block("how far the door is open")]
                public float Far() => Speed;
                [Block("the sum of %a and %b")]
                public static int Sum(int a, int b) => a + b;
                public float Speed;
            }
            """);
        var known = page.Answer("GET", "project", "", "")!;
        Assert.Contains("Main Camera", known["things"]!.Values<string>());
        Assert.Equal(["be_own_Door_Far", "be_own_Door_Open", "be_own_Door_Sum"], known["table"]!.Where(r => (string?)r["cat"] == "mine").Select(r => (string)r["type"]!).Order());
        Save(page, "Owner", File(Then(B("be_start"), B("be_own_Door_Open", ("O", Me), ("PA", B("be_own_Door_Sum", ("PA", N(1)), ("PB", N(2))))), B("variables_set", ("VAR", "życie 2"), ("VALUE", B("be_own_Door_Far", ("O", Me)))))));
        var registry = await CompileAsync(project);
        var owner = registry.Types.Values.Single(t => t.Name == "Owner");
        Assert.Contains("MyZycie2", owner.GetFields().Select(f => f.Name));
        Assert.Empty(BlockPage.CompileAll(project));
    }

    [Fact]
    public async Task AGameOfBlocks_IsPlayed()
    {
        var project = Project();
        using (var page = BlockPage.Start(project))
        {
            // A player that steers, collects coins and says so; a coin that waits, glides and counts; a counter with a loop and a block of its own.
            Save(page, "Hero", File(
                Then(B("be_start"), B("be_speed_x", ("O", Me), ("N", N(3)))),
                Then(B("be_touch", ("NAME", "Coin")), B("be_remove", ("O", B("be_other"))), B("be_game_change", ("VAR", "points"), ("V", N(5))), B("be_send", ("MSG", "got one"))),
                Then(B("be_when", ("COND", B("logic_compare", ("OP", "GTE"), ("A", B("be_game_get", ("VAR", "points"))), ("B", N(10))))), B("be_text_set", ("VAR", "words"), ("V", B("text_join", ("extraState", new JObject { ["itemCount"] = 2 }), ("ADD0", S("won with ")), ("ADD1", B("be_game_get", ("VAR", "points")))))))));
            Save(page, "Judge", File(
                Then(B("be_message", ("MSG", "got one")), B("procedures_callnoreturn", ("extraState", new JObject { ["name"] = "later" }), ("ARG0", N(2)))),
                B("procedures_defnoreturn", ("NAME", "later"), ("extraState", new JObject { ["params"] = new JArray(new JObject { ["name"] = "how much", ["id"] = "in" }) }), ("STACK", Then(B("be_wait", ("N", N(0.5))), B("controls_repeat_ext", ("TIMES", N(3)), ("DO", B("math_change", ("VAR", "speed"), ("DELTA", B("variables_get", ("VAR", "in"))))))))),
                Then(B("be_start"), B("be_forever", ("DO", Then(B("be_list_add", ("V", N(1)), ("VAR", "list")), B("be_wait", ("N", N(0.25)))))))));
        }

        var registry = await CompileAsync(project);
        Type Type(string name) => registry.Types.Values.Single(t => t.FullName == "Blocks." + name);
        var scene = new Scene { RethrowScriptExceptions = true };
        GameObject At(string name, float x)
        {
            var made = scene.CreateGameObject(name);
            made.Transform.Position = new Vector3(x, 0f, 0f);
            made.AddComponent<BoxCollider2D>();
            return made;
        }

        var hero = At("Hero", 0f);
        hero.AddComponent<Rigidbody2D>().GravityScale = 0f;
        hero.AddComponent(Type("Hero"));
        foreach (var coin in new[] { At("Coin", 3f), At("Coin 2", 6f), At("Stone", 1.5f) })
        {
            coin.GetComponent<BoxCollider2D>()!.IsTrigger = true;
        }

        var judge = scene.CreateGameObject("Judge").AddComponent(Type("Judge"));
        scene.Start();
        for (var frame = 1; frame <= 180; frame++)
        {
            scene.FixedUpdate(1f / 60f);
            scene.Update(new FrameTime(1f / 60f, 1f / 60f, frame / 60f, frame / 60f, frame));
        }

        Assert.Null(scene.Find("Coin"));
        Assert.Null(scene.Find("Coin 2"));
        Assert.NotNull(scene.Find("Stone"));
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        Assert.Equal("won with 10", Type("Hero").BaseType!.GetMethod("GetText", Hidden)!.Invoke(null, ["words"]));
        Assert.Equal(12f, Type("Judge").GetField("MySpeed")!.GetValue(judge)); // twice three times two
        Assert.InRange(((List<float>)Type("Judge").GetField("ListList", Hidden)!.GetValue(judge)!).Count, 9, 13);
    }

    /// <summary>The template made only of blocks: its scripts are what its blocks become today, and it can be won.</summary>
    [Fact]
    public async Task TheTemplateOfBlocks_IsUpToDate_AndRunToItsFlag()
    {
        using var game = await StarterGame.CreateAsync("blocks-2d");
        var folder = BlockPage.Folder(game.Project);
        var before = Directory.GetFiles(folder, "*.cs").ToDictionary(f => f, System.IO.File.ReadAllText);
        Assert.Empty(BlockPage.CompileAll(game.Project));
        Assert.All(before, f => Assert.True(f.Value.ReplaceLineEndings("\n") == System.IO.File.ReadAllText(f.Key).ReplaceLineEndings("\n"), $"{Path.GetFileName(f.Key)} is old: scripts/starter-games/blocks.py says how to write it again"));

        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        var hero = game.One("Hero").GetType();
        float Get(string name) => (float)hero.BaseType!.GetMethod("Get", Hidden)!.Invoke(null, [name])!;
        game.Frames(60);
        Assert.Equal((0f, 3f), (Get("points"), Get("lives")));

        var story = new List<string>();
        var (lives, held) = (3f, 0);
        for (var frame = 0; frame < 60 * 60 && game.Loads == 0; frame++)
        {
            var at = game.One("Hero").Transform.Position;
            if (Get("lives") < lives)
            {
                story.Add($"hurt, {Get("lives")} lives left");
                hero.BaseType!.GetMethod("Set", Hidden)!.Invoke(null, ["lives", 9f]); // this player runs into things
            }

            lives = Get("lives");
            var ahead = game.All("Slime").Any(s => s.Transform.Position.X - at.X is > 0f and < 2.2f && at.Y < 1.5f);
            var hole = at.X is > 22.6f and < 23.6f or > 30.5f and < 31.6f or > 53.4f and < 54.6f; // spikes, the gap, spikes
            held = (ahead || hole) && held == 0 ? 2 : Math.Max(held - 1, 0);
            game.Frames(1, held == 2 ? [Key.Right, Key.Space] : [Key.Right]);
        }

        Assert.True(game.Loads == 1, $"at {game.One("Hero").Transform.Position}; {string.Join("; ", story)}"); // the flag starts it again
        Assert.True(Get("best") > 0f, "nothing was collected");
    }

    [Fact]
    public void WhatIsWrong_IsSaidAtItsBlock_AndTheOldScriptStays()
    {
        using var page = BlockPage.Start(Project());
        Assert.All(page.Answer("GET", "project", "", "")!["table"]!, row => Assert.NotNull((string?)row["en"])); // a project without scripts of its own
        Save(page, "Thing", File(Then(B("be_start"), B("be_timer_set"))));
        var before = page.Answer("GET", "file", "Thing", "")!["code"];
        var bad = B("be_other");
        var answer = page.Answer("PUT", "file", "Thing", File(Then(B("be_start"), B("be_remove", ("O", bad)))))!;
        Assert.Equal((string)bad["id"]!, Assert.Single(answer["problems"]!)["block"]);
        Assert.Equal(before, page.Answer("GET", "file", "Thing", "")!["code"]);
        Assert.Null(page.Answer("GET", "file", "../Thing", ""));
        Assert.NotNull(page.Answer("DELETE", "file", "Thing", ""));
        Assert.Null(page.Answer("GET", "file", "Thing", ""));
    }
}

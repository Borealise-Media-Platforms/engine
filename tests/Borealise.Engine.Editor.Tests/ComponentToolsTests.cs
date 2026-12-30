// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Tests;

public sealed class Wave
{
    public string Enemy = "slime";
    public int Count = 3;
    public WaveTiming Timing;
}

public struct WaveTiming
{
    public float Delay;
    public long Seed;
}

public sealed class Waves : Component
{
    public Wave First = new();
    public List<Wave> Later = [];
    public GameObject? Goal;
    public bool Ends;

    [ShowWhen(nameof(Ends), true)]
    public int Last = 10;
}

public sealed class ComponentToolsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-tools-").FullName;
    private readonly EditorSession _session;

    public ComponentToolsTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        Directory.CreateDirectory(Path.Combine(_root, "Scripts", "obj"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), """{ "schemaVersion": 3, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Scripts", "My.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(_root, "Scripts", "obj", "Old.cs"), "namespace Moss; class Old { }");
        File.WriteAllText(Path.Combine(_root, "Scripts", "Things.cs"), """
            using Borealise.Engine;

            namespace Moss.Things;

            // class Nothing is only talked about
            public sealed class Gate : Component
            {
                /// <summary>How wide it opens. In units, as <see cref="Rect.Width"/>.</summary>
                [SerializeField]
                public float Width = 2f;

                public string Key = "";
            }

            [ComponentId("moss.lamp")] public sealed partial class Lamp : Component { }
            """);
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "Game", "startupScene": "Main.brls", "scripts": { "project": "Scripts/My.csproj" } }""");
        _session = new EditorSession(GameProject.Load(_root), Build.EngineModuleSet.CreateRegistry().Register<Waves>());
        _session.OpenScene("Main.brls");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Values_GoToAnotherComponent_AndDefaultsComeBack()
    {
        var (a, b) = (_session.Scene.CreateGameObject("A"), _session.Scene.CreateGameObject("B"));
        var (from, to) = (a.AddComponent<Waves>(), b.AddComponent<Waves>());
        from.First.Count = 9;
        from.Later.Add(new Wave { Enemy = "bat" });
        from.Goal = b;
        var copied = ComponentValues.Copy(from);
        Assert.True(ComponentValues.Fits(copied, to));
        Assert.False(ComponentValues.Fits(copied, b.Transform));
        Assert.Empty(ComponentValues.Paste(copied, to));
        Assert.Equal((9, "bat", b), (to.First.Count, to.Later.Single().Enemy, to.Goal));
        Assert.NotSame(from.First, to.First);

        ComponentValues.Paste(ComponentValues.Defaults(typeof(Waves)), to);
        Assert.Equal((3, 0, null), (to.First.Count, to.Later.Count, to.Goal));

        (a.Transform.LocalPosition, a.Transform.LocalScale) = (new Vector3(1, 2, 3), new Vector3(2, 2, 2));
        ComponentValues.Paste(ComponentValues.Copy(a.Transform), b.Transform);
        Assert.Equal((new Vector3(1, 2, 3), new Vector3(2, 2, 2)), (b.Transform.LocalPosition, b.Transform.LocalScale));
        ComponentValues.Paste(ComponentValues.Defaults(typeof(Transform)), b.Transform);
        Assert.Equal((Vector3.Zero, Vector3.One), (b.Transform.LocalPosition, b.Transform.LocalScale));
    }

    [Fact]
    public void NestedSettings_AreChangedInACopy()
    {
        var members = MemberInspector.GetMembers(typeof(Waves));
        var first = members.Single(m => m.Name == "First");
        Assert.Equal(MemberKind.Object, first.Kind);
        Assert.Equal(MemberKind.Object, members.Single(m => m.Name == "Later").Element!.Kind);
        Assert.Equal(["Enemy", "Count", "Timing"], first.Parts.Select(p => p.DisplayName));
        var timing = first.Parts[2];
        Assert.Equal([MemberKind.Float, MemberKind.Number], timing.Parts.Select(p => p.Kind));

        var wave = new Wave();
        var changed = (Wave)timing.ChangedIn(wave, timing.Parts[0].ChangedIn(wave.Timing, 2.5f))!;
        Assert.Equal((2.5f, 0f, "slime"), (changed.Timing.Delay, wave.Timing.Delay, changed.Enemy));
        Assert.IsType<Wave>(first.NewValue());
    }

    [Fact]
    public void ASettingThatDependsOnAnother_AppliesOnlyWithIt()
    {
        var last = MemberInspector.GetMembers(typeof(Waves)).Single(m => m.Name == "Last");
        Assert.Equal((false, true), (last.Applies(new Waves()), last.Applies(new Waves { Ends = true })));

        var jump = MemberInspector.GetMembers(typeof(Walker2D)).Single(m => m.Name == "WallSlideSpeed");
        Assert.True(jump.Applies(new Walker2D { WallJumps = true }));
        Assert.False(jump.Applies(new Walker2D { WallJumps = true, View = WalkerView2D.Top })); // all of them have to be so
    }

    [Fact]
    public void Classes_AreFoundInTheFiles()
    {
        var classes = ScriptSources.Classes(_session.Project);
        Assert.Equal(["Moss.Things.Gate", "moss.lamp"], classes.Select(c => c.Id));
        Assert.Equal(6, classes[0].Line);
        string[] sources = [File.ReadAllText(classes[0].File)];
        Assert.Equal("How wide it opens. In units, as Width.", MemberDocs.InSource("Gate", "Width", sources));
        Assert.Equal("", MemberDocs.InSource("Gate", "Key", sources));
        var size = MemberInspector.GetMembers(typeof(SpriteRenderer)).Single(m => m.Name == "SortingOrder");
        Assert.NotEqual("", MemberDocs.Of(size, () => []));
    }

    [Fact]
    public void AMissingScript_IsExplained()
    {
        var classes = ScriptSources.Classes(_session.Project);
        ScriptDiagnostic[] errors = [new(ScriptDiagnosticSeverity.Error, "CS1002", "; expected", "/x/Hero.cs", 7)];
        MissingReason Why(string id, ScriptState state) => MissingScripts.Explain(id, state, errors, classes);

        Assert.Contains("being compiled", Why("Moss.Things.Gate", ScriptState.Compiling).Text, StringComparison.Ordinal);
        var broken = Why("Moss.Things.Gate", ScriptState.Failed);
        Assert.Contains("; expected", broken.Text, StringComparison.Ordinal);
        Assert.Equal(("/x/Hero.cs", 7, false), (broken.File, broken.Line, broken.CanCreate));
        Assert.Contains("has to be public", Why("Moss.Things.Gate", ScriptState.Ready).Text, StringComparison.Ordinal);
        Assert.Contains("now called Moss.Things.Gate", Why("Moss.Gate", ScriptState.Ready).Text, StringComparison.Ordinal);
        Assert.True(Why("Moss.Door", ScriptState.Ready).CanCreate);
        Assert.False(Why("Borealise.Engine.MeshRenderer", ScriptState.Ready).CanCreate);
        Assert.False(Why("Blocks.reka", ScriptState.Ready).CanCreate);
    }

    [Fact]
    public void AnotherScript_TakesOverEverywhere_WithTheValues()
    {
        const string id = "Moss.Wave";
        foreach (var name in new[] { "A", "B", "Has one" })
        {
            var o = _session.Scene.CreateGameObject(name);
            if (name == "Has one")
            {
                o.AddComponent<Waves>();
            }
        }

        var scene = JObject.Parse(_session.Serializer.Serialize(_session.Scene));
        foreach (var o in scene["gameObjects"]!)
        {
            ((JArray)o["components"]!).Add(new JObject { ["type"] = id, ["id"] = Guid.NewGuid().ToString(), ["enabled"] = true, ["data"] = new JObject { ["first"] = new JObject { ["count"] = 7 } } });
        }

        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), scene.ToString());
        _session.OpenScene("Main.brls");
        var missing = _session.Scene.Find("A")!.Components.OfType<MissingComponent>().Single();
        Assert.Equal(typeof(Waves), MissingScripts.Closest(id, missing.Data, _session.Registry.Types.Values)[0]);

        Assert.Equal((2, 1), MissingScripts.Use(_session, id, typeof(Waves)));
        var now = _session.Scene.Find("A")!.GetComponent<Waves>()!;
        Assert.Equal((7, missing.Id), (now.First.Count, now.Id));
        Assert.Single(_session.Scene.Find("Has one")!.Components.OfType<MissingComponent>());
        _session.History.Commit();
        _session.History.Undo();
        Assert.Single(_session.Scene.Find("A")!.Components.OfType<MissingComponent>());
    }

    [Fact]
    public void ANewScript_HasFieldsForTheKeptValues()
    {
        var data = JObject.Parse("""{ "speed": 2.5, "coins": 3, "open": true, "name": "x", "at": { "x": 1, "y": 2 }, "tint": { "r": 1, "g": 1, "b": 1, "a": 1 }, "sound": "asset:3a24dc38-df5b-57ae-8fb2-ce5170f9c0a2", "goal": "3a24dc38-df5b-57ae-8fb2-ce5170f9c0a2", "names": ["a"], "steps": [1, 2.5], "main": { "key": "iron", "inner": { "deep": 1 } }, "waves": [{ "count": 1 }, { "count": 2, "boss": true }], "mixed": [1, "a"], "nothing": null }""");
        var file = ScriptTemplates.CreateComponent(_session.Project, "Door", "Moss.Things.Door", MissingScripts.Fields(data));
        var text = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.Contains("namespace Moss.Things;", text, StringComparison.Ordinal);
        foreach (var line in new[] { "float Speed;", "int Coins;", "bool Open;", "string Name = \"\";", "Vector2 At;", "Color Tint;", "AssetRef Sound;", "GameObject? Goal;", "List<string> Names = [];", "List<float> Steps = [];", "MainSettings Main = new();", "List<WavesSettings> Waves = [];" })
        {
            Assert.Contains($"    public {line}\n", text, StringComparison.Ordinal);
        }

        Assert.Contains("""
                public sealed class MainSettings
                {
                    public string Key = "";
                    public MainInnerSettings Inner = new();
                }
            """.ReplaceLineEndings("\n"), text, StringComparison.Ordinal);
        Assert.Contains("        public int Deep;\n", text, StringComparison.Ordinal);
        Assert.Contains("        public int Count;\n        public bool Boss;\n", text, StringComparison.Ordinal); // of all the entries, not only the first
        Assert.Contains("// The scene also has a value \"mixed\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("othing", text, StringComparison.Ordinal);
        Assert.Contains("    public float Speed = 1f;\n\n    public override void Start()", File.ReadAllText(ScriptTemplates.CreateComponent(_session.Project, "Plain")).ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1f, 0f, 0f)]
    [InlineData(0.2f, 0.6f, 0.4f)]
    [InlineData(0.5f, 0.1f, 0.9f)]
    [InlineData(0.4f, 0.4f, 0.4f)]
    public void AColor_GoesThroughThePickerUnchanged(float r, float g, float b)
    {
        var back = Hsv.From(new Color(r, g, b)).ToColor();
        Assert.True(MathF.Abs(back.R - r) + MathF.Abs(back.G - g) + MathF.Abs(back.B - b) < 1e-4f, back.ToString());
        Assert.Equal(new Hsv(0.3f, 0.7f, 0f), Hsv.From(Color.Black, new Hsv(0.3f, 0.7f, 1f)));
    }
}

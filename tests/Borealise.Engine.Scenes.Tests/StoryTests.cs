// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;
using Xunit;

namespace Borealise.Engine.Scenes.Tests;

/// <summary>What has happened, what is said about it, and in which language. All of it is static, so the tests take turns.</summary>
[Collection("Save")]
public sealed class StoryTests : IDisposable
{
    private const string Elder = """
        // the elder
        [met_elder] -> again
        Elder: Are you awake at last?
        * Who are you? -> who
        [sword >= 1] * I have a sword. -> sword
        * Bye. -> end
        == who
        set met_elder
        give mushroom 2
        Elder: I am old: very old.
        -> again
        == again
        take mushroom
        Elder: Good to see {tag}.
        """;

    private readonly Scene _scene = new() { RethrowScriptExceptions = true };
    private long _frame;

    public void Dispose()
    {
        Story.Begin();
        Language.Load([]);
        Save.SetFolder(null);
    }

    private void Run(float seconds)
    {
        for (var i = 0; i < Math.Round(seconds * 100); i++)
        {
            _frame++;
            _scene.Update(new FrameTime(0.01f, 0.01f, _frame * 0.01f, _frame * 0.01f, _frame));
        }
    }

    [Fact]
    public void AConversation_GoesByItsAnswers_AndRemembers()
    {
        var talk = new Conversation(Elder, tag: "Fox");
        Assert.Equal(("Elder", "Are you awake at last?"), (talk.Speaker, talk.Text));
        Assert.Equal([("Who are you?", "who"), ("Bye.", "end")], talk.Answers); // no sword, no word of it
        talk.Answer(0);
        Assert.Equal("I am old: very old.", talk.Text);
        Assert.Equal((1, 2), (Story.Get("met_elder"), Story.Get("mushroom")));
        talk.Next();
        Assert.Equal(("Good to see Fox.", 1), (talk.Text, Story.Get("mushroom")));
        talk.Next();
        Assert.True(talk.Over);

        Assert.Equal("Good to see Fox.", new Conversation(Elder, tag: "Fox").Text); // the next time
        Story.Begin();
        Story.Set("sword");
        talk = new Conversation(Elder);
        Assert.Equal(3, talk.Answers.Count);
        talk.Answer(2);
        Assert.True(talk.Over);
    }

    [Theory]
    [InlineData("-> nowhere")]
    [InlineData("== a\n-> a")]
    [InlineData("what is this")]
    [InlineData("[a b c d] Elder: Hello")]
    [InlineData("")]
    public void AWrongConversation_EndsInsteadOfTheGame(string text) => Assert.True(new Conversation(text, part: text.Contains("== a", StringComparison.Ordinal) ? "a" : "").Over);

    [Theory]
    [InlineData("Elder: I am old: very old.")]
    [InlineData("* Bye. -> end")]
    [InlineData("[not key and mushroom >= 3] -> again")]
    [InlineData("give mushroom 2")]
    [InlineData("set met_elder")]
    [InlineData("take mushroom")]
    [InlineData("// a note")]
    [InlineData("so what")]
    public void ALine_IsWrittenAsItWasRead(string line)
    {
        var read = ConversationLine.Read(line);
        Assert.Equal(line == "so what", read.Kind == ConversationLineKind.Wrong);
        Assert.True(read.Kind == ConversationLineKind.Wrong || read.ToString() == line);
    }

    [Fact]
    public void Conditions_AndKeeping()
    {
        Story.Set("coins", 3);
        Assert.True(Story.Is("coins >= 3 and not key and coins != 2 and coins = 3 and coins < 4"));
        Assert.False(Story.Is("coins > 3"));
        Assert.True(Story.Is(""));
        Assert.Throws<FormatException>(() => Story.Is("coins about 3"));
        Story.Keep("story");
        Story.Begin();
        Assert.False(Story.TakeUp("other"));
        Assert.True(Story.TakeUp("story"));
        Assert.Equal(3, Story.Get("coins"));

        var gate = _scene.CreateGameObject("Gate");
        var (shown, camera) = (gate.AddComponent<ShownWhen>(), gate.AddComponent<Camera>());
        shown.Condition = "not open";
        _scene.Start();
        Assert.True(camera.Enabled);
        Story.Set("open");
        Run(0.01f);
        Assert.False(camera.Enabled);
    }

    [Fact]
    public void ATable_TranslatesWhatIsSaid_AndTheChoiceStays()
    {
        Language.Device = "pl-PL";
        const string Table = "\uFEFFen;pl;de\r\nlanguage name;Polski;Deutsch\r\nElder;Starszy;\r\n\"Good to see {tag}.\";\"Dobrze, że jesteś; {tag}.\";\r\n\"{0} \"\"coins\"\"\";\"{0} monet\";\r\n";
        Assert.Empty(Language.Load([("Texts.csv", Table), ("Dlc/Texts.csv", "en,fr\nElder,Ancien\n")]));
        Assert.Equal(["en", "pl", "de", "fr"], Language.All);
        Assert.Equal(("pl", "Polski", "Français"), (Language.Current, Language.NameOf("pl"), Language.NameOf("fr")));
        Story.Set("met_elder");
        var talk = new Conversation(Elder, tag: "Fox");
        Assert.Equal(("Starszy", "Dobrze, że jesteś; Fox."), (talk.Speaker, talk.Text));
        Assert.Equal("5 monet", Language.Text("{0} \"coins\"", 5));
        Assert.Equal("Bye.", Language.Text("Bye.")); // not in the table

        var version = Language.Version;
        Language.Current = "FR";
        Assert.True(Language.Version > version);
        Assert.Equal("Ancien", Language.Text("Elder"));
        Language.Load([("Texts.csv", Table), ("Dlc/Texts.csv", "en,fr\nElder,Ancien\n")]);
        Assert.Equal("fr", Language.Current);
        Assert.Throws<ArgumentException>(() => Language.Current = "xx");
        Save.Remove("borealise.language");
        Language.Device = "";
        Language.Load([("Texts.csv", Table)]);
        Assert.Equal(("en", "Elder"), (Language.Current, Language.Text("Elder")));
        Assert.Equal(2, Language.Load([("a", "en,en\n"), ("b", "en,pl\n"), ("c", "pl,en\n")]).Count);

        string[][] rows = [["en", "pl"], ["a, b", " \"x\"\ny"]];
        Assert.Equal(rows, Language.ReadTable(Language.WriteTable(rows)));
    }

    private sealed class Walks : Component
    {
        public override void Update() => Transform.Position += new Vector3(1f, 0f, 0f);
    }

    private Cutscene Opening(out GameObject hero, out Camera camera)
    {
        hero = _scene.CreateGameObject("Hero");
        hero.AddComponent<Walks>();
        camera = _scene.CreateGameObject("Camera").AddComponent<Camera>();
        camera.Transform.Position = new Vector3(0f, 0f, -10f);
        var scene = _scene.CreateGameObject("Opening").AddComponent<Cutscene>();
        scene.OnlyOnce = "seen_opening";
        scene.Hold = [hero];
        scene.Steps =
        [
            new CutsceneStep { Action = CutsceneAction.Move, At = 0.5f, Seconds = 1f, Target = hero, Place = new Vector3(4f, 0f, 0f), Ease = Ease.Linear },
            new CutsceneStep { Action = CutsceneAction.Move, At = 1.5f, Seconds = 0.5f, Target = hero, Place = new Vector3(4f, 2f, 0f), Ease = Ease.Linear },
            new CutsceneStep { Action = CutsceneAction.Camera, At = 0f, Seconds = 1f, Target = hero, Number = 3f, Ease = Ease.Linear },
            new CutsceneStep { Action = CutsceneAction.Say, At = 0.2f, Seconds = 0.5f, Text = "Hello" },
            new CutsceneStep { Action = CutsceneAction.Tell, At = 1f, Text = "half" },
            new CutsceneStep { Action = CutsceneAction.Hide, At = 2f },
        ];
        return scene;
    }

    [Fact]
    public void ACutscene_PlaysItsSteps_HoldsThePlayer_AndGoesOnWithTheGame()
    {
        var scene = Opening(out var hero, out var camera);
        var told = new List<string>();
        scene.Happened += told.Add;
        _scene.Start();
        Run(0.3f);
        Assert.True(scene.IsPlaying);
        Assert.Equal(("Hello", 0f), (Cutscene.CaptionIn(_scene), hero.Transform.Position.X));
        Run(0.7f);
        Assert.Equal("", Cutscene.CaptionIn(_scene));
        Assert.InRange(hero.Transform.Position.X, 1.9f, 2.1f);
        Assert.Equal(3f, camera.OrthographicSize, 2);
        Assert.Equal(-10f, camera.Transform.Position.Z);
        Run(1.1f);
        Assert.False(scene.IsPlaying);
        Assert.Equal(["half"], told);
        Assert.Equal((1, false), (Story.Get("seen_opening"), scene.GameObject.ActiveSelf));
        Assert.Equal(2f, hero.Transform.Position.Y, 3);
        Assert.True(hero.Transform.Position.X > 4f); // walks again
    }

    [Fact]
    public void TheEditor_LooksAtAnyMoment_AndPutsEverythingBack()
    {
        var scene = Opening(out var hero, out var camera);
        scene.Begin();
        scene.Look(1.75f);
        Assert.Equal((4f, 1f), (hero.Transform.Position.X, hero.Transform.Position.Y));
        scene.Look(0.75f);
        Assert.Equal((1f, 0f), (hero.Transform.Position.X, hero.Transform.Position.Y));
        scene.PutBack();
        Assert.Equal((0f, 5f, 0f), (hero.Transform.Position.X, camera.OrthographicSize, camera.Transform.Position.X));
        Assert.Equal(0, Story.Get("seen_opening"));
    }

    [Fact]
    public void Steps_AreSavedWithWhomTheyMove()
    {
        var root = _scene.CreateGameObject("Root");
        var hero = _scene.CreateGameObject("Hero", root.Transform);
        var scene = root.AddComponent<Cutscene>();
        scene.Hold = [hero];
        scene.Steps = [new CutsceneStep { Action = CutsceneAction.Say, At = 1f, Seconds = 2f, Target = hero, Text = "Hi", Place = new Vector3(1f, 2f, 3f), Ease = Ease.Back }];
        var serializer = new SceneSerializer(new ComponentRegistry().Register<Transform>().Register<Cutscene>());
        var again = serializer.InstantiatePrefab(serializer.SerializePrefab(root), new Scene("again")).Root.GetComponent<Cutscene>()!;
        var step = Assert.Single(again.Steps);
        Assert.Equal((CutsceneAction.Say, 1f, 2f, "Hi", new Vector3(1f, 2f, 3f), Ease.Back), (step.Action, step.At, step.Seconds, step.Text, step.Place, step.Ease));
        Assert.Equal(("Hero", step.Target), (step.Target?.Name, Assert.Single(again.Hold)));
        Assert.NotSame(hero, step.Target);
    }

    private sealed class Logs(Core.Logging.InMemoryLoggerProvider into) : Microsoft.Extensions.Logging.ILoggerFactory
    {
        public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => into.CreateLogger(categoryName);

        public void AddProvider(Microsoft.Extensions.Logging.ILoggerProvider provider) => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }

    [Fact]
    public void ABadTranslation_ShowsTheOriginal_AndIsNamedOnceInTheLog()
    {
        using var logs = new Core.Logging.InMemoryLoggerProvider(100, Microsoft.Extensions.Logging.LogLevel.Trace);
        var before = GameLog.Factory;
        GameLog.Factory = new Logs(logs);
        try
        {
            Language.Device = "pl";
            Language.Load([("Texts.csv", "en,pl\n{0} coins,{1} monet\n{0} lives,{ zyc\n{0} keys,{0} kluczy }\n{0} days,{0} dni\n")]);
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(("3 coins", "3 lives", "3 keys", "3 dni"), (Language.Text("{0} coins", 3), Language.Text("{0} lives", 3), Language.Text("{0} keys", 3), Language.Text("{0} days", 3)));
            }

            var said = logs.Snapshot().Where(e => e.Message.Contains("translation", StringComparison.Ordinal)).ToList();
            Assert.Equal(3, said.Count);
            Assert.Contains("{1} monet", said[0].Message, StringComparison.Ordinal);
            Assert.Throws<FormatException>(() => Language.Text("{1} of the script's own", 3)); // wrong in every language: the script's mistake
        }
        finally
        {
            GameLog.Factory = before;
        }
    }
}

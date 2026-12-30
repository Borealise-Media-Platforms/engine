// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Build;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;

namespace Borealise.Engine.Editor.Tests;

/// <summary>Conversations as a graph, cutscenes looked at in the scene, and the table of texts to translate.</summary>
public sealed class StoryEditingTests : IDisposable
{
    private const string Elder = "// a note\n[met] -> again\n\nElder: Hello.\n* Who? -> who\n* Bye. -> end\n\n== who\nset met\nElder: Me.\n[met] -> again\n\n== again\nElder: You.\n";
    private readonly string _root = Directory.CreateTempSubdirectory("brls-story-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private GameProject Project()
    {
        Write("Assets/Scenes/Main.brls", """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        Write("Game.brlsproj", """{ "schemaVersion": 1, "name": "Game", "startupScene": "Scenes/Main.brls", "scripts": { "project": "Scripts/Game.csproj" } }""");
        Write("Scripts/Game.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        return GameProject.Load(_root);
    }

    private void Write(string path, string text)
    {
        var full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    [Theory]
    [InlineData(Elder)]
    [InlineData("")]
    [InlineData("Elder: No line at the end")]
    [InlineData("== only\nElder: A part.")]
    [InlineData("Elder: One.\r\n\r\n== two\r\nElder: Two.\r\n")]
    public void AFile_StaysAsItWasWritten(string text)
    {
        var document = new ConversationDocument(text);
        Assert.Equal(text, document.Text);
        Assert.False(document.IsDirty);
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void Parts_LeadToEachOther_AndAreEdited()
    {
        var document = new ConversationDocument(Elder, new Dictionary<string, Vector2> { ["again"] = new(5f, 6f) });
        Assert.Equal(["", "who", "again"], document.Parts.Select(p => p.Name));
        var (top, who, again) = (document.Parts[0], document.Parts[1], document.Parts[2]);
        Assert.Equal([("again", ""), ("who", "Who?"), ("end", "Bye.")], top.Leads);
        Assert.Equal("Elder: Hello.", top.Says);
        Assert.Equal((0f, true, new Vector2(5f, 6f)), (top.Position.X, who.Position.X > 0f, again.Position));
        Assert.Empty(document.Problems);

        document.Rename(again, "later");
        document.Rename(who, "later"); // taken: gets a number
        Assert.Equal(("later", "later2"), (again.Name, who.Name));
        Assert.Contains("[met] -> later\n", top.Text, StringComparison.Ordinal);
        Assert.Contains("* Who? -> later2\n", top.Text, StringComparison.Ordinal);
        document.Commit();

        var gift = document.Add(new Vector2(1f, 2f), "gift");
        ConversationDocument.Lead(top, gift.Name, "A gift?");
        ConversationDocument.SetText(gift, "Elder: Thanks.\n== not a part");
        document.Commit();
        Assert.Contains("* Bye. -> end\n* A gift? -> gift\n\n== later2", document.Text, StringComparison.Ordinal);
        Assert.EndsWith("\n\n== gift\nElder: Thanks.\n// == not a part\n", document.Text, StringComparison.Ordinal);
        Assert.Equal(4, new ConversationDocument(document.Text).Parts.Count);

        document.Remove(gift);
        ConversationDocument.SetText(top, top.Text + "what is this\n");
        Assert.Equal(2, document.Problems.Count);
        document.Undo();
        Assert.Empty(document.Problems);
        document.Undo();
        document.Undo();
        Assert.Equal(Elder, document.Text);
        Assert.False(document.IsDirty);
        document.Redo();
        Assert.Contains("== later2", document.Text, StringComparison.Ordinal);
        Assert.True(document.IsDirty);
    }

    [Fact]
    public void ALookAtACutscene_NeverBecomesAChange()
    {
        var session = new EditorSession(Project(), EngineModuleSet.CreateRegistry());
        session.OpenScene("Scenes/Main.brls");
        var hero = session.Scene.CreateGameObject("Hero");
        var cutscene = session.Scene.CreateGameObject("Opening").AddComponent<Cutscene>();
        cutscene.Steps = [new CutsceneStep { Action = CutsceneAction.Move, Target = hero, Place = new Vector3(8f, 0f, 0f), Ease = Ease.Linear }, new CutsceneStep { Action = CutsceneAction.Say, Text = "Hi" }];
        session.Edited("Edit");
        session.History.Commit();

        session.Preview.Look(cutscene, 0.5f);
        Assert.Equal((4f, "Hi"), (hero.Transform.Position.X, session.Preview.Caption));
        session.Edited("Something else");
        Assert.False(session.History.Commit()); // nothing did change
        Assert.Equal((0f, null), (hero.Transform.Position.X, session.Preview.Shown));

        session.Preview.Look(cutscene, 1f);
        session.SaveScene();
        Assert.Equal(0f, hero.Transform.Position.X);
        Assert.DoesNotContain("\"x\": 4.0", File.ReadAllText(Path.Combine(_root, "Assets/Scenes/Main.brls")), StringComparison.Ordinal);
        session.Preview.Look(cutscene, 9f);
        Assert.Equal(1f, session.Preview.Time);
        session.NewScene();
        Assert.Null(session.Preview.Shown);
    }

    [Fact]
    public void WhatTheGameSays_IsCollectedForTranslating_AndTranslationsStay()
    {
        var project = Project();
        Write("Assets/Dialogs/Elder.txt", Elder);
        Write("Assets/readme.txt", "Not a conversation at all.");
        Write("Assets/Menu.brlsui", """{ "type": "Label", "text": "Welcome", "bind": { "text": "playerName" }, "children": [ { "type": "TextField", "placeholder": "Your name" } ] }""");
        Write("Assets/Scenes/Main.brls", """{ "name": "Main scene", "gameObjects": [ { "components": [ { "data": { "steps": [ { "action": "Say", "text": "Long ago" }, { "action": "Tell", "text": "door opens" } ] } } ] } ] }""");
        Write("Scripts/Game.cs", """
            // "Not This One"
            var play = V.Button("Play", onClick: Go);
            throw new Exception("Something is wrong");
            _hint.Text = "again";
            var words = lost ? "You lost" : $"Points {points}";
            Load("Scenes/Main.brls");
            _coins.Text = Language.Text("{0} coins", 3);
            """);
        var first = TextTable.Update(project, ["en", "pl"]);
        Assert.Equal(("Assets/Texts.csv", 13, 0), (first.File, first.New, first.Unused));
        var file = Path.Combine(_root, "Assets/Texts.csv");
        var rows = Language.ReadTable(File.ReadAllText(file));
        Assert.Equal(["en", "language name", "Elder", "Hello.", "Who?", "Bye.", "Me.", "You.", "Welcome", "Your name", "Long ago", "Play", "again", "You lost", "{0} coins"], rows.Select(r => r[0]));
        Assert.Equal(("pl", 13), Assert.Single(first.Missing));

        File.WriteAllText(file, File.ReadAllText(file).Replace("Hello.,", "Hello.,Witaj.", StringComparison.Ordinal));
        Write("Assets/Dialogs/Elder.txt", Elder.Replace("Bye.", "Farewell.", StringComparison.Ordinal));
        var second = TextTable.Update(project, ["de"]);
        Assert.Equal((14, 1, 1), (second.Texts, second.New, second.Unused));
        Assert.Equal([("pl", 13), ("de", 14)], second.Missing);
        Assert.Contains("Hello.,Witaj.,\n", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => TextTable.Update(project, ["polish language"]));

        Assert.Empty(second.Wrong);
        File.WriteAllText(file, "en,pl,de\n{0} coins,{1} monet,{0} Taler\nA { brace,Klamra {,\n{0} of {1},{1} {,{0}\n");
        Assert.Equal([("pl", "{0} coins"), ("pl", "{0} of {1}")], TextTable.Update(project, []).Wrong); // the second is not a text with values

        File.WriteAllText(file, "en,pl\n[b]Take[/b] it,[b]Weź[/b] to\n[icon=coin] gold,złoto\n");
        Assert.Equal([("pl", "[icon=coin] gold")], TextTable.Update(project, []).OtherMarks);
    }

    [Fact]
    public void WhereTheBoxesStand_StaysInTheMeta()
    {
        Write("Assets/talk.brlss", Elder);
        var assets = Assets.AssetDatabase.OpenForEditing(Path.Combine(_root, "Assets"), Path.Combine(_root, "Library"), EngineImporters.All());
        Assert.True(assets.TryGetGuid("talk.brlss", out var talk));
        var settings = assets.GetSettings(talk);
        settings[ScriptImporter.ConversationPlaces] = new Newtonsoft.Json.Linq.JObject { ["who"] = new Newtonsoft.Json.Linq.JArray(5, 6) };

        Assert.Empty(assets.UpdateSettings(talk, settings));
        Assert.Equal(6, (int)assets.GetSettings(talk)[ScriptImporter.ConversationPlaces]!["who"]![1]!);
    }
}

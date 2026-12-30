// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Runtime;
using Newtonsoft.Json.Linq;

namespace Borealise.Engine.Editor.Tests;

/// <summary>Project Settings: what they write, what they leave alone, and that they never write over somebody else's work.</summary>
public sealed class ProjectSettingsDocumentTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-settings-").FullName;
    private readonly GameProject _project;

    public ProjectSettingsDocumentTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets", "Scenes"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Scenes", "Main.brls"), """{ "schemaVersion": 2, "name": "Main", "gameObjects": [] }""");
        File.WriteAllText(FilePath, """
            {
              "schemaVersion": 2,
              "profile": "2d",
              "name": "2026-12-29",
              "startupScene": "Scenes/Main.brls",
              "window": { "width": 640, "height": 360 },
              "android": { "applicationId": "com.mystudio.mygame" }
            }
            """);
        _project = GameProject.Load(_root);
    }

    private string FilePath => Path.Combine(_root, "Game.brlsproj");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void AChange_IsWritten_AndTheRestStays()
    {
        var document = new ProjectSettingsDocument(_project);
        Assert.Equal(("2026-12-29", 640, true, WindowMode.Windowed), (document.Get<string>("name"), document.Get<int>("window.width"), document.Get<bool>("window.vSync"), document.Get<WindowMode>("window.mode")));
        document.Set("window.width", 800);
        document.Set("window.mode", WindowMode.BorderlessFullscreen);
        document.Set("window.vSync", true); // as without saying it
        document.Set("version", "1.2");
        document.Set("splashScreen.fadeIn", 0.4f);
        Assert.True(document.IsDirty);
        Assert.Equal(ProjectSaved.Saved, document.Save());
        Assert.False(document.IsDirty);
        var json = JObject.Parse(File.ReadAllText(FilePath));
        Assert.Equal(["schemaVersion", "profile", "name", "startupScene", "window", "android", "version"], json.Properties().Select(p => p.Name));
        Assert.Equal(["width", "height", "mode"], json["window"]!.Children<JProperty>().Select(p => p.Name));
        Assert.Equal((800, WindowMode.BorderlessFullscreen, "1.2"), (_project.Window.Width, _project.Window.Mode, _project.Version)); // the open project has them at once
        var again = GameProject.Load(_root);
        Assert.Equal((800, new Version(1, 2, 0), "2026-12-29"), (again.Window.Width, again.NumericVersion, again.Name));
    }

    [Fact]
    public void PhysicsLayers_AreWrittenShort_AndLeaveNoTraceWhenTakenAway()
    {
        var document = new ProjectSettingsDocument(_project);
        document.NameLayer(2, " Bullets ");
        document.LetCollide(2, 2, false);
        document.LetCollide(2, 0, false);
        document.LetCollide(2, 0, false); // said twice
        Assert.Equal(ProjectSaved.Saved, document.Save());
        Assert.Equal("""{"layers":["","","Bullets"],"ignore":[[0,2],[2,2]]}""", JObject.Parse(File.ReadAllText(FilePath))["physics"]!.ToString(Newtonsoft.Json.Formatting.None));
        var layers = GameProject.Load(_root).Physics.ToLayers();
        Assert.Equal(("Default", "Bullets"), (layers.Names[0], layers.Names[2]));
        Assert.False(layers.Collide(2, 0));
        Assert.True(layers.Collide(2, 1));
        Assert.Equal("Bullets", _project.Physics.Layers[2]); // the open project plays with them at once

        document.NameLayer(1, "Bullets");
        Assert.Contains("'Bullets'", Assert.Single(document.Problems).Message, StringComparison.Ordinal);
        document.RemoveLayer(1);
        document.RemoveLayer(2);
        Assert.Equal(ProjectSaved.Saved, document.Save());
        Assert.False(JObject.Parse(File.ReadAllText(FilePath)).ContainsKey("physics"));
    }

    [Theory]
    [InlineData("""{ "ignore": [[0]] }""")]
    [InlineData("""{ "ignore": [[0, 32]] }""")]
    [InlineData("""{ "ignore": [null] }""")]
    [InlineData("""{ "layers": ["A", "A"] }""")]
    public void WrongPhysicsLayers_AreRefused(string physics)
    {
        var json = JObject.Parse(File.ReadAllText(FilePath));
        json["physics"] = JObject.Parse(physics);
        File.WriteAllText(FilePath, json.ToString());
        Assert.Contains("physics", Assert.Throws<Serialization.SerializationException>(() => GameProject.Load(_root)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DrawingLayers_KeepTheirNumbers_AndLeaveNoTraceWhenTakenAway()
    {
        var document = new ProjectSettingsDocument(_project);
        var id = document.NewSortingLayerId();
        document.ChangeSortingLayers(all => all.Insert(0, new SortingLayer(id, "Back")));
        document.ChangeSortingLayers(all => all[1] = all[1] with { SortByY = true });
        Assert.Equal(ProjectSaved.Saved, document.Save());
        var layers = GameProject.Load(_root).Sorting.ToLayers();
        Assert.Equal([new SortingLayer(id, "Back"), new SortingLayer(0, "Default", true)], layers.All);
        Assert.True(layers.Place(id, 50) < layers.Place(0, -50));
        Assert.Equal(id, _project.Sorting.ToLayers()["Back"]); // the open project has them at once

        document.ChangeSortingLayers(all => all[0] = all[0] with { Name = "Default" });
        Assert.Contains("'Default'", Assert.Single(document.Problems).Message, StringComparison.Ordinal);
        document.ChangeSortingLayers(all => all.RemoveAt(0));
        document.ChangeSortingLayers(all => all[0] = all[0] with { SortByY = false });
        Assert.Equal(ProjectSaved.Saved, document.Save());
        Assert.False(JObject.Parse(File.ReadAllText(FilePath)).ContainsKey("sorting"));
    }

    [Theory]
    [InlineData("""{ "layers": [null] }""")]
    [InlineData("""{ "layers": [{ "id": 1, "name": " " }] }""")]
    [InlineData("""{ "layers": [{ "id": 1, "name": "A" }, { "id": 1, "name": "B" }] }""")]
    public void WrongDrawingLayers_AreRefused(string sorting)
    {
        var json = JObject.Parse(File.ReadAllText(FilePath));
        json["sorting"] = JObject.Parse(sorting);
        File.WriteAllText(FilePath, json.ToString());
        Assert.Contains("rawing layer", Assert.Throws<Serialization.SerializationException>(() => GameProject.Load(_root)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATakenBackValue_LeavesNoTrace()
    {
        var before = File.ReadAllText(FilePath);
        var document = new ProjectSettingsDocument(_project);
        document.Set("window.icon", "x.png");
        document.Set("window.icon", null);
        document.Set("loadingScreen.title", "Wait");
        document.Set("loadingScreen.title", "Loading...");
        Assert.False(document.IsDirty);
        Assert.True(JToken.DeepEquals(JObject.Parse(before), JObject.Parse(document.Text)));
        document.Set("window.width", 5);
        document.Revert();
        Assert.Equal(640, document.Get<int>("window.width"));
    }

    [Theory]
    [InlineData("name", " ")]
    [InlineData("version", "1.x")]
    [InlineData("version", "1.2.3.4")]
    [InlineData("window.width", 0)]
    [InlineData("startupScene", "Scenes/Gone.brls")]
    [InlineData("window.icon", "gone.png")]
    public void AWrongValue_IsTold_AndNotWritten(string path, object value)
    {
        var before = File.ReadAllText(FilePath);
        var document = new ProjectSettingsDocument(_project);
        document.Set(path, value);
        Assert.NotEmpty(document.Problems);
        Assert.Equal(ProjectSaved.Refused, document.Save());
        Assert.Equal(before, File.ReadAllText(FilePath));
    }

    [Fact]
    public void AFileThatChangedMeanwhile_IsNotWrittenOver_AndNeitherSideIsLost()
    {
        var document = new ProjectSettingsDocument(_project);
        document.Set("window.width", 800);
        var theirs = File.ReadAllText(FilePath).Replace("360", "400", StringComparison.Ordinal);
        File.WriteAllText(FilePath, theirs);
        Assert.Equal(ProjectSaved.ChangedOutside, document.Save());
        Assert.Equal(theirs, File.ReadAllText(FilePath));
        document.ReadAgain();
        Assert.True(document.IsDirty);
        Assert.Equal(ProjectSaved.Saved, document.Save());
        Assert.Equal((800, 400), (GameProject.Load(_root).Window.Width, GameProject.Load(_root).Window.Height));
    }

    [Fact]
    public void ChangingAStandardProfile_WritesThemAll_ShortAsByHand()
    {
        var document = new ProjectSettingsDocument(_project);
        Assert.False(document.HasOwnProfiles);
        Assert.Equal(3, document.Profiles.Count);
        document.ChangeProfiles(all => all[1].Name = all[1].Name);
        Assert.False(document.IsDirty); // looking at them writes nothing
        document.ChangeProfiles(all => all[1].Name = "shop");
        document.ChangeProfiles(all => all.Add(new BuildProfile { Name = document.FreeProfileName("shop"), Encrypt = false }));
        Assert.Equal(ProjectSaved.Saved, document.Save());
        Assert.Equal(["debug", "shop", "windows", "shop-2"], GameProject.Load(_root).BuildProfiles.Select(p => p.Name == "linux" ? "windows" : p.Name));
        var json = (JArray)JObject.Parse(File.ReadAllText(FilePath))["buildProfiles"]!;
        Assert.Equal(["name", "configuration", "target", "encrypt"], ((JObject)json[3]).Properties().Select(p => p.Name));
        document.ChangeProfiles(all => all[0].Name = "shop");
        Assert.Contains(document.Problems, p => p.Path == "buildProfiles[1].name");
    }

    [Fact]
    public void TheIcon_FollowsItsFile()
    {
        File.WriteAllText(Path.Combine(_root, "Assets", "icon.png"), "");
        var document = new ProjectSettingsDocument(_project);
        document.Set("window.icon", "icon.png");
        document.Save();
        _project.SaveMovedAssets(path => path == "icon.png" ? "Art/icon.png" : null);
        Assert.Equal(("Art/icon.png", "Scenes/Main.brls"), (_project.Window.Icon, _project.StartupScene));
        Assert.Contains("Art/icon.png", File.ReadAllText(FilePath), StringComparison.Ordinal);
        Assert.True(document.ChangedOutside);
    }

    [Fact]
    public void AMemberInOtherLetters_FollowsItsFileToo()
    {
        File.WriteAllText(FilePath, File.ReadAllText(FilePath).Replace("startupScene", "StartupScene", StringComparison.Ordinal));
        _project.SaveMovedAssets(path => path == "Scenes/Main.brls" ? "Levels/Main.brls" : null);
        Assert.Contains("Levels/Main.brls", File.ReadAllText(FilePath), StringComparison.Ordinal);
    }
}

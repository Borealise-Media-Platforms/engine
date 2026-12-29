// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Xunit;

using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.Scenes.Tests;

[Collection("Save")]
public sealed class SaveTests : IDisposable
{
    private readonly string _folder = Path.Combine(Directory.CreateTempSubdirectory("brls-save-").FullName, "Saves");

    public SaveTests() => Save.SetFolder(_folder);

    public void Dispose()
    {
        Save.SetFolder(null);
        Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);
    }

    private sealed class Hero
    {
        public string Name = "";
        public int[] Items = [];
        public float Health { get; set; }
    }

    private void Restart() => Save.SetFolder(_folder);

    [Fact]
    public void ValuesAreThereAgain_AfterARestart()
    {
        Save.Set("best", 120);
        Save.Set("name", "2026-12-25T10:00:00"); // a text that looks like a date stays a text
        Save.Set("hero", new Hero { Name = "Ola", Items = [1, 2], Health = 0.5f });
        Save.Set("gone", 1);
        Save.Remove("gone");
        Restart();
        Assert.Equal((120, "2026-12-25T10:00:00"), (Save.Get("best", 0), Save.Get("name", "")));
        var hero = Save.Get("hero", new Hero());
        Assert.Equal(("Ola", 2, 0.5f), (hero.Name, hero.Items.Length, hero.Health));
        Assert.False(Save.Has("gone"));
        Assert.Equal(7, Save.Get("nothing", 7));
        Assert.Equal(3, Save.Get("name", 3)); // of another kind
    }

    [Fact]
    public void SlotsAreApart_AndAnEmptyOneLeavesNoFile()
    {
        Save.Slot("Game 1").Set("level", 3);
        Save.Set("volume", 0.5f);
        Restart();
        Assert.Equal(["Game 1"], Save.Slots);
        Assert.False(Save.Slot("Game 1").Has("volume"));
        Assert.NotNull(Save.Slot("Game 1").SavedAt);
        Save.Slot("Game 1").Clear();
        Save.Flush();
        Assert.Empty(Save.Slots);
        Assert.Empty(Directory.GetFiles(_folder, "Game 1*"));
        Assert.All(new[] { "../x", "a/b", " x", "", new string('a', 65) }, name => Assert.ThrowsAny<ArgumentException>(() => Save.Slot(name)));
    }

    [Fact]
    public void AGameCanKnow_ThatWhatItSavesIsNotKept()
    {
        Save.Set("best", 1);
        Save.Flush();
        Assert.True(Save.Persists);

        Directory.CreateDirectory(Path.Combine(_folder, "main.save.json.tmp")); // nothing can be written there now
        Save.Set("best", 2);
        Save.Flush();
        Assert.False(Save.Persists);
        Directory.Delete(Path.Combine(_folder, "main.save.json.tmp"));
        Save.Set("best", 3);
        Save.Flush();
        Assert.True(Save.Persists);

        Save.SetPersists(false); // a browser's page with no room
        Assert.False(Save.Persists);
        Save.SetPersists(true);
    }

    [Fact]
    public void ABrokenFile_IsPutAside_AndTheOneBeforeIsUsed()
    {
        Save.Set("best", 1);
        Save.Flush();
        Save.Set("best", 2);
        Save.Flush();
        var file = Path.Combine(_folder, "main.save.json");
        File.WriteAllText(file, "{ \"schemaVersion\": 1, \"val"); // the power went out
        Restart();
        Assert.Equal(1, Save.Get("best", 0));
        Assert.True(File.Exists(file + ".broken"));
        Save.Set("best", 5);
        Restart();
        Assert.Equal(5, Save.Get("best", 0));
    }

    [Fact]
    public void TheControlsThePlayerChose_AreThereAtTheNextStart_AndAreNoSavedGame()
    {
        var folder = Directory.CreateTempSubdirectory("brls-controls-").FullName;
        try
        {
            static InputActions.InputManager Start() => SceneInputActions.Create(NullLogger.Instance, () => InputActions.InputMap.Parse("""{ "actions": [ { "name": "jump", "bindings": [ "keyboard/Space" ] } ] }""", "test"));
            Save.SetFolder(folder);
            var input = Start();
            var jump = input.BindingsOf("jump")[0];
            input.Rebind(jump, jump with { Control = "J" });
            Assert.Empty(Save.Slots);
            Save.SetFolder(null);

            Save.SetFolder(folder);
            input = Start();
            Assert.Equal("J", input.Hint("jump"));
            input.ResetToDefaults();
            Save.SetFolder(null);
            Save.SetFolder(folder);
            Assert.Equal("Space", Start().Hint("jump"));
        }
        finally
        {
            Save.SetFolder(null);
            Directory.Delete(folder, recursive: true);
        }
    }
}

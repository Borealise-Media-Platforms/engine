// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Serialization;

namespace Borealise.Engine.Runtime.Tests;

public sealed class AndroidSettingsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("brls-android-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string android)
    {
        Directory.CreateDirectory(Path.Combine(_root, "Assets"));
        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), "{}");
        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), $$"""{ "schemaVersion": 1, "name": "Game", "startupScene": "Main.brls", "fixedTimestep": 0.02{{android}} }""");
    }

    [Fact]
    public void TheyAreReadAndSaved_AndTheRestOfTheFileStays()
    {
        Write("");
        var project = GameProject.Load(_root);
        Assert.Null(project.Android.ApplicationId);
        Assert.Null(project.Android.Orientation);
        project.SaveAndroid(new AndroidSettings { ApplicationId = "com.mystudio.my_game2", Orientation = AndroidOrientation.Portrait });
        Assert.Contains("\"orientation\": \"portrait\"", File.ReadAllText(project.ProjectFile), StringComparison.Ordinal);
        var again = GameProject.Load(_root);
        Assert.Equal(("com.mystudio.my_game2", AndroidOrientation.Portrait), (again.Android.ApplicationId, again.Android.Orientation));
        again.SaveAndroid(new AndroidSettings());
        var text = File.ReadAllText(project.ProjectFile);
        Assert.DoesNotContain("android", text, StringComparison.Ordinal);
        Assert.Contains("\"fixedTimestep\": 0.02", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("game")]
    [InlineData("com.1game")]
    [InlineData("com.my-game")]
    [InlineData("com.my game")]
    [InlineData("com..game")]
    public void AnIdAndroidWouldRefuse_IsRefusedHere(string id)
    {
        Write($$""", "android": { "applicationId": "{{id}}" }""");
        Assert.Contains("com.mystudio.mygame", Assert.Throws<SerializationException>(() => GameProject.Load(_root)).Message, StringComparison.Ordinal);
    }
}
